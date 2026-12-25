using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using SourceGit.Commands;

using Xunit;

namespace Ramo.Tests
{
    public class RepositoryStateTests
    {
        [Fact]
        public async Task OHistoricoIlegivelNaoPareceVazio()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");

            // Sem commits não é falha.
            foreach (var args in new[] { "-10 --branches --tags HEAD", "-10 HEAD" })
                Assert.Equal((0, ""), await Read(repo, args));

            box.Commit(repo, "a.txt", "um\n", "Primeiro");
            box.Commit(repo, "a.txt", "dois\n", "Segundo");
            Assert.Equal((2, ""), await Read(repo, "-10 HEAD"));

            // O primeiro commit some do repositório.
            var first = box.Run(repo, "rev-parse HEAD~1");
            var file = Path.Combine(repo, ".git", "objects", first[..2], first[2..]);
            File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
            Assert.NotEmpty((await Read(repo, "-10 HEAD")).Error);

            File.WriteAllText(Path.Combine(repo, ".git", "config"), "[quebrado");
            var (count, error) = await Read(repo, "-10 HEAD");
            Assert.Equal(0, count);
            Assert.Contains("config", error);

            static async Task<(int Count, string Error)> Read(string repo, string args)
            {
                var query = new QueryCommits(repo, args);
                return ((await query.GetResultAsync()).Count, query.Error);
            }
        }

        [Theory]
        [InlineData("--squash")]
        [InlineData("--no-ff --no-commit")]
        public async Task OQueChegouContinuaNoStage(string mode)
        {
            using var box = new GitSandbox();
            var repo = PrepareClone(box);
            File.WriteAllText(Path.Combine(repo, "a.txt"), "meu trabalho\n");

            var stash = await AutoStash.CreateAsync(repo, "PULL_AUTO_STASH", null);
            box.Run(repo, $"pull --rebase=false {mode} origin main");
            var arrived = box.Run(repo, "status --porcelain");
            Assert.Contains("A  novo.txt", arrived);

            Assert.False(await stash.RestoreAsync(true));
            Assert.Equal(arrived, box.Run(repo, "status --porcelain"));
            Assert.Contains(box.Errors, x => x.Contains("AutoStash.KeptForCommit"));

            // Depois do commit, o trabalho volta.
            box.Run(repo, "commit -m Recebido");
            box.Run(repo, "stash pop --index");
            Assert.Equal("meu trabalho\n", File.ReadAllText(Path.Combine(repo, "a.txt")));
        }

        [Fact]
        public async Task OPullComumDevolveOTrabalhoNaHora()
        {
            using var box = new GitSandbox();
            var repo = PrepareClone(box);
            File.WriteAllText(Path.Combine(repo, "a.txt"), "meu trabalho\n");
            box.Run(repo, "add a.txt");

            var stash = await AutoStash.CreateAsync(repo, "PULL_AUTO_STASH", null);
            box.Run(repo, "pull --rebase=false origin main");
            Assert.True(await stash.RestoreAsync(true), string.Join('\n', box.Errors));
            Assert.Equal("M  a.txt", box.Run(repo, "status --porcelain"));
        }

        [Fact]
        public async Task FecharNoMeioEAvisadoAoReabrir()
        {
            using var box = new GitSandbox();
            var repo = PrepareClone(box);
            var gitDir = Path.Combine(repo, ".git");
            var pending = Path.Combine(gitDir, "sourcegit.autostash");
            File.WriteAllText(Path.Combine(repo, "a.txt"), "meu trabalho\n");

            // Enquanto a operação roda, não há nada para avisar.
            var stash = await AutoStash.CreateAsync(repo, "PULL_AUTO_STASH", null);
            Assert.True(AutoStash.IsAnyPending);
            await AutoStash.NotifyInterruptedAsync(repo, gitDir);
            Assert.Empty(box.Errors);
            var line = Assert.Single(File.ReadAllLines(pending));

            Assert.True(await stash.RestoreAsync(true));
            Assert.False(File.Exists(pending));

            // O processo que criou o stash não existe mais.
            box.Run(repo, $"stash push -m \"{line.Split('\t')[1]}\"");
            File.WriteAllText(pending, $"{int.MaxValue}\t{line.Split('\t')[1]}\n{int.MaxValue}\tjá aplicado\n");

            // Sem ler os stashes, o aviso fica para a próxima vez.
            box.Run(repo, "config log.date invalido");
            await AutoStash.NotifyInterruptedAsync(repo, gitDir);
            Assert.Empty(box.Errors);
            box.Run(repo, "config --unset log.date");

            await AutoStash.NotifyInterruptedAsync(repo, gitDir);
            await AutoStash.NotifyInterruptedAsync(repo, gitDir);
            Assert.Contains("AutoStash.Interrupted", Assert.Single(box.Errors));
            Assert.False(File.Exists(pending));
        }

        [Fact]
        public async Task OPullCanceladoDizOQueSobrou()
        {
            using var box = new GitSandbox();
            var repo = PrepareClone(box);
            File.WriteAllText(Path.Combine(repo, "antes.txt"), "já estava aqui\n");

            // O filtro prende o Git depois de gravar os outros arquivos.
            var slow = Path.Combine(box.Root, "lento.sh");
            var started = Path.Combine(box.Root, "comecou");
            GitSandbox.WriteScript(slow, $"#!/bin/bash\ntouch '{started}'\nsleep 30\n");
            box.Run(repo, $"config filter.lento.smudge \"{slow}\"");
            File.WriteAllText(Path.Combine(repo, ".git", "info", "attributes"), "z.txt filter=lento\n");

            var leftovers = await PullLeftovers.CaptureAsync(repo);
            using var cancel = new CancellationTokenSource();
            var pull = new Command() { WorkingDirectory = repo, Context = repo, Args = "pull --rebase=false origin main", CancellationToken = cancel.Token };
            var run = pull.ExecAsync();
            for (var i = 0; i < 200 && !File.Exists(started); i++)
                await Task.Delay(50);
            Assert.True(File.Exists(started));

            File.WriteAllText(Path.Combine(repo, "meu.txt"), "criado durante o pull\n");
            cancel.Cancel();
            Assert.False(await run);
            Assert.True(pull.IsCanceled);

            var found = await leftovers.FindAsync();
            Assert.Contains("novo.txt", found);
            Assert.DoesNotContain("meu.txt", found);
            Assert.DoesNotContain("antes.txt", found);
        }

        [Fact]
        public async Task SemSobrasNaoHaAviso()
        {
            using var box = new GitSandbox();
            var repo = PrepareClone(box);
            var leftovers = await PullLeftovers.CaptureAsync(repo);
            Assert.Empty(await leftovers.FindAsync());

            box.Run(repo, "fetch origin main");
            File.WriteAllText(Path.Combine(repo, "meu.txt"), "meu\n");
            Assert.Empty(await leftovers.FindAsync());
        }

        /// <summary>
        ///     O remoto tem um commit a mais, que cria `novo.txt` e `z.txt`.
        /// </summary>
        private static string PrepareClone(GitSandbox box)
        {
            var origin = box.Init("origem");
            box.Commit(origin, "a.txt", "um\n", "Primeiro");
            box.Run(box.Root, "clone -q origem clone");

            File.WriteAllText(Path.Combine(origin, "z.txt"), "z\n");
            box.Run(origin, "add z.txt");
            box.Commit(origin, "novo.txt", "novo\n", "Segundo");
            return Path.Combine(box.Root, "clone");
        }
    }
}
