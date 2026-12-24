using System.IO;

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
