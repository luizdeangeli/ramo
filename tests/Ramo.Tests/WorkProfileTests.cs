using System.IO;
using System.Threading.Tasks;
using SourceGit.Commands;
using SourceGit.Models;
using SourceGit.ViewModels;
using Xunit;

namespace Ramo.Tests
{
    public class WorkProfileTests
    {
        [Fact]
        public async Task ApplyingProfileChangesOnlySelectedRepository()
        {
            using var box = new GitSandbox();
            var first = box.Init("first");
            var second = box.Init("second");
            box.Run(first, "remote add origin git@example.invalid:one");
            var key = Path.Combine(box.Root, "key with spaces");
            File.WriteAllText(key, "fixture content");
            var operation = new ApplyWorkProfile(first, "Team A", "team@example.invalid", "origin", key);
            var config = Path.Combine(first, ".git", "config");
            var before = File.ReadAllText(config);
            Assert.NotNull(await operation.PreviewAsync());
            Assert.Equal(before, File.ReadAllText(config));
            Assert.True(await operation.ApplyAsync());
            Assert.Equal("Team A", box.Run(first, "config --local --get user.name"));
            Assert.Equal("team@example.invalid", box.Run(first, "config --local --get user.email"));
            Assert.Equal(key, box.Run(first, "config --local --get remote.origin.sshkey"));
            Assert.DoesNotContain("fixture content", File.ReadAllText(config));
            Assert.Empty(box.Run(second, "config --local --get user.name", true));
            Assert.False(File.Exists(config + ".lock"));
        }

        [Fact]
        public async Task ChangedOrLockedConfigIsPreserved()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            var operation = new ApplyWorkProfile(repo, "Team A", "team@example.invalid", null, null);
            Assert.NotNull(await operation.PreviewAsync());
            box.Run(repo, "config user.name External");
            Assert.False(await operation.ApplyAsync());
            Assert.Equal("External", box.Run(repo, "config user.name"));

            Assert.NotNull(await operation.PreviewAsync());
            var lockFile = Path.Combine(repo, ".git", "config.lock");
            File.WriteAllText(lockFile, "external lock");
            Assert.False(await operation.ApplyAsync());
            Assert.Equal("external lock", File.ReadAllText(lockFile));
        }

        [Fact]
        public void ProfileAccountIsMatchedByServiceHostAndUser()
        {
            var first = new HostingAccount { Host = "https://github.com", Username = "first" };
            var second = new HostingAccount { Host = "https://github.com", Username = "second" };
            Assert.Same(second, RemoteRepositories.FindProfileAccount([first, second], second.GetProfileKey()));
            Assert.Null(RemoteRepositories.FindProfileAccount([first], second.GetProfileKey()));
        }
    }
}
