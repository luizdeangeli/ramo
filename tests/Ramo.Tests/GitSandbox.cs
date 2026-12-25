using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

using SourceGit.Models;

namespace Ramo.Tests
{
    /// <summary>
    ///     Pasta temporária com repositórios descartáveis. Não lê a configuração do git de quem roda os testes.
    /// </summary>
    public sealed class GitSandbox : IDisposable
    {
        public static string DataHome { get; } = Directory.CreateTempSubdirectory("ramo-tests-data-").FullName;
        public string Root { get; } = Directory.CreateTempSubdirectory("ramo-tests-").FullName;
        public List<string> Errors { get; } = [];

        static GitSandbox()
        {
            // Vale também para os comandos executados pelo aplicativo, que herdam o ambiente.
            Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", "/dev/null");
            Environment.SetEnvironmentVariable("GIT_CONFIG_SYSTEM", "/dev/null");
            Environment.SetEnvironmentVariable("GIT_AUTHOR_NAME", "Teste");
            Environment.SetEnvironmentVariable("GIT_AUTHOR_EMAIL", "teste@example.com");
            Environment.SetEnvironmentVariable("GIT_COMMITTER_NAME", "Teste");
            Environment.SetEnvironmentVariable("GIT_COMMITTER_EMAIL", "teste@example.com");
            Environment.SetEnvironmentVariable("GIT_EDITOR", null);
            // Os testes que descartam arquivos não podem usar a lixeira de quem os executa.
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", DataHome);
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(DataHome, true);
            SourceGit.Native.OS.GitExecutable = "git";
        }

        public GitSandbox()
        {
            Notification.Raised += OnNotification;
        }

        public string Init(string name, bool bare = false)
        {
            var path = Path.Combine(Root, name);
            Directory.CreateDirectory(path);
            Run(path, bare ? "init --bare -b main" : "init -b main");
            return path;
        }

        public void Commit(string repo, string file, string content, string message)
        {
            File.WriteAllText(Path.Combine(repo, file), content);
            Run(repo, $"add -- \"{file}\"");
            Run(repo, $"commit -m \"{message}\"");
        }

        public string Run(string repo, string args, bool allowFailure = false)
        {
            var start = new ProcessStartInfo("git", args)
            {
                WorkingDirectory = repo,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var proc = Process.Start(start)!;
            var err = proc.StandardError.ReadToEndAsync();
            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit();

            if (proc.ExitCode != 0 && !allowFailure)
                throw new InvalidOperationException($"git {args}: {err.Result}");

            return output.Trim();
        }

        /// <summary>
        ///     Grava um script executável. Quem grava é outro processo: se fosse este, um teste paralelo que iniciasse um programa
        ///     naquele instante herdaria o arquivo aberto, e a execução falharia com "Text file busy".
        /// </summary>
        public static void WriteScript(string file, string content)
        {
            var start = new ProcessStartInfo("/bin/bash", ["-c", "cat > \"$1\" && chmod 700 \"$1\"", "bash", file]) { RedirectStandardInput = true };
            using var proc = Process.Start(start)!;
            proc.StandardInput.Write(content.ReplaceLineEndings("\n"));
            proc.StandardInput.Close();
            proc.WaitForExit();

            if (proc.ExitCode != 0)
                throw new InvalidOperationException($"Não gravou {file}");
        }

        public void Dispose()
        {
            Notification.Raised -= OnNotification;

            // O aplicativo relê o estado em segundo plano, e esse `git status` pode gravar no `.git` enquanto a pasta é apagada.
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    Directory.Delete(Root, true);
                    return;
                }
                catch (IOException) when (attempt < 50)
                {
                    Thread.Sleep(20);
                }
            }
        }

        private void OnNotification(Notification notification)
        {
            if (notification.Group != null && notification.Group.StartsWith(Root, StringComparison.Ordinal))
                Errors.Add(notification.Message);
        }
    }
}
