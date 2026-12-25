using System;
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
                await GitAsync(repo, "approve", credential.ToGitInput(true)).ConfigureAwait(false);
                var answer = await GitAsync(repo, "fill", query).ConfigureAwait(false);
                return Array.IndexOf(answer.Split('\n'), $"password={credential.Password}") >= 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static async Task<string> GitAsync(string repo, string action, string input)
        {
            var args = new StringBuilder();
            foreach (var helper in Native.OS.GetCredentialHelpers())
            {
                // It forgets the password after some minutes.
                if (!helper.Equals("cache", StringComparison.Ordinal))
                    args.Append("-c credential.helper=").Append(helper).Append(' ');
            }

            var start = new ProcessStartInfo(Native.OS.GitExecutable, $"{args}credential {action}")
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
            await proc.StandardInput.WriteAsync(input).ConfigureAwait(false);
            proc.StandardInput.Close();
            await Task.WhenAll(stdout, stderr, proc.WaitForExitAsync()).ConfigureAwait(false);
            return await stdout.ConfigureAwait(false);
        }
    }
}
