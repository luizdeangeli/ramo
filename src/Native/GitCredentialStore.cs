using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace SourceGit.Native
{
    /// <summary>
    ///     A credential helper of git that keeps the passwords in the keychain of the system, for when neither
    ///     git-credential-manager nor git-credential-libsecret is installed. It's this same program, called by git as
    ///     `--git-credential get|store|erase`. See https://git-scm.com/docs/gitcredentials.
    /// </summary>
    public class GitCredentialStore(string secretTool, TimeSpan? timeout = null)
    {
        public const string Argument = "--git-credential";

        /// <summary>
        ///     Never fails: without an answer, git tries the next helper or asks the user.
        /// </summary>
        public void Run(string action, TextReader input, TextWriter output)
        {
            _isUnavailable = false;

            var request = Parse(input);
            if (!request.ContainsKey("protocol") || !request.TryGetValue("host", out var host) || host.Length == 0)
                return;

            switch (action)
            {
                case "get":
                    if (Lookup(request) is { } found)
                    {
                        output.Write($"username={found.Username}\n");
                        output.Write($"password={found.Password}\n");
                    }
                    break;

                case "store":
                    // The ones with an expiration date are renewed by who created them.
                    if (!request.TryGetValue("username", out var username) ||
                        !request.TryGetValue("password", out var password) ||
                        request.ContainsKey("password_expiry_utc"))
                        break;

                    // Git also stores the one that it got from here.
                    if (Lookup(request) != (username, password))
                        Execute(["store", $"--label={Brand.Name}: {request["protocol"]}://{host} ({username})", .. GetAttributes(request)], $"{username}\n{password}");
                    break;

                case "erase":
                    // Don't lose the right password because of a wrong one that came from somewhere else.
                    if (!request.TryGetValue("password", out var refused) || Lookup(request)?.Password == refused)
                        Execute(["clear", .. GetAttributes(request)], null);
                    break;
            }
        }

        private (string Username, string Password)? Lookup(Dictionary<string, string> request)
        {
            // The user name goes together with the password, because `secret-tool lookup` doesn't show the attributes.
            var parts = Execute(["lookup", .. GetAttributes(request)], null).Split('\n', 2);
            return parts.Length == 2 ? (parts[0], parts[1].TrimEnd('\n')) : null;
        }

        private static List<string> GetAttributes(Dictionary<string, string> request)
        {
            var attributes = new List<string>() { "service", $"{Brand.Id}-git" };
            foreach (var key in new[] { "protocol", "host", "path", "username" })
            {
                if (request.TryGetValue(key, out var value) && value.Length > 0)
                {
                    attributes.Add(key);
                    attributes.Add(value);
                }
            }

            return attributes;
        }

        private static Dictionary<string, string> Parse(TextReader input)
        {
            var values = new Dictionary<string, string>();
            while (input.ReadLine() is { Length: > 0 } line)
            {
                var pos = line.IndexOf('=');
                if (pos > 0)
                    values[line.Substring(0, pos)] = line.Substring(pos + 1);
            }

            return values;
        }

        private string Execute(string[] args, string secret)
        {
            var start = new ProcessStartInfo(secretTool, args)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                UseShellExecute = false,
            };

            // Git runs in the C locale, where `secret-tool` refuses names with accents.
            start.Environment["LC_ALL"] = "C.UTF-8";

            // A keychain that doesn't answer takes 25 seconds to fail. Don't wait again in the same call.
            if (_isUnavailable)
                return string.Empty;

            var errors = new StringBuilder();
            using var proc = Process.Start(start)!;
            proc.ErrorDataReceived += (_, e) => errors.Append(e.Data);
            proc.BeginErrorReadLine();

            // The secret goes through the standard input, where other users can't see it.
            if (secret != null)
                proc.StandardInput.Write(secret);
            proc.StandardInput.Close();

            // It may be waiting for the user to unlock the keychain, or be stuck.
            var output = proc.StandardOutput.ReadToEndAsync();
            if (!Task.WhenAll(output, proc.WaitForExitAsync()).Wait(timeout ?? TimeSpan.FromSeconds(60)))
            {
                proc.Kill(true);
                _isUnavailable = true;

                // Git shows it to the user. There are no translations here, because the interface is not loaded.
                Console.Error.WriteLine($"{Brand.Name}: the system keychain did not answer in time");
                return string.Empty;
            }

            if (proc.ExitCode == 0)
                return output.Result;

            // `secret-tool lookup` also exits with an error when there is no such secret, but without a message.
            _isUnavailable = errors.Length > 0;
            return string.Empty;
        }

        private bool _isUnavailable = false;
    }
}
