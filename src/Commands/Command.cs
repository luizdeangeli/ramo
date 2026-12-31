using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public partial class Command
    {
        public class Result
        {
            public bool IsSuccess { get; set; } = false;
            public string StdOut { get; set; } = string.Empty;
            public string StdErr { get; set; } = string.Empty;

            public static Result Failed(string reason) => new Result() { StdErr = reason };
        }

        public enum EditorType
        {
            None,
            CoreEditor,
            RebaseEditor,
        }

        public string Context { get; set; } = string.Empty;
        public string WorkingDirectory { get; set; } = null;
        public EditorType Editor { get; set; } = EditorType.CoreEditor;
        public string SSHKey { get; set; } = string.Empty;
        public string Args { get; set; } = string.Empty;

        // False for commands that run without an action of the user, which must not open the askpass window.
        public bool AllowPrompt { get; set; } = true;
        protected bool LocalOnly { get; set; }

        // Only used in `ExecAsync` mode.
        public CancellationToken CancellationToken { get; set; } = CancellationToken.None;
        public bool RaiseError { get; set; } = true;
        public Models.ICommandLog Log { get; set; } = null;

        /// <summary>
        ///     Why it failed. Empty when it succeeded or was canceled.
        /// </summary>
        public string Error { get; protected set; } = string.Empty;
        public bool IsCanceled { get; private set; } = false;

        /// <returns>True only when the command has run to the end without errors</returns>
        public async Task<bool> ExecAsync()
        {
            Error = string.Empty;
            IsCanceled = CancellationToken.IsCancellationRequested;
            if (IsCanceled)
                return false;

            Log?.AppendLine($"$ git {Models.Remote.HideSecrets(Args)}\n");

            var errs = new List<string>();

            using var proc = new Process();
            proc.StartInfo = CreateGitStartInfo(true);
            proc.OutputDataReceived += (_, e) => HandleOutput(e.Data, errs);
            proc.ErrorDataReceived += (_, e) => HandleOutput(e.Data, errs);

            try
            {
                proc.Start();
            }
            catch (Exception e)
            {
                Error = e.Message;
                if (RaiseError)
                    RaiseException(e.Message);

                Log?.AppendLine(string.Empty);
                return false;
            }

            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            try
            {
                await proc.WaitForExitAsync(CancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Git needs some time to remove its lock files.
                await Native.OS.StopProcessAsync(proc, 10000).ConfigureAwait(false);
            }

            // It may have ended just before being canceled.
            var succ = proc.HasExited && proc.ExitCode == 0;
            if (!succ && CancellationToken.IsCancellationRequested)
            {
                IsCanceled = true;
                Log?.AppendLine(App.Text("Command.Canceled"));
                return false;
            }

            Log?.AppendLine(string.Empty);

            if (!succ)
            {
                lock (errs)
                    Error = Models.Remote.HideSecrets(string.Join("\n", errs).Trim());

                if (RaiseError && !string.IsNullOrEmpty(Error))
                    RaiseException(Error);
            }

            return succ;
        }

        protected Result ReadToEnd()
        {
            using var proc = new Process();
            proc.StartInfo = CreateGitStartInfo(true);

            try
            {
                proc.Start();
            }
            catch (Exception e)
            {
                return Result.Failed(e.Message);
            }

            var rs = new Result() { IsSuccess = true };
            rs.StdOut = proc.StandardOutput.ReadToEnd();
            rs.StdErr = proc.StandardError.ReadToEnd();
            proc.WaitForExit();

            rs.IsSuccess = proc.ExitCode == 0;
            return rs;
        }

        protected async Task<Result> ReadToEndAsync()
        {
            using var proc = new Process();
            proc.StartInfo = CreateGitStartInfo(true);

            try
            {
                proc.Start();
            }
            catch (Exception e)
            {
                return Result.Failed(e.Message);
            }

            var stdOutTask = proc.StandardOutput.ReadToEndAsync(CancellationToken);
            var stdErrTask = proc.StandardError.ReadToEndAsync(CancellationToken);
            var waitForExitTask = proc.WaitForExitAsync(CancellationToken);

            try
            {
                await Task.WhenAll(stdOutTask, stdErrTask, waitForExitTask).ConfigureAwait(false);
            }
            catch
            {
                await Native.OS.StopProcessAsync(proc).ConfigureAwait(false);
                throw;
            }

            return new Result
            {
                IsSuccess = proc.ExitCode == 0,
                StdOut = await stdOutTask.ConfigureAwait(false),
                StdErr = await stdErrTask.ConfigureAwait(false)
            };
        }

        protected ProcessStartInfo CreateGitStartInfo(bool redirect)
        {
            var useSetSid = CancellationToken.CanBeCanceled && Native.OS.SupportSetSid();
            var selfExecFile = Environment.ProcessPath;
            var program = selfExecFile.ShellQuoted();
            var builder = new StringBuilder(2048);
            void AppendConfig(string key, string value) => builder.Append("-c ").Append($"{key}={value}".Quoted()).Append(' ');

            if (useSetSid)
                builder.Append(Native.OS.GitExecutable.Quoted()).Append(' ');

            builder.Append("--no-pager -c core.quotepath=off ");

            foreach (var helper in Native.OS.GetCredentialHelpers())
                builder.Append("-c credential.helper=").Append(helper).Append(' ');

            switch (Editor)
            {
                case EditorType.CoreEditor:
                    AppendConfig("core.editor", $"{program} --core-editor");
                    break;
                case EditorType.RebaseEditor:
                    AppendConfig("core.editor", $"{program} --rebase-message-editor");
                    AppendConfig("sequence.editor", $"{program} --rebase-todo-editor");
                    AppendConfig("rebase.abbreviateCommands", "true");
                    break;
                default:
                    builder.Append("-c core.editor=true ");
                    break;
            }

            builder.Append(Args);

            var start = new ProcessStartInfo();
            start.FileName = useSetSid ? Native.OS.GetSetSidExecutable() : Native.OS.GitExecutable;
            start.Arguments = builder.ToString();
            start.UseShellExecute = false;
            start.CreateNoWindow = true;

            if (redirect)
            {
                start.RedirectStandardOutput = true;
                start.RedirectStandardError = true;
                start.StandardOutputEncoding = Encoding.UTF8;
                start.StandardErrorEncoding = Encoding.UTF8;
            }

            if (LocalOnly)
                start.Environment["GIT_NO_LAZY_FETCH"] = "1";

            // Force using this app as SSH askpass program
            start.Environment.Add("SSH_ASKPASS", selfExecFile); // Can not use parameter here, because it invoked by SSH with `exec`
            start.Environment.Add("SSH_ASKPASS_REQUIRE", "prefer");
            start.Environment.Add("SOURCEGIT_LAUNCH_AS_ASKPASS", "TRUE");
            if (!OperatingSystem.IsLinux())
                start.Environment.Add("DISPLAY", "required");

            // Commands started by a timer must fail, instead of asking for credentials out of the blue.
            if (!AllowPrompt && !OperatingSystem.IsWindows())
            {
                start.Environment["SSH_ASKPASS"] = "false";
                start.Environment["SSH_ASKPASS_REQUIRE"] = "force";
                start.Environment["GIT_ASKPASS"] = "false";
                start.Environment["GIT_TERMINAL_PROMPT"] = "0";
                start.Environment["GCM_INTERACTIVE"] = "never";
            }

            // If an SSH private key was provided, sets the environment.
            if (!start.Environment.ContainsKey("GIT_SSH_COMMAND") && !string.IsNullOrEmpty(SSHKey))
                start.Environment.Add("GIT_SSH_COMMAND", $"ssh -i {SSHKey.ShellQuoted()} -o IdentitiesOnly=yes -o AddKeysToAgent=yes");

            // Force the C locale on Unix, so that git's output (including fatal errors) can always be parsed.
            if (!OperatingSystem.IsWindows())
            {
                start.Environment.Add("LANG", "C");
                start.Environment.Add("LC_ALL", "C");
            }

            // Working directory
            if (!string.IsNullOrEmpty(WorkingDirectory))
                start.WorkingDirectory = WorkingDirectory;

            return start;
        }

        protected void RaiseException(string error)
        {
            Models.Notification.Send(Context, Models.Remote.HideSecrets(error), true);
        }

        private void HandleOutput(string line, List<string> errs)
        {
            if (line == null)
                return;

            Log?.AppendLine(Models.Remote.HideSecrets(line));

            // Lines to hide in error message.
            if (line.Length > 0)
            {
                if (line.StartsWith("Pushing to ", StringComparison.Ordinal) ||
                    line.StartsWith("POST git-", StringComparison.Ordinal) ||
                    line.StartsWith("remote: Enumerating objects:", StringComparison.Ordinal) ||
                    line.StartsWith("remote: Counting objects:", StringComparison.Ordinal) ||
                    line.StartsWith("remote: Compressing objects:", StringComparison.Ordinal) ||
                    line.StartsWith("Enumerating objects:", StringComparison.Ordinal) ||
                    line.StartsWith("Delta compression using", StringComparison.Ordinal) ||
                    line.StartsWith("Total ", StringComparison.Ordinal) ||
                    line.StartsWith("Filtering content:", StringComparison.Ordinal) ||
                    line.StartsWith("hint:", StringComparison.Ordinal))
                    return;

                if (REG_PROGRESS().IsMatch(line))
                    return;
            }

            lock (errs)
                errs.Add(line);
        }

        [GeneratedRegex(@"\d+%")]
        private static partial Regex REG_PROGRESS();
    }
}
