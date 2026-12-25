using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using SourceGit;
using SourceGit.Commands;
using SourceGit.Models;
using SourceGit.Native;

using Xunit;

namespace Ramo.Tests
{
    /// <summary>
    ///     Nomes que o Git ou o shell leriam como padrão ou comando.
    /// </summary>
    public class SpecialPathTests
    {
        [Fact]
        public async Task OSubmoduloVizinhoNaoMuda()
        {
            using var box = new GitSandbox();
            var lib = box.Init("lib");
            box.Commit(lib, "l.txt", "um\n", "Primeiro");
            var repo = box.Init("repo");
            foreach (var name in new[] { "mod[1]", "mod1" })
                box.Run(repo, $"-c protocol.file.allow=always submodule add ../lib \"{name}\"");
            box.Run(repo, "commit -m Submódulos");

            // O trabalho local do vizinho não pode sumir.
            var neighbor = Path.Combine(repo, "mod1", "l.txt");
            File.WriteAllText(neighbor, "meu\n");

            Assert.True(await new SourceGit.Commands.Submodule(repo).UpdateAsync(["mod[1]"], true, false, false), string.Join('\n', box.Errors));
            Assert.True(await new SourceGit.Commands.Submodule(repo).DeinitAsync("mod[1]", true), string.Join('\n', box.Errors));
            Assert.Equal("meu\n", File.ReadAllText(neighbor));
            Assert.False(File.Exists(Path.Combine(repo, "mod[1]", "l.txt")));

            Assert.True(await new SourceGit.Commands.Submodule(repo).DeleteAsync("mod[1]"), string.Join('\n', box.Errors));
            Assert.Equal("meu\n", File.ReadAllText(neighbor));
            Assert.Equal(".gitmodules\nmod1", box.Run(repo, "ls-files"));
        }

        [Fact]
        public async Task OMergeExternoNaoAbreOArquivoVizinho()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            string[] names = ["a[1].txt", "a1.txt"];
            Write("base\n", "Base");
            box.Run(repo, "checkout -q -b outra");
            Write("outra\n", "Outra");
            box.Run(repo, "checkout -q main");
            Write("minha\n", "Minha");
            box.Run(repo, "merge outra", true);

            var opened = Path.Combine(box.Root, "abertos.txt");
            var tool = Path.Combine(box.Root, "ferramenta.sh");
            GitSandbox.WriteScript(tool, $"#!/bin/bash\necho \"$1\" >> '{opened}'\necho resolvido > \"$1\"\n");
            box.Run(repo, "config merge.guitool teste");
            box.Run(repo, $"config mergetool.teste.cmd \"'{tool}' \\\"$MERGED\\\"\"");
            box.Run(repo, "config mergetool.teste.trustExitCode true");

            // O próprio `git mergetool` trocaria um pelo outro.
            Assert.False(await new MergeTool(repo, "a[1].txt").OpenAsync());
            Assert.Contains("MergeTool.UnsafeName", Assert.Single(box.Errors));
            Assert.False(File.Exists(opened));

            Assert.True(await new MergeTool(repo, "a1.txt").OpenAsync(), string.Join('\n', box.Errors));
            Assert.Equal(["a1.txt"], File.ReadAllLines(opened));

            // Sem o vizinho, o nome não é ambíguo.
            box.Run(repo, "rm -q --cached a1.txt");
            File.Delete(Path.Combine(repo, "a1.txt"));
            File.Delete(Path.Combine(repo, "a1.txt.orig"));
            Assert.True(await new MergeTool(repo, "a[1].txt").OpenAsync(), string.Join('\n', box.Errors));
            Assert.Equal(["a1.txt", "a[1].txt"], File.ReadAllLines(opened));
            Assert.Empty(box.Run(repo, "diff --name-only --diff-filter=U"));

            void Write(string content, string message)
            {
                foreach (var name in names)
                    File.WriteAllText(Path.Combine(repo, name), content);
                box.Run(repo, "add -A");
                box.Run(repo, $"commit -m {message}");
            }
        }

        [Theory]
        [InlineData("a[1].txt", "a1.txt")]
        [InlineData("a*", "ab")]
        [InlineData("a?", "ab")]
        [InlineData("#x", "x")]
        [InlineData("!x", "x")]
        [InlineData("barra\\", "barra")]
        [InlineData("fim ", "fim")]
        [InlineData("linha\nab", "ab")]
        [InlineData("igual.txt", "outra/igual.txt")]
        [InlineData("p[1]/a[1].txt", "p1/a[1].txt")]
        [InlineData("p[1]/a.txt", "p[1]/sub/a.txt")]
        public void ARegraSoIgnoraOArquivoEscolhido(string name, string neighbor)
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            foreach (var path in new[] { name, neighbor })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(repo, path))!);
                File.WriteAllText(Path.Combine(repo, path), "x\n");
            }

            // Vale em cada lugar oferecido: a raiz, a pasta do arquivo e o arquivo local.
            foreach (var target in GitIgnoreFile.GetSupported(repo, repo + "/.git", GitIgnoreFile.GetRuleOfPath(name, false)))
            {
                File.WriteAllText(target.FullPath, target.Pattern + "\n");
                var ignored = box.Run(repo, "ls-files -z --others --ignored --exclude-standard").Trim('\0').Split('\0');
                Assert.Equal([name], ignored);
                File.Delete(target.FullPath);
            }
        }

        [Fact]
        public void ARegraDaPastaEDaExtensao()
        {
            Assert.Equal("/p\\[1]/", GitIgnoreFile.GetRuleOfPath("p[1]", true));
            Assert.Equal("*.log", GitIgnoreFile.GetRuleOfExtension(null, ".log"));
            Assert.Equal("/p\\[1]/sub/*.log", GitIgnoreFile.GetRuleOfExtension("p[1]/sub", ".log"));

            var inFolder = GitIgnoreFile.GetSupported("/r", "/r/.git", "/p\\[1]/sub/")[1];
            Assert.Equal(("/r/p[1]/.gitignore", "/sub/"), (inFolder.FullPath, inFolder.Pattern));
        }

        [Fact]
        public async Task OHistoricoDaPastaNaoIncluiAVizinha()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            foreach (var dir in new[] { "p[1]", "p1" })
            {
                Directory.CreateDirectory(Path.Combine(repo, dir));
                box.Commit(repo, $"{dir}/a.txt", "x\n", dir);
            }

            Assert.Equal(["p[1]"], (await QueryCommits.OfPath(repo, null, "p[1]", 10).GetResultAsync()).Select(x => x.Subject));
            Assert.Equal(["p1"], (await QueryCommits.OfPath(repo, "HEAD", "p1", 10).GetResultAsync()).Select(x => x.Subject));
        }

        [Theory]
        [InlineData("/home/a b/chave")]
        [InlineData("/home/d'água/chave")]
        [InlineData("/home/$HOME `id` \"x\"\\/chave")]
        public void OShellRecebeOCaminhoInteiro(string path)
        {
            Assert.Equal(path, Shell($"printf %s {path.ShellQuoted()}"));

            var ssh = new Probe(path).GetSSHCommand();
            Assert.StartsWith($"-i\n{path}\n-o\n", Shell($"ssh() {{ printf '%s\\n' \"$@\"; }}; {ssh}"));
        }

        [Fact]
        public void OGitAbreOEditorEmQualquerPasta()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            var dir = Directory.CreateDirectory(Path.Combine(box.Root, "d'água $HOME `x` \"y\""));
            var editor = Path.Combine(dir.FullName, "editor.sh");
            GitSandbox.WriteScript(editor, "#!/bin/bash\necho \"argumento $1\" > \"$2\"\n");

            box.Run(repo, $"-c {$"core.editor={editor.ShellQuoted()} --core-editor".Quoted()} commit --allow-empty");
            Assert.Equal("argumento --core-editor", box.Run(repo, "log -1 --format=%s"));
        }

        [Fact]
        public async Task OProgramaQueFaltaOuFalhaSoGeraAviso()
        {
            using var box = new GitSandbox();
            Assert.False(await ProgramLauncher.OpenAsync("programa-que-nao-existe", box.Root));

            var script = Path.Combine(box.Root, "abre.sh");
            var received = Path.Combine(box.Root, "recebido.txt");
            GitSandbox.WriteScript(script, $"#!/bin/bash\nprintf %s \"$1\" > '{received}'\nexit 3\n");
            Assert.False(await ProgramLauncher.OpenAsync(script, "a \"b\" $c"));
            Assert.Equal("a \"b\" $c", File.ReadAllText(received));
            Assert.True(await ProgramLauncher.OpenAsync(script, "x", false));

            // Um programa que demora não prende quem o chamou.
            GitSandbox.WriteScript(script, "#!/bin/bash\nsleep 2\n");
            var clock = Stopwatch.StartNew();
            var run = ProgramLauncher.OpenAsync(script, "x");
            Assert.True(clock.ElapsedMilliseconds < 1500);
            Assert.True(await run);
        }

        private static string Shell(string script)
        {
            using var proc = Process.Start(new ProcessStartInfo("/bin/sh", ["-c", script]) { RedirectStandardOutput = true })!;
            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit();
            return output;
        }

        private class Probe : Command
        {
            public Probe(string key) => SSHKey = key;

            public string GetSSHCommand() => CreateGitStartInfo(true).Environment["GIT_SSH_COMMAND"]!;
        }
    }
}
