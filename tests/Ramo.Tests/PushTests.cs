using System.Collections.Generic;
using System.Threading.Tasks;

using SourceGit.Models;
using SourceGit.ViewModels;
using Xunit;

namespace Ramo.Tests
{
    public class PushTests
    {
        [Fact]
        public async Task EnviaVariasBranchesDeUmaVez()
        {
            using var box = new GitSandbox();
            var (repo, server) = Setup(box);

            var succ = await Push(repo, new PushTarget("main", "main"), new PushTarget("nova", "destino")).ExecAsync();

            Assert.True(succ, string.Join('\n', box.Errors));
            Assert.Equal(box.Run(repo, "rev-parse main"), box.Run(server, "rev-parse main"));
            Assert.Equal(box.Run(repo, "rev-parse nova"), box.Run(server, "rev-parse destino"));
        }

        [Fact]
        public async Task RecusaDeUmaBranchNaoImpedeAsOutras()
        {
            using var box = new GitSandbox();
            var (repo, server) = Setup(box);

            // Outra pessoa enviou um commit para a main.
            var other = box.Root + "/outro";
            box.Run(box.Root, $"clone {server} {other}");
            box.Commit(other, "b.txt", "b\n", "de outra pessoa");
            box.Run(other, "push origin main");
            box.Commit(repo, "c.txt", "c\n", "local");

            var succ = await Push(repo, new PushTarget("main", "main"), new PushTarget("nova", "nova")).ExecAsync();

            Assert.False(succ);
            Assert.Equal(box.Run(other, "rev-parse main"), box.Run(server, "rev-parse main"));
            Assert.Equal(box.Run(repo, "rev-parse nova"), box.Run(server, "rev-parse nova"));

            // É por esta referência que o aplicativo sabe quais branches foram aceitas.
            Assert.Equal(box.Run(repo, "rev-parse nova"), box.Run(repo, "rev-parse refs/remotes/origin/nova"));

            var error = Assert.Single(box.Errors);
            Assert.Contains("[rejected]", error);
            Assert.DoesNotContain("Pushing to", error);
            Assert.DoesNotContain("hint:", error);
        }

        [Fact]
        public void ArgumentosDoPush()
        {
            var sha = new string('a', 40);
            var args = new SourceGit.Commands.Push("/repo", new Remote() { Name = "origin" },
                [new PushTarget("main", "main"), new PushTarget("nova", "destino") { Force = true, ExpectedHead = sha }],
                true, true, false, true).Args;

            // O force cita só a branch que precisa dele. Um "+" no refspec anularia a proteção.
            Assert.Equal(
                $"push --progress --verbose --tags --recurse-submodules=check \"--force-with-lease=refs/heads/destino:{sha}\" --no-verify " +
                "origin \"refs/heads/main:refs/heads/main\" \"refs/heads/nova:refs/heads/destino\"", args);

            var tracking = new SourceGit.Commands.Push("/repo", new Remote() { Name = "origin" }, [new PushTarget("main", "main")], false, false, true, false).Args;
            Assert.Equal("push --progress --verbose -u origin \"refs/heads/main:refs/heads/main\"", tracking);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("---")]
        [InlineData("")]
        public void SemConhecerORemotoOForceExigeQueABranchNaoExista(string head)
        {
            var target = new PushTarget("a", "b") { Force = true, ExpectedHead = head };
            Assert.Equal("--force-with-lease=refs/heads/b:", target.ToLease());
            Assert.Equal(string.Empty, new PushTarget("a", "b") { ExpectedHead = new string('a', 40) }.ToLease());
        }

        [Fact]
        public async Task ForceValeSoParaABranchAtrasada()
        {
            using var box = new GitSandbox();
            var (repo, server) = Setup(box);
            box.Run(repo, "push origin nova");

            // A main já se sabe que está atrás do remoto. A mudança na nova ainda não foi vista aqui.
            var other = Clone(box, server);
            box.Commit(other, "b.txt", "b\n", "de outra pessoa");
            box.Run(other, "push origin main");
            box.Run(repo, "fetch origin");
            box.Run(other, "push origin main:nova");
            box.Commit(repo, "c.txt", "c\n", "local");
            box.Run(repo, "branch -f nova main");

            var heads = Heads(box, repo, "main", "nova");
            var main = new PushBranchItem(Local(box, repo, "main"), "origin", heads, false);
            var nova = new PushBranchItem(Local(box, repo, "nova"), "origin", heads, false);
            await main.QueryBehindAsync(repo);
            await nova.QueryBehindAsync(repo);
            Assert.Equal(1, main.Behind);
            Assert.True(main.IsBehind);
            Assert.False(nova.IsBehind);

            var succ = await Push(repo, main.ToPushTarget(true), nova.ToPushTarget(true)).ExecAsync();

            Assert.False(succ);
            Assert.Equal(box.Run(repo, "rev-parse main"), box.Run(server, "rev-parse main"));
            Assert.Equal(box.Run(other, "rev-parse main"), box.Run(server, "rev-parse nova"));
        }

        [Fact]
        public async Task SemForceABranchAtrasadaERecusada()
        {
            using var box = new GitSandbox();
            var (repo, server) = Setup(box);
            var other = Clone(box, server);
            box.Commit(other, "b.txt", "b\n", "de outra pessoa");
            box.Run(other, "push origin main");
            box.Run(repo, "fetch origin");
            box.Commit(repo, "c.txt", "c\n", "local");

            var main = new PushBranchItem(Local(box, repo, "main"), "origin", Heads(box, repo, "main"), false);
            await main.QueryBehindAsync(repo);

            Assert.True(main.IsBehind);
            Assert.False(await Push(repo, main.ToPushTarget(false)).ExecAsync());
            Assert.Equal(box.Run(other, "rev-parse main"), box.Run(server, "rev-parse main"));
        }

        [Fact]
        public async Task ForceERecusadoSeORemotoMudouDepoisDeAberto()
        {
            using var box = new GitSandbox();
            var (repo, server) = Setup(box);
            var other = Clone(box, server);
            box.Commit(other, "b.txt", "b\n", "primeiro de outra pessoa");
            box.Run(other, "push origin main");
            box.Run(repo, "fetch origin");
            box.Commit(repo, "c.txt", "c\n", "local");

            var main = new PushBranchItem(Local(box, repo, "main"), "origin", Heads(box, repo, "main"), false);
            await main.QueryBehindAsync(repo);

            // Chega outro commit, e o fetch automático o traz enquanto o diálogo está aberto.
            box.Commit(other, "d.txt", "d\n", "segundo de outra pessoa");
            box.Run(other, "push origin main");
            box.Run(repo, "fetch origin");

            Assert.False(await Push(repo, main.ToPushTarget(true)).ExecAsync());
            Assert.Equal(box.Run(other, "rev-parse main"), box.Run(server, "rev-parse main"));
            Assert.Contains("stale info", Assert.Single(box.Errors));
        }

        [Fact]
        public async Task ForceDeUmaBranchNovaNaoSobrescreveAQueOutraPessoaCriou()
        {
            using var box = new GitSandbox();
            var (repo, server) = Setup(box);
            var target = new PushTarget("nova", "nova") { Force = true };

            // Outra pessoa cria a branch, e o fetch automático a traz enquanto o diálogo está aberto.
            var other = Clone(box, server);
            box.Commit(other, "b.txt", "b\n", "de outra pessoa");
            box.Run(other, "push origin main:nova");
            box.Run(repo, "fetch origin");

            Assert.False(await Push(repo, target).ExecAsync());
            Assert.Contains("stale info", Assert.Single(box.Errors));
            Assert.Equal(box.Run(other, "rev-parse main"), box.Run(server, "rev-parse nova"));

            Assert.True(await Push(repo, new PushTarget("nova", "outra") { Force = true, ExpectedHead = "---" }).ExecAsync());
            Assert.Equal(box.Run(repo, "rev-parse nova"), box.Run(server, "rev-parse outra"));
        }

        [Fact]
        public async Task EnviaParaBranchRemotaDeNomeNovo()
        {
            using var box = new GitSandbox();
            var (repo, server) = Setup(box);

            var item = new PushBranchItem(Local(box, repo, "nova"), "origin", Heads(box, repo, "main"), false) { Target = " revisão/nova " };
            Assert.Equal("revisão/nova", item.Target);
            Assert.True(item.HasOtherName);
            Assert.Null(PushBranches.Validate([item]));

            // Uma branch que ainda não existe no remoto nunca precisa de force.
            var target = item.ToPushTarget(true);
            Assert.False(target.Force);
            Assert.True(await Push(repo, target).ExecAsync(), string.Join('\n', box.Errors));
            Assert.Equal(box.Run(repo, "rev-parse nova"), box.Run(server, "rev-parse refs/heads/revisão/nova"));
        }

        [Fact]
        public void DestinoPadraoQuandoOUpstreamTemOutroNome()
        {
            var heads = new Dictionary<string, string>() { ["main"] = "1", ["outra"] = "2" };
            var branch = new Branch() { Name = "nova", Head = "3", Upstream = "refs/remotes/origin/main", Behind = ["x", "y"] };

            var item = new PushBranchItem(branch, "origin", heads, false);
            Assert.Equal("nova", item.Target);
            Assert.True(item.HasOtherName);
            Assert.False(item.IsTracking);
            Assert.False(item.Track);
            Assert.Equal(0, item.Behind);
            Assert.Equal(["nova", "main", "outra"], item.Targets);

            // O upstream continua podendo ser escolhido, e o aviso do diálogo já encontra o número certo de commits.
            var behind = -1;
            item.PropertyChanged += (_, e) => behind = e.PropertyName == nameof(PushBranchItem.Target) ? item.Behind : behind;
            item.Target = "main";
            Assert.Equal(2, behind);
            Assert.True(item.IsTracking);
            Assert.True(item.HasOtherName);
            Assert.Equal(2, item.Behind);

            // Quem configurou push.default=upstream quer enviar para o upstream.
            Assert.Equal("main", new PushBranchItem(branch, "origin", heads, true).Target);

            // Em outro remoto, o upstream não diz nada.
            var elsewhere = new PushBranchItem(branch, "fork", heads, true);
            Assert.Equal("nova", elsewhere.Target);
            Assert.False(elsewhere.HasOtherName);
        }

        [Fact]
        public void ValidaOsDestinos()
        {
            var a = Item("a");
            var b = Item("b");
            Assert.Null(PushBranches.Validate([a, b]));

            b.Target = "a";
            Assert.Equal("Text.PushBranches.DuplicatedTarget", PushBranches.Validate([a, b]));

            b.Target = null;
            Assert.Equal(string.Empty, b.Target);
            Assert.False(b.HasOtherName);
            Assert.Equal("Text.PushBranches.NoTarget", PushBranches.Validate([a, b]));

            b.Target = "com espaço";
            Assert.Equal("Text.PushBranches.InvalidTarget", PushBranches.Validate([a, b]));

            static PushBranchItem Item(string name) => new(new Branch() { Name = name, Head = "1" }, "origin", [], false);
        }

        [Fact]
        public void RastreioDaBranch()
        {
            var heads = new Dictionary<string, string>() { ["main"] = "1", ["outra"] = "2" };
            var tracked = new Branch() { Name = "main", Head = "1", Upstream = "refs/remotes/origin/main" };
            var item = new PushBranchItem(tracked, "origin", heads, false);
            Assert.True(item.IsTracking);
            Assert.True(item.Track);

            // Ao escolher outro destino, a branch só passa a rastreá-lo se o usuário marcar.
            item.Target = "outra";
            Assert.False(item.IsTracking);
            Assert.False(item.Track);

            var fresh = new PushBranchItem(new Branch() { Name = "nova", Head = "1" }, "origin", heads, false);
            Assert.False(fresh.IsTracking);
            Assert.True(fresh.Track);
        }

        private static (string Repo, string Server) Setup(GitSandbox box)
        {
            var server = box.Init("servidor.git", true);
            var repo = box.Init("repo");
            box.Commit(repo, "a.txt", "a\n", "primeiro");
            box.Run(repo, $"remote add origin {server}");
            box.Run(repo, "push origin main");
            box.Run(repo, "branch nova");
            return (repo, server);
        }

        private static string Clone(GitSandbox box, string server)
        {
            var path = box.Root + "/outro";
            box.Run(box.Root, $"clone {server} {path}");
            return path;
        }

        private static Branch Local(GitSandbox box, string repo, string name)
        {
            return new Branch() { Name = name, IsLocal = true, Head = box.Run(repo, $"rev-parse refs/heads/{name}") };
        }

        private static Dictionary<string, string> Heads(GitSandbox box, string repo, params string[] names)
        {
            var heads = new Dictionary<string, string>();
            foreach (var name in names)
                heads[name] = box.Run(repo, $"rev-parse refs/remotes/origin/{name}");
            return heads;
        }

        private static SourceGit.Commands.Push Push(string repo, params PushTarget[] targets)
        {
            return new SourceGit.Commands.Push(repo, new Remote() { Name = "origin" }, [.. targets], false, false, false, false);
        }
    }
}
