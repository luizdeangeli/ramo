using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

using SourceGit.Commands;
using Xunit;

namespace Ramo.Tests
{
    public class RevisionAndTagTests
    {
        [Fact]
        public async Task ResolveOQueOUsuarioDigita()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "a.txt", "1", "um");
            box.Commit(repo, "a.txt", "2", "dois");
            box.Run(repo, "tag -a v1 -m v1 HEAD~1");

            var first = box.Run(repo, "rev-parse HEAD~1");
            var last = box.Run(repo, "rev-parse HEAD");

            Assert.Equal(last, await new VerifyRevision(repo, "main").GetResultAsync());
            Assert.Equal(first, await new VerifyRevision(repo, "HEAD~1").GetResultAsync());
            Assert.Equal(first, await new VerifyRevision(repo, first[..8]).GetResultAsync());

            // A tag anotada leva ao commit, não ao objeto da tag.
            Assert.Equal(first, await new VerifyRevision(repo, "v1").GetResultAsync());
        }

        [Theory]
        [InlineData("nao-existe")]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        [InlineData("--all")]
        [InlineData("main\" --all \"")]
        [InlineData("main\\")]
        [InlineData("main dois")]
        public async Task RecusaOQueNaoEhUmCommit(string text)
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "a.txt", "1", "um");

            Assert.Null(await new VerifyRevision(repo, text).GetResultAsync());
            Assert.Empty(box.Errors);
        }

        [Fact]
        public async Task TagLeveEAnotada()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "a.txt", "1", "um");

            Assert.True(await new Tag(repo, "leve").AddAsync("HEAD", false));
            Assert.True(await new Tag(repo, "anotada").AddAsync("HEAD", "com acentuação", false, false));
            Assert.Equal("commit", box.Run(repo, "cat-file -t leve"));
            Assert.Equal("tag", box.Run(repo, "cat-file -t anotada"));
            Assert.Equal("com acentuação", box.Run(repo, "tag -l --format=%(contents) anotada"));
        }

        [Fact]
        public async Task SoMoveATagQuandoPedido()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "a.txt", "1", "um");
            box.Run(repo, "tag v1");
            box.Commit(repo, "a.txt", "2", "dois");
            var first = box.Run(repo, "rev-parse HEAD~1");
            var last = box.Run(repo, "rev-parse HEAD");

            Assert.False(await new Tag(repo, "v1").AddAsync("HEAD", false));
            Assert.Equal(first, box.Run(repo, "rev-parse v1"));

            Assert.True(await new Tag(repo, "v1").AddAsync("HEAD", true));
            Assert.Equal(last, box.Run(repo, "rev-parse v1"));
        }

        [Fact]
        public async Task PararDeRastrearMantemOArquivo()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "a b.txt", "1", "um");
            File.WriteAllText(Path.Combine(repo, "a b.txt"), "alterado");

            Assert.True(await new Remove(repo, ["a b.txt"], true).ExecAsync());
            Assert.Equal("alterado", File.ReadAllText(Path.Combine(repo, "a b.txt")));
            Assert.Equal("", box.Run(repo, "ls-files"));
        }

        [Fact]
        public async Task ExcluirApagaOArquivo()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "a.txt", "1", "um");
            box.Commit(repo, "b.txt", "1", "dois");

            Assert.True(await new Remove(repo, new List<string> { "a.txt" }).ExecAsync());
            Assert.False(File.Exists(Path.Combine(repo, "a.txt")));
            Assert.Equal("b.txt", box.Run(repo, "ls-files"));
        }
    }
}
