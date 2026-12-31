using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.AI
{
    public enum CliAgentType
    {
        None = 0,
        Claude,
        Codex,
        Gemini,
        Copilot,
        Ollama,

        /// <summary>
        ///     Not a tool of the command line: the first service with an API key of the preferences. See <see cref="ServiceAgent"/>.
        /// </summary>
        Service,
    }

    /// <summary>
    ///     An AI agent installed as a command line tool, which uses its own login. Ramo never sees any credential of it.
    ///     It's only used to turn a text into another: it runs in an empty folder and without tools, so that a repository can't make
    ///     it run anything (hooks, settings, MCP servers) and it can't read files that were not sent.
    ///     Gemini and Copilot have no option to remove every tool: they run in the empty folder, without anything that needs an approval.
    /// </summary>
    public class CliAgent
    {
        public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

        public CliAgentType Type { get; }
        public string Name { get; protected init; }
        public string Vendor { get; protected init; }
        public string ExecFile { get; }

        /// <summary>
        ///     The model asked to the agent. Empty to use the one that the agent chooses by itself.
        /// </summary>
        public string Model { get; protected init; }

        /// <summary>
        ///     The reasoning effort asked to the agent. Empty to use the one that the agent chooses by itself.
        /// </summary>
        public string Effort { get; protected init; }

        /// <summary>
        ///     What is shown to the user as the destination of a request.
        /// </summary>
        public string Description
        {
            get
            {
                var text = $"{Name} · {Vendor}";
                if (Model.Length > 0)
                    text += $" · {Model}";
                if (Effort.Length > 0)
                    text += $" · {Effort}";
                return text;
            }
        }

        public CliAgent(CliAgentType type, string execFile, string model = null, string effort = null)
        {
            Type = type;
            (Name, Vendor) = type switch
            {
                CliAgentType.Claude => ("Claude Code", "Anthropic"),
                CliAgentType.Codex => ("Codex", "OpenAI"),
                CliAgentType.Gemini => ("Gemini CLI", "Google"),
                CliAgentType.Copilot => ("Copilot CLI", "GitHub"),
                CliAgentType.Ollama => ("Ollama", "Ollama (local)"),
                _ => (string.Empty, string.Empty),
            };
            ExecFile = execFile;
            Model = NormalizeModel(model);
            Effort = NormalizeEffort(type, effort);
        }

        /// <summary>
        ///     The efforts that each agent accepts. The first one, empty, leaves the choice to the agent.
        /// </summary>
        public static List<string> GetEfforts(CliAgentType type)
        {
            return type switch
            {
                CliAgentType.Claude => ["", "low", "medium", "high", "xhigh", "max"],
                CliAgentType.Codex => ["", "minimal", "low", "medium", "high", "xhigh"],
                CliAgentType.Copilot => ["", "minimal", "low", "medium", "high", "xhigh", "max"],
                _ => [""],
            };
        }

        /// <summary>
        ///     A name of model becomes an argument of the agent, so it can't look like an option nor carry anything else.
        ///     Returns an empty text, which means the default of the agent, when the name is not acceptable.
        /// </summary>
        public static string NormalizeModel(string model)
        {
            model = model?.Trim() ?? string.Empty;
            if (model.Length == 0 || model.Length > 100 || !char.IsAsciiLetterOrDigit(model[0]))
                return string.Empty;

            foreach (var c in model)
            {
                if (!char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-' or ':' or '/' or '[' or ']'))
                    return string.Empty;
            }

            return model;
        }

        public static string NormalizeEffort(CliAgentType type, string effort)
        {
            effort = effort?.Trim().ToLowerInvariant() ?? string.Empty;
            return GetEfforts(type).Contains(effort) ? effort : string.Empty;
        }

        /// <summary>
        ///     Returns null when the type is `None` or its tool is not installed.
        /// </summary>
        public static CliAgent Find(CliAgentType type, string model = null, string effort = null)
        {
            var program = type switch
            {
                CliAgentType.Claude => "claude",
                CliAgentType.Codex => "codex",
                CliAgentType.Gemini => "gemini",
                CliAgentType.Copilot => "copilot",
                CliAgentType.Ollama => "ollama",
                _ => null,
            };

            var file = program == null ? null : FindProgram(program);
            return file == null ? null : new CliAgent(type, file, model, effort);
        }

        public async Task<(string Version, List<string> Missing)> DiagnoseAsync(CancellationToken token)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(10));

            async Task<string> ReadAsync(params string[] args)
            {
                var info = new ProcessStartInfo(ExecFile)
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetTempPath(),
                };
                foreach (var arg in args)
                    info.ArgumentList.Add(arg);
                using var proc = Process.Start(info) ?? throw new InvalidOperationException();
                try
                {
                    var output = proc.StandardOutput.ReadToEndAsync(limit.Token);
                    var error = proc.StandardError.ReadToEndAsync(limit.Token);
                    await Task.WhenAll(output, error, proc.WaitForExitAsync(limit.Token)).ConfigureAwait(false);
                    if (proc.ExitCode != 0)
                        throw new InvalidOperationException();
                    return await output.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    if (!proc.HasExited)
                        proc.Kill(entireProcessTree: true);
                    throw;
                }
            }

            var version = (await ReadAsync("--version").ConfigureAwait(false)).Trim();
            if (version.Length > 250)
                version = version[..250];
            var help = await (Type == CliAgentType.Codex ? ReadAsync("exec", "--help") : ReadAsync("--help")).ConfigureAwait(false);
            string[] expected = Type switch
            {
                CliAgentType.Claude => ["--safe-mode", "--strict-mcp-config", "--tools"],
                CliAgentType.Codex => ["--sandbox", "--ephemeral", "--skip-git-repo-check"],
                CliAgentType.Gemini => ["--approval-mode", "--allowed-mcp-server-names", "--extensions"],
                CliAgentType.Copilot => ["--no-custom-instructions", "--disable-builtin-mcps", "--silent"],
                _ => ["run"],
            };
            var missing = new List<string>();
            if (Model.Length > 0 && Type != CliAgentType.Ollama)
                expected = [.. expected, "--model"];
            if (Effort.Length > 0)
                expected = [.. expected, Type == CliAgentType.Copilot ? "--reasoning-effort" : "--effort"];
            foreach (var flag in expected)
            {
                if (!help.Contains(flag, StringComparison.Ordinal))
                    missing.Add(flag);
            }
            return (version, missing);
        }

        public List<string> GetArguments()
        {
            // The prompt goes through the standard input: arguments are visible to other processes and limited in size.
            List<string> args;
            var effortOption = "--effort";
            switch (Type)
            {
                case CliAgentType.Claude:
                    args = ["-p", "--safe-mode", "--tools", "", "--strict-mcp-config", "--permission-prompts", "none", "--no-session-persistence", "--output-format", "text"];
                    break;
                case CliAgentType.Codex:
                    args = ["exec", "--sandbox", "read-only", "--ephemeral", "--skip-git-repo-check", "--ignore-user-config", "--ignore-rules", "--color", "never",
                        "--disable", "shell_tool", "--disable", "unified_exec", "--disable", "hooks", "--disable", "plugins", "--disable", "apps"];
                    break;
                case CliAgentType.Gemini:
                    // The text of `--prompt` is appended to the standard input. `plan` is the read-only mode.
                    args = ["--prompt", "Answer the request above.", "--approval-mode", "plan", "--extensions", "none", "--allowed-mcp-server-names", "none", "--output-format", "text"];
                    break;
                case CliAgentType.Copilot:
                    // Without a terminal it can't ask, so every tool that needs a permission is denied.
                    args = ["--silent", "--no-color", "--no-custom-instructions", "--disable-builtin-mcps", "--no-ask-user", "--no-auto-update", "--stream", "off"];
                    effortOption = "--reasoning-effort";
                    break;
                default:
                    // The model is the argument of `run`, and it's required.
                    return ["run", Model, "--nowordwrap"];
            }

            if (Model.Length > 0)
                args.AddRange(["--model", Model]);
            if (Effort.Length > 0)
                args.AddRange([effortOption, Effort]);

            // The last one: the prompt comes from the standard input.
            if (Type == CliAgentType.Codex)
                args.Add("-");
            return args;
        }

        public virtual async Task<string> AskAsync(string prompt, TimeSpan timeout, CancellationToken cancellation)
        {
            if (Type == CliAgentType.Ollama && Model.Length == 0)
                throw new InvalidOperationException(App.Text("AIAgent.ModelRequired"));

            var folder = Directory.CreateTempSubdirectory("ramo-ai-").FullName;
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                limit.CancelAfter(timeout);

                try
                {
                    return await RunAsync(prompt, folder, limit.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
                {
                    throw new TimeoutException(App.Text("AIAgent.Timeout", Name, (int)Math.Ceiling(timeout.TotalMinutes)));
                }
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch
                {
                    // Ignore. It's an empty folder in the temporary directory.
                }
            }
        }

        private async Task<string> RunAsync(string prompt, string folder, CancellationToken cancellation)
        {
            var encoding = new UTF8Encoding(false);
            var useSetSid = Native.OS.SupportSetSid();
            var start = new ProcessStartInfo()
            {
                FileName = useSetSid ? Native.OS.GetSetSidExecutable() : ExecFile,
                WorkingDirectory = folder,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = encoding,
                StandardOutputEncoding = encoding,
                StandardErrorEncoding = encoding,
            };

            if (useSetSid)
                start.ArgumentList.Add(ExecFile);
            foreach (var arg in GetArguments())
                start.ArgumentList.Add(arg);

            // Tools installed by npm are scripts that look for `node` in the PATH, which is next to them.
            var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            start.Environment["PATH"] = $"{Path.GetDirectoryName(ExecFile)}{Path.PathSeparator}{path}";

            using var proc = new Process() { StartInfo = start };
            cancellation.ThrowIfCancellationRequested();
            proc.Start();

            try
            {
                var output = proc.StandardOutput.ReadToEndAsync(cancellation);
                var error = proc.StandardError.ReadToEndAsync(cancellation);

                try
                {
                    await proc.StandardInput.WriteAsync(prompt.AsMemory(), cancellation).ConfigureAwait(false);
                    proc.StandardInput.Close();
                }
                catch (IOException)
                {
                    // It ended before reading everything. The reason is in its output.
                }

                await Task.WhenAll(output, error, proc.WaitForExitAsync(cancellation)).ConfigureAwait(false);

                var text = (await output.ConfigureAwait(false)).Trim();
                if (proc.ExitCode != 0)
                {
                    var reason = string.IsNullOrEmpty(text) ? await error.ConfigureAwait(false) : text;
                    throw new InvalidOperationException(App.Text("AIAgent.Failed", Name, GetLastLines(reason)));
                }

                if (string.IsNullOrEmpty(text))
                    throw new InvalidOperationException(App.Text("AIAgent.EmptyAnswer", Name));

                return text;
            }
            catch
            {
                await Native.OS.StopProcessAsync(proc).ConfigureAwait(false);
                throw;
            }
        }

        /// <summary>
        ///     Codex repeats the whole prompt in its error output, so only the end is shown.
        /// </summary>
        private static string GetLastLines(string text)
        {
            var lines = text.Trim().Split('\n');
            var last = string.Join('\n', lines, Math.Max(0, lines.Length - 6), Math.Min(6, lines.Length)).Trim();
            return last.Length > 600 ? last.Substring(last.Length - 600) : last;
        }

        private static string FindProgram(string name)
        {
            foreach (var dir in GetFolders())
            {
                var file = Path.Combine(dir, name);
                if (File.Exists(file))
                    return file;
            }

            return null;
        }

        private static IEnumerable<string> GetFolders()
        {
            var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                yield return dir;

            // An app started from the menu of the system doesn't have the folders that the shell adds to the PATH.
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            yield return Path.Combine(home, ".local", "bin");
            yield return Path.Combine(home, ".npm-global", "bin");
            yield return Path.Combine(home, ".volta", "bin");
            yield return Path.Combine(home, ".bun", "bin");
            yield return "/usr/local/bin";

            var nvm = Path.Combine(home, ".nvm", "versions", "node");
            if (Directory.Exists(nvm))
            {
                var versions = Directory.GetDirectories(nvm);
                Array.Sort(versions, (l, r) => Models.NumericSort.Compare(r, l));
                foreach (var version in versions)
                    yield return Path.Combine(version, "bin");
            }
        }
    }
}
