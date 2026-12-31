using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SourceGit.Models;
using Xunit;
using Git = SourceGit.Commands;

namespace Ramo.Tests
{
    public class SyncPreviewTests
    {
        [Fact]
        public async Task FirstPushPinsCommitAndShowsBinaryAndUnusualPaths()
        {
            using var box = new GitSandbox();
            var repo = box.Init("local");
            var remote = Connect(box, repo);
            box.Commit(repo, "file", "one\ntwo\n", "initial");
            File.WriteAllBytes(Path.Combine(repo, "bin\nary"), [0, 1, 2]);
            box.Run(repo, "add -A");
            box.Run(repo, "commit -m binary");
            var preview = new Git.SyncPreview(repo, remote, "main", "new", null);
            Assert.True(await preview.LoadAsync());
            Assert.Null(preview.RemoteTip);
            Assert.Equal(2, preview.Ahead);
            Assert.Equal(2, preview.FileCount);
            Assert.Equal(1, preview.Binary);
            Assert.Equal(2, preview.Added);
            Assert.True(await preview.IsCurrentAsync());
            var push = new Git.Push(repo, remote, [preview.Target(false)], false, false, false, false);
            Assert.True(await push.ExecAsync());
            Assert.Equal(preview.LocalTip, box.Run(remote.URL, "rev-parse new"));
        }

        [Fact]
        public async Task ConflictCheckNamesFilesWithoutTouchingTheRepository()
        {
            using var box = new GitSandbox();
            var repo = box.Init("local");
            box.Commit(repo, "shared", "one\n", "initial");
            box.Run(repo, "switch -c other");
            box.Commit(repo, "shared", "theirs\n", "theirs");
            box.Commit(repo, "only theirs", "x\n", "more");
            var theirs = box.Run(repo, "rev-parse HEAD");
            box.Run(repo, "switch main");
            box.Commit(repo, "shared", "ours\n", "ours");
            var ours = box.Run(repo, "rev-parse HEAD");
            var status = box.Run(repo, "status --porcelain");

            Assert.Equal(["shared"], await new Git.QueryMergeConflicts(repo, ours, theirs).GetResultAsync());
            Assert.Equal(ours, box.Run(repo, "rev-parse HEAD"));
            Assert.Equal(status, box.Run(repo, "status --porcelain"));
            Assert.False(File.Exists(Path.Combine(repo, ".git", "MERGE_HEAD")));

            // Without overlapping changes there is nothing to warn about, and anything but a commit id is not asked to git.
            box.Run(repo, "switch -c clean HEAD~1");
            box.Commit(repo, "another", "y\n", "clean");
            Assert.Empty(await new Git.QueryMergeConflicts(repo, box.Run(repo, "rev-parse HEAD"), theirs).GetResultAsync());
            Assert.Null(await new Git.QueryMergeConflicts(repo, "main", "--output=x").GetResultAsync());
            Assert.Null(await new Git.QueryMergeConflicts(repo, ours, new string('0', 40)).GetResultAsync());
        }

        [Fact]
        public async Task ForceLeaseProtectsActualPushDestinationAfterAnotherClonePushes()
        {
            using var box = new GitSandbox();
            var repo = box.Init("local");
            var remote = Connect(box, repo);
            remote.PushURL = box.Init("publish", true);
            box.Run(repo, $"remote set-url --push origin {remote.PushURL}");
            box.Commit(repo, "file", "one", "first");
            box.Run(repo, "push origin main:release");
            var other = box.Init("other");
            box.Run(other, $"remote add origin {remote.PushURL}");
            box.Run(other, "fetch origin");
            box.Run(other, "checkout -b release origin/release");
            box.Commit(other, "file", "second", "remote-only");
            box.Run(other, "push origin release");
            box.Commit(repo, "file", "two", "local-only");

            var preview = new Git.SyncPreview(repo, remote, "main", "release", null);
            Assert.True(await preview.LoadAsync());
            Assert.Equal(remote.PushURL, preview.Endpoint);
            Assert.Equal(1, preview.Ahead);
            Assert.Equal(1, preview.Behind);
            Assert.Contains("remote-only", preview.RemoteCommits);
            box.Commit(other, "file", "third", "after-preview");
            box.Run(other, "push origin release");
            var push = new Git.Push(repo, remote, [preview.Target(true)], false, false, false, false);
            Assert.False(await push.ExecAsync());
            Assert.Equal(box.Run(other, "rev-parse HEAD"), box.Run(remote.PushURL, "rev-parse release"));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task PullWithoutUpstreamIntegratesOnlyReviewedCommit(bool rebase)
        {
            using var box = new GitSandbox();
            var repo = box.Init("local");
            var remote = Connect(box, repo);
            box.Commit(repo, "file", "one", "first");
            var before = box.Run(repo, "rev-parse HEAD");
            box.Commit(repo, "file", "two", "second");
            box.Run(repo, "push origin main:topic");
            box.Run(repo, "reset --hard HEAD~1");
            File.WriteAllText(Path.Combine(repo, "extra"), "staged");
            box.Run(repo, "add extra");
            File.WriteAllText(Path.Combine(repo, "extra"), "edited");
            var preview = new Git.SyncPreview(repo, remote, "main", "topic", new MergeOptions { Rebase = rebase });
            Assert.True(await preview.LoadAsync());
            Assert.True(preview.CanFastForward);
            Assert.Equal(before, box.Run(repo, "rev-parse HEAD"));
            Assert.Equal("staged", box.Run(repo, "show :extra"));
            Assert.Equal("edited", File.ReadAllText(Path.Combine(repo, "extra")));
            box.Run(repo, "reset --hard HEAD");
            box.Run(remote.URL, $"update-ref refs/heads/topic {before}");
            Assert.True(await preview.IsCurrentAsync());
            Assert.True(await preview.Integration().ExecAsync());
            Assert.Equal(preview.RemoteTip, box.Run(repo, "rev-parse HEAD"));
        }

        [Fact]
        public async Task DivergencePredictsConflictAndSwitchingBranchInvalidatesPreview()
        {
            using var box = new GitSandbox();
            var repo = box.Init("local");
            var remote = Connect(box, repo);
            box.Commit(repo, "file", "one", "base");
            box.Commit(repo, "file", "two", "remote");
            box.Run(repo, "push origin main");
            box.Run(repo, "reset --hard HEAD~1");
            box.Commit(repo, "file", "three", "local");
            var preview = new Git.SyncPreview(repo, remote, "main", "main", new MergeOptions());
            Assert.True(await preview.LoadAsync());
            Assert.True(preview.Conflicts);
            Assert.False(preview.CanFastForward);
            Assert.Empty(box.Run(repo, "status --porcelain"));
            box.Run(repo, "checkout -b switched");
            Assert.False(await preview.IsCurrentAsync());
            Assert.False(await new Git.SyncPreview(repo, remote, "main", "main", null, new CancellationToken(true)).LoadAsync());
        }

        [Fact]
        public async Task CancelingSecondBranchSendsNothing()
        {
            using var box = new GitSandbox();
            var repo = box.Init("local");
            var remote = Connect(box, repo);
            box.Commit(repo, "file", "one", "initial");
            box.Run(repo, "branch topic");
            var model = await OutcomeTests.Open(repo);
            var reviewed = 0;
            var popup = new SourceGit.ViewModels.PushBranches(model, model.Remotes[0], null)
            {
                IsAllSelected = true,
                ConfirmPreview = _ => Task.FromResult(++reviewed == 1),
            };

            Assert.False(await popup.Sure());
            Assert.Equal(2, reviewed);
            Assert.Empty(box.Run(remote.URL, "for-each-ref"));
        }

        [Fact]
        public async Task MultipleDestinationsAndChangedRemoteCannotBeApproved()
        {
            using var box = new GitSandbox();
            var repo = box.Init("local");
            var remote = Connect(box, repo);
            box.Commit(repo, "file", "one", "initial");
            var preview = new Git.SyncPreview(repo, remote, "main", "topic", null);
            Assert.True(await preview.LoadAsync());
            var another = box.Init("another", true);
            box.Run(repo, $"remote set-url --push origin {another}");
            Assert.False(await preview.IsCurrentAsync());
            box.Run(repo, $"remote set-url --push --add origin {remote.URL}");
            var multiple = new Git.SyncPreview(repo, remote, "main", "topic", null);
            Assert.False(await multiple.LoadAsync());
            Assert.True(multiple.MultipleDestinations);
        }

        [Fact]
        public async Task LocalCommitAfterReviewPreventsSendingAndDoesNotSetTracking()
        {
            using var box = new GitSandbox();
            var repo = box.Init("local");
            var remote = Connect(box, repo);
            box.Commit(repo, "file", "one", "initial");
            var model = await OutcomeTests.Open(repo);
            var reviewed = false;
            var popup = new SourceGit.ViewModels.PushBranches(model, model.Remotes[0], null)
            {
                ConfirmPreview = _ =>
                {
                    reviewed = true;
                    box.Commit(repo, "file", "two", "not reviewed");
                    return Task.FromResult(true);
                },
            };

            Assert.False(await popup.Sure());
            Assert.True(reviewed);
            Assert.Empty(box.Run(remote.URL, "for-each-ref"));
            Assert.Empty(box.Run(repo, "config --get branch.main.remote", true));
        }

        private static Remote Connect(GitSandbox box, string repo)
        {
            var url = box.Init("remote", true);
            box.Run(repo, $"remote add origin {url}");
            return new Remote { Name = "origin", URL = url };
        }
    }
}
