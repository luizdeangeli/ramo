using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class MergeTool : Command
    {
        public MergeTool(string repo, string file)
        {
            WorkingDirectory = repo;
            Context = repo;
            _path = file;
            _file = string.IsNullOrEmpty(file) ? string.Empty : $"-- {file.Quoted()}";
        }

        public async Task<bool> OpenAsync()
        {
            var tool = Native.OS.GetDiffMergeTool(false);
            if (tool == null)
            {
                RaiseException("Invalid diff/merge tool in preference setting!");
                return false;
            }

            if (!string.IsNullOrEmpty(_path) && !await IsNameKeptByShellAsync().ConfigureAwait(false))
            {
                RaiseException(App.Text("MergeTool.UnsafeName", _path));
                return false;
            }

            if (string.IsNullOrEmpty(tool.Cmd))
            {
                var ok = await CheckGitConfigurationAsync();
                if (!ok)
                    return false;

                Args = $"--literal-pathspecs mergetool -g --no-prompt {_file}";
            }
            else
            {
                var cmd = $"{tool.Exec.ShellQuoted()} {tool.Cmd}";
                Args = $"--literal-pathspecs -c mergetool.sourcegit.cmd={cmd.Quoted()} -c mergetool.writeToTemp=true -c mergetool.keepBackup=false -c mergetool.trustExitCode=true mergetool --tool=sourcegit {_file}";
            }

            return await ExecAsync().ConfigureAwait(false);
        }

        private async Task<bool> CheckGitConfigurationAsync()
        {
            var tool = await new Config(WorkingDirectory).GetAsync("merge.guitool");
            if (string.IsNullOrEmpty(tool))
                tool = await new Config(WorkingDirectory).GetAsync("merge.tool");

            if (string.IsNullOrEmpty(tool))
            {
                RaiseException("Missing git configuration: merge.guitool");
                return false;
            }

            if (tool.StartsWith("vimdiff", StringComparison.Ordinal) ||
                tool.StartsWith("nvimdiff", StringComparison.Ordinal))
            {
                RaiseException($"CLI based merge tool \"{tool}\" is not supported by this app!");
                return false;
            }

            return true;
        }

        /// <summary>
        ///     `git mergetool` is a script that expands the names as patterns: for `a[1].txt`, it opens `a1.txt` if there is one. This
        ///     repeats what it does, to find out beforehand.
        /// </summary>
        private async Task<bool> IsNameKeptByShellAsync()
        {
            if (OperatingSystem.IsWindows() || _path.IndexOfAny(['[', '*', '?', '\\', '\n']) < 0)
                return true;

            try
            {
                var start = new ProcessStartInfo("/bin/sh", ["-c", "IFS='\n'\nset -- \"$1\" $1\ntest $# -eq 2 && test \"$1\" = \"$2\"", "sh", _path])
                {
                    WorkingDirectory = WorkingDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };

                using var proc = Process.Start(start)!;
                await proc.WaitForExitAsync().ConfigureAwait(false);
                return proc.ExitCode == 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private readonly string _path;
        private readonly string _file;
    }
}
