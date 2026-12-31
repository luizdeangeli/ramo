using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using SourceGit;
using SourceGit.Commands;
using SourceGit.Models;
using SourceGit.ViewModels;
using Xunit;

using Branch = SourceGit.Models.Branch;
using Remote = SourceGit.Models.Remote;
using Stash = SourceGit.Models.Stash;

namespace Ramo.Tests
{
    /// <summary>
    ///     Falha e cancelamento não podem parecer sucesso, nem levar ao dado errado.
    /// </summary>
    public class OutcomeTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task SoOStashCertoEReaplicado(bool isDone)
        {
            using var box = new GitSandbox();
            var repo = Prepare(box);
            File.WriteAllText(Path.Combine(repo, "a.txt"), "meu trabalho\n");
            box.Run(repo, "add a.txt");

            var stash = await AutoStash.CreateAsync(repo, "PULL_AUTO_STASH", null);
            Assert.Equal("um\n", File.ReadAllText(Path.Combine(repo, "a.txt")));

            // Outro programa guarda outra coisa enquanto a operação roda.
            File.WriteAllText(Path.Combine(repo, "b.txt"), "de outro\n");
            box.Run(repo, "stash push -m intruso");

            Assert.True(await stash.RestoreAsync(isDone), string.Join('\n', box.Errors));
            Assert.Equal("meu trabalho\n", File.ReadAllText(Path.Combine(repo, "a.txt")));
            Assert.Equal("um\n", File.ReadAllText(Path.Combine(repo, "b.txt")));
            Assert.Equal("M  a.txt", box.Run(repo, "status --porcelain"));
            Assert.Contains("intruso", Assert.Single(box.Run(repo, "stash list").Split('\n')));
        }

        [Fact]
        public async Task QuandoNaoDaParaReaplicarOTrabalhoFicaGuardadoComAviso()
        {
            using var box = new GitSandbox();
            var repo = Prepare(box);
            var file = Path.Combine(repo, "a.txt");

            // A operação falhou, mas mudou o repositório.
            File.WriteAllText(file, "meu\n");
            var stash = await AutoStash.CreateAsync(repo, "PULL_AUTO_STASH", null);
            box.Commit(repo, "b.txt", "tres\n", "Outro");
            Assert.False(await stash.RestoreAsync(false));
            Assert.Equal("um\n", File.ReadAllText(file));
            Assert.Contains(box.Errors, x => x.Contains("AutoStash.Kept"));

            // Terminou bem, mas há conflito.
            box.Commit(repo, "a.txt", "deles\n", "Conflitante");
            box.Errors.Clear();
            Assert.False(await stash.RestoreAsync(true));
            Assert.Contains("PULL_AUTO_STASH", Assert.Single(box.Run(repo, "stash list").Split('\n')));

            // O trabalho já está no arquivo, então o aviso não pode mandar aplicar de novo.
            Assert.Contains("meu", File.ReadAllText(file));
            Assert.Contains(box.Errors, x => x.Contains("AutoStash.Conflicts"));
            Assert.DoesNotContain(box.Errors, x => x.Contains("AutoStash.Kept"));
        }

        [Fact]
        public async Task SemLerAListaDeStashesOTrabalhoNaoSomeEmSilencio()
        {
            using var box = new GitSandbox();
            var repo = Prepare(box);
            Assert.Empty(await Read(repo, false));

            File.WriteAllText(Path.Combine(repo, "a.txt"), "meu\n");
            var stash = await AutoStash.CreateAsync(repo, "PULL_AUTO_STASH", null);

            // O valor inválido só atinge a listagem.
            box.Run(repo, "config log.date invalido");
            Assert.Empty(await Read(repo, true));

            var sha = box.Run(repo, "rev-parse refs/stash");
            Assert.False(await new SourceGit.Commands.Stash(repo).DropCommitAsync(sha));
            Assert.Single(box.Errors);

            // Voltou, mas o stash ficou.
            Assert.True(await stash.RestoreAsync(true));
            Assert.Equal("meu\n", File.ReadAllText(Path.Combine(repo, "a.txt")));
            Assert.Contains(box.Errors, x => x.Contains("AutoStash.NotDropped"));
            Assert.Equal(sha, box.Run(repo, "rev-parse refs/stash"));

            Assert.Null(await AutoStash.CreateAsync(repo, "PULL_AUTO_STASH", null));
            Assert.Contains(box.Errors, x => x.Contains("AutoStash.Unknown"));

            static async Task<List<Stash>> Read(string repo, bool fails)
            {
                var query = new QueryStashes(repo);
                var all = await query.GetResultAsync();
                Assert.Equal(fails, query.Error.Length > 0);
                return all;
            }
        }

        [Fact]
        public async Task SemNadaGuardadoOStashAntigoNaoEAplicado()
        {
            using var box = new GitSandbox();
            var repo = Prepare(box);
            File.WriteAllText(Path.Combine(repo, "a.txt"), "antigo\n");
            box.Run(repo, "stash push -m antigo");

            var stash = await AutoStash.CreateAsync(repo, "PULL_AUTO_STASH", null);
            Assert.True(await stash.RestoreAsync(true));
            Assert.Empty(box.Run(repo, "status --porcelain"));
            Assert.Single(box.Run(repo, "stash list").Split('\n'));
        }

        [Fact]
        public async Task OPullComFalhaDevolveOTrabalho()
        {
            using var box = new GitSandbox();
            var path = Prepare(box);
            box.Run(path, $"remote add origin \"{box.Root}/nao-existe\"");
            File.WriteAllText(Path.Combine(path, "a.txt"), "meu trabalho\n");

            var stash = await AutoStash.CreateAsync(path, "PULL_AUTO_STASH", null);
            var pull = new Command() { WorkingDirectory = path, Context = path, Args = "pull origin main" };
            Assert.True(await stash.RestoreAsync(await pull.ExecAsync()));
            Assert.Equal("meu trabalho\n", File.ReadAllText(Path.Combine(path, "a.txt")));
            Assert.Empty(box.Run(path, "stash list"));
        }

        [Fact]
        public async Task ExcluiEAplicaOStashEscolhidoMesmoSeAPosicaoMudou()
        {
            using var box = new GitSandbox();
            var repo = Prepare(box);
            foreach (var name in new[] { "primeiro", "segundo" })
            {
                File.WriteAllText(Path.Combine(repo, "a.txt"), name);
                box.Run(repo, $"stash push -m {name}");
            }

            List<Stash> all = await new QueryStashes(repo).GetResultAsync();
            var chosen = all.Find(x => x.Message.Contains("segundo"));
            File.WriteAllText(Path.Combine(repo, "a.txt"), "terceiro");
            box.Run(repo, "stash push -m terceiro");

            Assert.True(await new SourceGit.Commands.Stash(repo).DropCommitAsync(chosen.SHA));
            var left = box.Run(repo, "stash list");
            Assert.Contains("primeiro", left);
            Assert.Contains("terceiro", left);
            Assert.DoesNotContain("segundo", left);

            // Já foi excluído por outro programa.
            Assert.True(await new SourceGit.Commands.Stash(repo).DropCommitAsync(chosen.SHA));
            Assert.Equal(2, box.Run(repo, "stash list").Split('\n').Length);
        }

        [Fact]
        public async Task CanceladoNaoESucessoEEncerraOsProcessos()
        {
            using var box = new GitSandbox();
            var repo = Prepare(box);
            Command Slow(CancellationToken token) => new Command() { WorkingDirectory = repo, Context = repo, Args = $"-c alias.lento=\"!echo $$ > '{box.Root}/pid'; sleep 60\" lento", CancellationToken = token };

            using var cancel = new CancellationTokenSource();
            var cmd = Slow(cancel.Token);
            var task = cmd.ExecAsync();
            await AssertEndsAfter(box, cancel);
            Assert.False(await task);
            Assert.Equal((true, string.Empty), (cmd.IsCanceled, cmd.Error));

            // Nem começa.
            cmd = Slow(cancel.Token);
            Assert.False(await cmd.ExecAsync());
            Assert.False(File.Exists(Path.Combine(box.Root, "pid")));

            using var other = new CancellationTokenSource();
            var read = new SlowRead(Slow(other.Token)).ReadAsync();
            await AssertEndsAfter(box, other);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read);
            Assert.Empty(box.Errors);

            cmd = new Command() { WorkingDirectory = repo, Context = repo, Args = "rev-parse nada", RaiseError = false };
            Assert.False(await cmd.ExecAsync());
            Assert.False(cmd.IsCanceled);
            Assert.Contains("nada", cmd.Error);
            Assert.Empty(box.Errors);
        }

        [Fact]
        public async Task CancelarABuscaEncerraOGit()
        {
            using var box = new GitSandbox();
            var repo = Prepare(box);
            var tool = Path.Combine(box.Root, "lento");
            GitSandbox.WriteScript(tool, $"#!/bin/bash\necho $$ > '{box.Root}/pid'\nsleep 60\n");
            File.WriteAllText(Path.Combine(repo, ".gitattributes"), "a.txt diff=lento\n");
            box.Run(repo, $"config diff.lento.textconv \"{tool}\"");

            using var cancel = new CancellationTokenSource();
            var task = new QueryCommits(repo, "um", CommitSearchMethod.ByContent, true).WithCancellation(cancel.Token).GetResultAsync();
            await AssertEndsAfter(box, cancel);
            Assert.Empty(await task.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Empty(box.Errors);
        }

        [Fact]
        public async Task MostraOResultadoDeCadaBranch()
        {
            using var box = new GitSandbox();
            var (path, remote) = WithRemote(box, "fica", "x/fica", "sai");
            box.Run(remote, "config receive.denyDeletes false");
            GitSandbox.WriteScript(Path.Combine(remote, "hooks", "update"), "#!/bin/bash\n[ \"$1\" != refs/heads/fica ]\n");

            var repo = await Open(path);
            var removal = new BranchRemoval(repo, false, new CommandLog("x"));
            Assert.True(await removal.DeleteAsync(repo.Branches.Find(x => x.FriendlyName == "origin/sai")));
            Assert.False(await removal.DeleteAsync(repo.Branches.Find(x => x.FriendlyName == "origin/fica")));
            Assert.Empty(box.Errors);
            removal.Report();

            var report = Assert.Single(box.Errors);
            Assert.Contains("origin/fica: ", report);
            Assert.Contains("hook declined", report);
            Assert.Contains("\norigin/sai", report);
            Assert.Equal("fica main x/fica", box.Run(remote, "for-each-ref --format=%(refname:short) refs/heads").Replace('\n', ' '));

            // Só o nome exato conta: `x/fica` ainda existe no remoto.
            box.Run(remote, "update-ref -d refs/heads/fica");
            Assert.True(await new BranchRemoval(repo, false, new CommandLog("x")).DeleteAsync(repo.Branches.Find(x => x.FriendlyName == "origin/fica")));
            Assert.Contains("x/fica", box.Run(remote, "for-each-ref"));
            Assert.DoesNotContain("remotes/origin/fica", box.Run(path, "for-each-ref"));
        }

        [Fact]
        public async Task SemRespostaDoRemotoNadaEExcluido()
        {
            using var box = new GitSandbox();
            var (path, remote) = WithRemote(box, "novo");
            var repo = await Open(path);
            Directory.Move(remote, remote + "-fora");

            var removal = new BranchRemoval(repo, true, new CommandLog("x"));
            Assert.False(await removal.DeleteAsync(repo.Branches.Find(x => x.FriendlyName == "origin/novo")));
            Assert.Contains("remotes/origin/novo", box.Run(path, "for-each-ref"));
        }

        [Fact]
        public async Task ABranchRemotaComCommitsNaoVistosNaoEExcluida()
        {
            using var box = new GitSandbox();
            var (path, remote) = WithRemote(box, "tarefa");
            var repo = await Open(path);
            var seen = repo.Branches.Find(x => x.FriendlyName == "origin/tarefa");

            var other = Path.Combine(box.Root, "outra");
            box.Run(box.Root, $"clone -q \"{remote}\" outra");
            box.Commit(other, "c.txt", "x\n", "De outra pessoa");
            box.Run(other, "push -q origin HEAD:tarefa");
            box.Run(path, "fetch -q origin");

            var removal = new BranchRemoval(repo, true, new CommandLog("x"));
            Assert.False(await removal.DeleteAsync(seen));
            removal.Report();
            Assert.Contains("BranchRemoval.RemoteChanged", Assert.Single(box.Errors));
            Assert.Equal("De outra pessoa", box.Run(remote, "log -1 --format=%s tarefa"));
            Assert.Contains("remotes/origin/tarefa", box.Run(path, "for-each-ref"));
        }

        [Theory]
        [InlineData("committed", true, "Push.Sent")]
        [InlineData("prepared", false, "Push.Unconfirmed")]
        public async Task ConexaoPerdidaNoPushConsultaORemoto(string state, bool isSent, string message)
        {
            using var box = new GitSandbox();
            var (path, remote) = WithRemote(box);
            var repo = await Open(path);
            box.Commit(path, "c.txt", "x\n", "Novo");
            GitSandbox.WriteScript(Path.Combine(remote, "hooks", "reference-transaction"), $"#!/bin/bash\n[ \"$1\" != {state} ] || kill -9 $PPID\n");

            Assert.Equal(isSent, await Popup(box, repo).Sure());
            Assert.Contains(box.Errors, x => x.Contains(message));
            Assert.Equal(isSent, box.Run(remote, "rev-parse main") == box.Run(path, "rev-parse main"));

            // Sem poder perguntar, não há como afirmar nada.
            box.Errors.Clear();
            foreach (var file in Directory.GetFiles(remote, "*.lock", SearchOption.AllDirectories))
                File.Delete(file);
            box.Commit(path, "c.txt", "y\n", "Outro");
            repo.Remotes[0].PushURL = box.Root + "/nao-existe";
            Assert.False(await Popup(box, repo).Sure());
            Assert.Contains(box.Errors, x => x.Contains("Push.Unconfirmed"));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task AsJanelasDePushTambemConsultamORemoto(bool isMany)
        {
            using var box = new GitSandbox();
            var (path, remote) = WithRemote(box);
            box.Commit(path, "c.txt", "x\n", "Novo");
            var repo = await Open(path);
            GitSandbox.WriteScript(Path.Combine(remote, "hooks", "reference-transaction"), "#!/bin/bash\n[ \"$1\" != committed ] || kill -9 $PPID\n");

            Task<bool> Confirm(SyncPreview preview)
            {
                Assert.Equal(box.Run(path, "rev-parse main"), preview.LocalTip);
                Assert.Equal(box.Run(remote, "rev-parse main"), preview.RemoteTip);
                return Task.FromResult(true);
            }

            Popup popup = isMany ?
                new PushBranches(repo, repo.Remotes[0], null) { ConfirmPreview = Confirm } :
                new SourceGit.ViewModels.Push(repo, repo.Branches.Find(x => x.IsLocal)) { Tracking = true, ConfirmPreview = Confirm };
            Assert.True(await popup.Sure(), string.Join('\n', box.Errors));
            Assert.Contains(box.Errors, x => x.Contains("Push.Sent"));
            Assert.Equal(box.Run(path, "rev-parse main"), box.Run(remote, "rev-parse main"));
            Assert.Equal("origin/main", box.Run(path, "rev-parse --abbrev-ref main@{upstream}"));
        }

        [Theory]
        [InlineData(true, "Push.NotSent")]
        [InlineData(false, "Push.Unconfirmed")]
        public async Task PushCanceladoDizOQueSeSabe(bool isBefore, string message)
        {
            using var box = new GitSandbox();
            var (path, remote) = WithRemote(box);
            var repo = await Open(path);
            box.Commit(path, "c.txt", "x\n", "Novo");
            GitSandbox.WriteScript(isBefore ? Path.Combine(path, ".git", "hooks", "pre-push") : Path.Combine(remote, "hooks", "pre-receive"),
                $"#!/bin/bash\necho $$ > '{box.Root}/pid'\nsleep 60\n");

            var popup = Popup(box, repo);
            var task = popup.Sure();
            await WaitFor(() => File.Exists(Path.Combine(box.Root, "pid")));
            await Task.Delay(200);
            popup.Terminate();

            Assert.False(await task.WaitAsync(TimeSpan.FromSeconds(20)));
            Assert.Contains(message, Assert.Single(box.Errors));
            Assert.NotEqual(box.Run(path, "rev-parse main"), box.Run(remote, "rev-parse main"));
        }

        [Fact]
        public async Task ARecusaDoRemotoNaoPareceIncerta()
        {
            using var box = new GitSandbox();
            var (path, remote) = WithRemote(box);
            var repo = await Open(path);
            box.Commit(path, "c.txt", "x\n", "Novo");
            GitSandbox.WriteScript(Path.Combine(remote, "hooks", "update"), "#!/bin/bash\nexit 1\n");

            Assert.False(await Popup(box, repo).Sure());
            Assert.Contains("hook declined", Assert.Single(box.Errors));
        }

        [Fact]
        public async Task OEnvioForcadoExigeODestinoVistoNaDecisao()
        {
            using var box = new GitSandbox();
            var (path, remote) = WithRemote(box);
            var repo = await Open(path);
            var seen = repo.Branches.Find(x => x.FriendlyName == "origin/main");
            box.Run(path, "commit --amend -m Refeito");
            var commit = new SourceGit.Models.Commit() { SHA = box.Run(path, "rev-parse HEAD") };
            var popup = new PushRevision(repo, commit, seen) { Force = true };

            // Outra pessoa envia, e uma busca em segundo plano atualiza a cópia local do destino.
            var other = Path.Combine(box.Root, "outra");
            box.Run(box.Root, $"clone -q \"{remote}\" outra");
            box.Commit(other, "c.txt", "x\n", "De outra pessoa");
            box.Run(other, "push -q origin main");
            box.Run(path, "fetch -q origin");

            Assert.False(await popup.Sure());
            Assert.Contains("De outra pessoa", box.Run(remote, "log --format=%s main"));

            var now = new Branch() { Name = "main", Remote = "origin", Head = box.Run(path, "rev-parse origin/main") };
            Assert.False(await new PushRevision(repo, commit, now).Sure());
            Assert.True(await new PushRevision(repo, commit, now) { Force = true }.Sure(), string.Join('\n', box.Errors));
            Assert.Equal(commit.SHA, box.Run(remote, "rev-parse main"));
        }

        [System.Runtime.Versioning.SupportedOSPlatform("linux")]
        [Theory]
        [InlineData("{ \"Locale\": \"pt_BR\", ")]
        [InlineData("")]
        [InlineData("null")]
        public void OArquivoIlegivelEPreservado(string content)
        {
            using var box = new GitSandbox();
            var file = Path.Combine(box.Root, "sourcegit.settings");
            File.WriteAllText(file, content);

            var settings = RepositorySettings.Get(box.Root);
            settings.AddNewCustomAction();
            settings.Save();

            Assert.Contains("Unnamed Action", File.ReadAllText(file));
            var copy = Assert.Single(Directory.GetFiles(box.Root, "*.unreadable-*"));
            Assert.Equal(content, File.ReadAllText(copy));
            Assert.False(File.Exists($"{file}.tmp"));

            var pref = Path.Combine(box.Root, "preference.json");
            File.WriteAllText(pref, content);
            Assert.True(Preferences.Load(pref).IsUnreadable);
            File.WriteAllText(pref, "{}");
            Assert.False(Preferences.Load(pref).IsUnreadable);
            Assert.False(Preferences.Load(pref + "-nao-existe").IsUnreadable);

            // A cada abertura o arquivo ilegível é lido de novo, mas a cópia não se repete.
            var keys = Path.Combine(box.Root, "chaves.json");
            File.WriteAllText(keys, "{ sk-ficticia");
            for (var i = 0; i < 3; i++)
                Assert.True(SettingsFile.Preserve(keys, true));
            var saved = Assert.Single(Directory.GetFiles(box.Root, "chaves.json.unreadable-*"));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(saved));
            File.WriteAllText(keys, "{ outra");
            Assert.True(SettingsFile.Preserve(keys, true));
            Assert.Equal(2, Directory.GetFiles(box.Root, "chaves.json.unreadable-*").Length);

            SettingsFile.Write(keys, "[]", true);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(keys));

            // Sem conseguir copiar, o original não pode ser alterado.
            Assert.False(SettingsFile.Preserve(Path.Combine(box.Root, "nao-existe")));
        }

        private static PushRevision Popup(GitSandbox box, Repository repo)
        {
            var commit = new SourceGit.Models.Commit() { SHA = box.Run(repo.FullPath, "rev-parse HEAD") };
            return new PushRevision(repo, commit, repo.Branches.Find(x => x.FriendlyName == "origin/main"));
        }

        private static string Prepare(GitSandbox box)
        {
            var repo = box.Init("a");
            box.Commit(repo, "a.txt", "um\n", "Primeiro");
            box.Commit(repo, "b.txt", "um\n", "Segundo");
            return repo;
        }

        private static (string, string) WithRemote(GitSandbox box, params string[] branches)
        {
            var path = Prepare(box);
            var remote = box.Init("remoto.git", true);
            box.Run(path, $"remote add origin \"{remote}\"");
            box.Run(path, string.Join(' ', branches.Select(x => $"HEAD:refs/heads/{x}").Prepend("push -q origin main")));
            box.Run(path, "fetch -q origin");
            return (path, remote);
        }

        internal static async Task<Repository> Open(string path)
        {
            var branches = await new QueryBranches(path).GetResultAsync();
            var repo = new Repository(false, path, path + "/.git");
            Set(repo, "_branches", branches);
            Set(repo, "_remotes", new List<Remote>() { new() { Name = "origin", URL = "x" } });
            Set(repo, "_uiStates", RepositoryUIStates.Load(path + "/.git"));
            return repo;

            static void Set(Repository repo, string field, object value) =>
                typeof(Repository).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(repo, value);
        }

        private static async Task AssertEndsAfter(GitSandbox box, CancellationTokenSource cancel)
        {
            var file = Path.Combine(box.Root, "pid");
            await WaitFor(() => File.Exists(file) && File.ReadAllText(file).EndsWith('\n'));
            var folder = $"/proc/{File.ReadAllText(file).Trim()}";
            File.Delete(file);
            Assert.True(Directory.Exists(folder));
            cancel.Cancel();
            await WaitFor(() => !Directory.Exists(folder));
        }

        private static async Task WaitFor(Func<bool> condition)
        {
            var clock = Stopwatch.StartNew();
            while (!condition())
            {
                Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "Tempo esgotado");
                await Task.Delay(20);
            }
        }

        private sealed class SlowRead : Command
        {
            public SlowRead(Command other)
            {
                WorkingDirectory = other.WorkingDirectory;
                Args = other.Args;
                CancellationToken = other.CancellationToken;
            }

            public Task ReadAsync() => ReadToEndAsync();
        }
    }
}
