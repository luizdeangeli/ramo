using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     Hands a password over to the credential helpers of git, through the standard input.
    /// </summary>
    public static class StoreCredential
    {
        /// <summary>
        ///     Only succeeds when a helper gives the same password back, so that the caller can drop its own copy.
        /// </summary>
        public static async Task<bool> RunAsync(string repo, Models.URLCredential credential)
        {
            var query = credential.ToGitInput(false);
            if (query == null || string.IsNullOrEmpty(credential.Password))
                return false;

            try
            {
                var helpers = await GetHelpersAsync(repo, new Uri(credential.CleanURL)).ConfigureAwait(false);
                await GitAsync(repo, $"{helpers}credential approve", credential.ToGitInput(true)).ConfigureAwait(false);
                var answer = await GitAsync(repo, $"{helpers}credential fill", query).ConfigureAwait(false);
                return Array.IndexOf(answer.Split('\n'), $"password={credential.Password}") >= 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        ///     The helpers that git would use for this URL, except the ones that forget the password after some minutes.
        /// </summary>
        private static async Task<string> GetHelpersAsync(string repo, Uri url)
        {
            var configured = new List<string>();
            var output = await GitAsync(repo, "config --null --get-regexp \"^credential\\.(.*\\.)?helper$\"", string.Empty).ConfigureAwait(false);
            foreach (var entry in output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = entry.Split('\n', 2);
                var scope = parts[0]["credential".Length..^".helper".Length].TrimStart('.');
                if (scope.Length > 0 && !(Uri.TryCreate(scope, UriKind.Absolute, out var uri) &&
                    uri.Scheme == url.Scheme && uri.Authority == url.Authority && uri.AbsolutePath == "/"))
                    continue;

                // An empty value drops the ones before it.
                var helper = parts.Length > 1 ? parts[1] : string.Empty;
                if (helper.Length == 0)
                    configured.Clear();
                else if (!IsVolatile(helper))
                    configured.Add($"-c {$"credential.helper={helper}".Quoted()} ");
            }

            var args = new StringBuilder("-c credential.helper= ").AppendJoin(string.Empty, configured);
            foreach (var helper in Native.OS.GetCredentialHelpers())
            {
                if (!IsVolatile(helper))
                    args.Append("-c credential.helper=").Append(helper).Append(' ');
            }

            return args.ToString();
        }

        private static bool IsVolatile(string helper)
        {
            return helper.Split(' ', 2)[0].Equals("cache", StringComparison.Ordinal) || helper.Contains("credential-cache", StringComparison.Ordinal);
        }

        private static async Task<string> GitAsync(string repo, string args, string input)
        {
            var start = new ProcessStartInfo(Native.OS.GitExecutable, args)
            {
                WorkingDirectory = repo,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
            };

            // Only the helpers can answer, not the user.
            start.Environment["GIT_ASKPASS"] = "false";
            start.Environment["SSH_ASKPASS"] = "false";
            start.Environment["GIT_TERMINAL_PROMPT"] = "0";
            start.Environment["GCM_INTERACTIVE"] = "never";

            using var proc = Process.Start(start)!;
            var stdout = proc.StandardOutput.ReadToEndAsync();
            var stderr = proc.StandardError.ReadToEndAsync();
            try
            {
                await proc.StandardInput.WriteAsync(input).ConfigureAwait(false);
                proc.StandardInput.Close();
                await Task.WhenAll(stdout, stderr, proc.WaitForExitAsync()).WaitAsync(TIMEOUT).ConfigureAwait(false);
                return await stdout.ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                proc.Kill(true);
                throw;
            }
        }

        // The keychain may ask the user to unlock it.
        private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(60);
    }
}
