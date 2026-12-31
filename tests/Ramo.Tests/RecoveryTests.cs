using System.IO;
using System.Threading.Tasks;
using SourceGit.Commands;
using Xunit;

namespace Ramo.Tests
{
    public class RecoveryTests
    {
        [Theory]
        [InlineData("reset --hard HEAD~1")]
        [InlineData("commit --amend -m amended")]
        public async Task RecoveryPreservesHeadIndexAndWorktree(string operation)
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "file", "one", "first");
            box.Commit(repo, "file", "two", "second");
            var original = box.Run(repo, "rev-parse HEAD");
            box.Run(repo, operation);
            var head = box.Run(repo, "rev-parse HEAD");
            File.WriteAllText(Path.Combine(repo, "file"), "staged");
            box.Run(repo, "add file");
            File.WriteAllText(Path.Combine(repo, "file"), "unstaged");

            Assert.True(await new Branch(repo, "rescue").RecoverAsync(original));
            Assert.Equal(original, box.Run(repo, "rev-parse rescue"));
            Assert.False(await new Branch(repo, "rescue").RecoverAsync(head));
            Assert.Equal(original, box.Run(repo, "rev-parse rescue"));
            Assert.Equal("main", box.Run(repo, "branch --show-current"));
            Assert.Equal(head, box.Run(repo, "rev-parse HEAD"));
            Assert.Equal("staged", box.Run(repo, "show :file"));
            Assert.Equal("unstaged", File.ReadAllText(Path.Combine(repo, "file")));
        }

        [Fact]
        public async Task MissingCommitAndInvalidArgumentsCannotCreateBranches()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "file", "one", "first");
            Assert.False(await new Branch(repo, "missing").RecoverAsync(new string('a', 40)));
            Assert.False(await new Branch(repo, "invalid").RecoverAsync("HEAD"));
            Assert.False(await new Branch(repo, "-f").RecoverAsync(box.Run(repo, "rev-parse HEAD")));
            Assert.Equal("main", box.Run(repo, "branch --format=%(refname:short)"));
        }
    }
}
