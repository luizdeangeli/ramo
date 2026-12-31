using System.IO;
using System.Threading.Tasks;

using SourceGit.Models;
using Xunit;

namespace Ramo.Tests
{
    public class InteractiveRebaseTests
    {
        private static InteractiveRebaseJobCollection NewCollection() => new()
        {
            Jobs =
            [
                new() { SHA = "1111111111111111111111111111111111111111", Action = InteractiveRebaseAction.Pick, Message = "um" },
                new() { SHA = "2222222222222222222222222222222222222222", Action = InteractiveRebaseAction.Reword, Message = "dois, com acentuação" },
                new() { SHA = "3333333333333333333333333333333333333333", Action = InteractiveRebaseAction.Drop, Message = "três" },
            ]
        };

        [Fact]
        public async Task ARebaseLevaAsBranchesEmpilhadasQuandoPedido()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "base", "1\n", "base");
            box.Run(repo, "switch -c parte-1");
            box.Commit(repo, "a", "a\n", "parte 1");
            box.Run(repo, "switch -c parte-2");
            box.Commit(repo, "b", "b\n", "parte 2");
            box.Run(repo, "switch -c parte-3");
            box.Commit(repo, "c", "c\n", "parte 3");
            box.Run(repo, "branch fora main");
            box.Run(repo, "switch main");
            box.Commit(repo, "base", "2\n", "avanço");
            box.Run(repo, "switch parte-3");
            var head = box.Run(repo, "rev-parse HEAD");
            var onto = box.Run(repo, "rev-parse main");

            // Da base para cima, sem o branch atual e sem o que não faz parte da pilha.
            Assert.Equal(["parte-1", "parte-2"], await new SourceGit.Commands.QueryStack(repo, head, onto).GetResultAsync("parte-3"));
            Assert.Empty(await new SourceGit.Commands.QueryStack(repo, "parte-3", "--all").GetResultAsync("parte-3"));

            // Sem a opção, as de baixo ficam nos commits antigos, mesmo com rebase.updateRefs ligado.
            box.Run(repo, "config rebase.updateRefs true");
            var old = box.Run(repo, "rev-parse parte-1");
            Assert.True(await new SourceGit.Commands.Rebase(repo, onto, false, true).ExecAsync());
            Assert.Equal(old, box.Run(repo, "rev-parse parte-1"));

            box.Run(repo, $"reset --hard {head}");
            Assert.True(await new SourceGit.Commands.Rebase(repo, onto, false, true, true).ExecAsync());
            Assert.Equal(box.Run(repo, "rev-parse HEAD~2"), box.Run(repo, "rev-parse parte-1"));
            Assert.Equal(box.Run(repo, "rev-parse HEAD~1"), box.Run(repo, "rev-parse parte-2"));
            Assert.Equal(onto, box.Run(repo, "rev-parse HEAD~3"));
            Assert.Equal(box.Run(repo, "rev-parse main~1"), box.Run(repo, "rev-parse fora"));
        }

        [Fact]
        public void EscreveAListaNaOrdem()
        {
            using var box = new GitSandbox();
            var file = Path.Combine(box.Root, "todo");
            NewCollection().WriteTodoList(file);

            Assert.Equal(
                ["p 1111111111111111111111111111111111111111", "r 2222222222222222222222222222222222222222", "d 3333333333333333333333333333333333333333"],
                File.ReadAllLines(file));
        }

        [Theory]
        [InlineData("p 1111111 um\nr 2222222 dois\n", "dois, com acentuação")]
        [InlineData("pick 1111111\n", "um")]
        [InlineData("p 1111111 um\nreword 2222222222222222222222222222222222222222\n\n", "dois, com acentuação")]
        public void EncontraOCommitAtual(string done, string expected)
        {
            using var box = new GitSandbox();
            var file = Path.Combine(box.Root, "done");
            File.WriteAllText(file, done);

            Assert.Equal(expected, NewCollection().FindCurrentJob(file)?.Message);
        }

        [Theory]
        [InlineData("")]
        [InlineData("exec make\n")]
        [InlineData("p 9999999 desconhecido\n")]
        public void SemCommitAtual(string done)
        {
            using var box = new GitSandbox();
            var file = Path.Combine(box.Root, "done");
            File.WriteAllText(file, done);

            Assert.Null(NewCollection().FindCurrentJob(file));
        }

        [Fact]
        public void GravaAMensagemDoCommitAtual()
        {
            using var box = new GitSandbox();
            var done = Path.Combine(box.Root, "done");
            var msg = Path.Combine(box.Root, "msg");
            File.WriteAllText(done, "p 1111111\nr 2222222\n");

            NewCollection().WriteCommitMessage(done, msg);
            Assert.Equal("dois, com acentuação", File.ReadAllText(msg));
        }
    }
}
