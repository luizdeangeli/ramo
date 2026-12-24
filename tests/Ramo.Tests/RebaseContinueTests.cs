using System;
using System.IO;
using System.Threading.Tasks;

using SourceGit.ViewModels;
using Xunit;

namespace Ramo.Tests
{
    /// <summary>
    ///     Troca da mensagem de um commit em que o rebase parou para editar.
    /// </summary>
    public class RebaseContinueTests
    {
        [Fact]
        public async Task TrocaAMensagem()
        {
            using var box = new GitSandbox();
            var (repo, rebase) = StartRebase(box);

            Assert.True(rebase.IsStoppedToEdit);
            Assert.True(await rebase.AmendCommitMessageAsync("mensagem nova", false, false, null), string.Join('\n', box.Errors));
            await rebase.UpdateCommitMessageAsync("mensagem nova");
            box.Run(repo, "-c core.editor=true rebase --continue");

            Assert.Equal("mensagem nova", box.Run(repo, "log -1 --format=%B main"));
        }

        [Fact]
        public async Task SemMudancaOCommitFicaComoEsta()
        {
            using var box = new GitSandbox();
            var (repo, rebase) = StartRebase(box);
            var head = box.Run(repo, "rev-parse HEAD");

            Assert.True(await rebase.AmendCommitMessageAsync("segundo\n", true, false, null));
            Assert.True(await rebase.AmendCommitMessageAsync("", true, false, null));
            Assert.Equal(head, box.Run(repo, "rev-parse HEAD"));
        }

        [Fact]
        public async Task AssinaQuandoPedido()
        {
            using var box = new GitSandbox();
            var (repo, rebase) = StartRebase(box);

            Assert.True(await rebase.AmendCommitMessageAsync("mensagem nova", true, false, null));
            Assert.Equal("mensagem nova\n\nSigned-off-by: Teste <teste@example.com>", box.Run(repo, "log -1 --format=%B"));
        }

        [Fact]
        public async Task HookQueRecusaMantemOCommitEPermiteTentarDeNovo()
        {
            using var box = new GitSandbox();
            var (repo, rebase) = StartRebase(box);
            var head = box.Run(repo, "rev-parse HEAD");
            WriteHook(repo, "commit-msg", "echo 'mensagem recusada' >&2; exit 1");

            Assert.False(await rebase.AmendCommitMessageAsync("mensagem nova", false, false, null));
            Assert.Contains("mensagem recusada", Assert.Single(box.Errors));
            Assert.Equal(head, box.Run(repo, "rev-parse HEAD"));
            Assert.True(rebase.IsStoppedToEdit);

            // A mesma mensagem tem de ser usada na nova tentativa, agora sem o hook.
            Assert.True(await rebase.AmendCommitMessageAsync("mensagem nova", false, true, null));
            Assert.Equal("mensagem nova", box.Run(repo, "log -1 --format=%B"));
        }

        private static (string, RebaseInProgress) StartRebase(GitSandbox box)
        {
            var repo = box.Init("repo");
            box.Commit(repo, "a.txt", "a\n", "primeiro");
            box.Commit(repo, "a.txt", "b\n", "segundo");
            box.Run(repo, "-c sequence.editor=\"sed -i s/^pick/edit/\" rebase -i HEAD~1");
            return (repo, new RebaseInProgress(new Repository(false, repo, repo + "/.git")));
        }

        private static void WriteHook(string repo, string name, string script)
        {
            var file = Path.Combine(repo, ".git", "hooks", name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, $"#!/bin/sh\n{script}\n");
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
