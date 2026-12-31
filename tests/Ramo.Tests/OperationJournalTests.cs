using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SourceGit.Models;
using Xunit;
using Git = SourceGit.Commands;

namespace Ramo.Tests
{
    public class OperationJournalTests
    {
        private static OperationJournal Open(string path) => new(path, Path.Combine(path, ".git"), () => Assert.Fail("Journal write failed"));

        [Fact]
        public async Task DeletedBranchCanBeRecoveredAfterRestart()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "file", "one", "initial");
            box.Run(repo, "checkout -b work");
            box.Commit(repo, "file", "private-content", "private-subject");
            var sha = box.Run(repo, "rev-parse HEAD");
            box.Run(repo, "checkout main");
            var cmd = new Git.Branch(repo, "work");
            Assert.True(await Open(repo).RunAsync(OperationKind.DeleteBranch, cmd, () => cmd.DeleteLocalAsync(true), "refs/heads/work"));
            var reopened = Open(repo);
            var item = Assert.Single(reopened.Read().Entries);
            Assert.Equal(sha, item.Before);
            Assert.Null(item.After);
            Assert.Equal(OperationResult.Success, item.Result);
            Assert.DoesNotContain("private-", File.ReadAllText(Path.Combine(repo, ".git", "ramo.operations.json")));
            Assert.True(await new Git.Branch(repo, "restored").RecoverAsync(item.Before));
            Assert.Equal(sha, box.Run(repo, "rev-parse restored"));
            var reflog = box.Run(repo, "reflog --all");
            Assert.True(reopened.Clear());
            Assert.Empty(Open(repo).Read().Entries);
            Assert.Equal(reflog, box.Run(repo, "reflog --all"));
        }

        private static SourceGit.Models.ICommandLog Log() => new SourceGit.ViewModels.CommandLog("test");

        [Fact]
        public async Task CommitIsUndoneToTheStageAndRedone()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "file", "one\n", "first");
            var first = box.Run(repo, "rev-parse HEAD");
            File.WriteAllText(Path.Combine(repo, "file"), "two\n");
            File.WriteAllText(Path.Combine(repo, "untracked"), "keep\n");
            box.Run(repo, "add file");
            var journal = Open(repo);
            Assert.Null(await journal.FindUndoAsync());

            var commit = new Git.Commit(repo, "second", false, true, false, false);
            Assert.True(await journal.RunAsync(OperationKind.Commit, commit, commit.RunAsync));
            var second = box.Run(repo, "rev-parse HEAD");

            var step = await journal.FindUndoAsync();
            Assert.Equal(UndoAction.MoveBranch, step.Action);
            Assert.Equal(first, step.Target);
            Assert.False(step.IsRedo);
            Assert.True(await journal.UndoAsync(step, Log()));
            Assert.Equal(first, box.Run(repo, "rev-parse HEAD"));
            Assert.Equal("M  file\n?? untracked", box.Run(repo, "status --porcelain"));
            Assert.Equal("two\n", File.ReadAllText(Path.Combine(repo, "file")));

            // The undo is a record too: taking it back is the redo.
            var redo = await Open(repo).FindUndoAsync();
            Assert.True(redo.IsRedo);
            Assert.Equal(second, redo.Target);
            Assert.True(await journal.UndoAsync(redo, Log()));
            Assert.Equal(second, box.Run(repo, "rev-parse HEAD"));
            Assert.Equal("?? untracked", box.Run(repo, "status --porcelain"));
            Assert.False((await journal.FindUndoAsync()).IsRedo);
        }

        [Fact]
        public async Task UndoIsRefusedWhenTheBranchMovedOrIsAnother()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "file", "one\n", "first");
            box.Commit(repo, "file", "two\n", "second");
            var journal = Open(repo);
            var reset = new Git.Reset(repo, "HEAD~1", "--hard");
            Assert.True(await journal.RunAsync(OperationKind.Reset, reset, reset.ExecAsync));
            var step = await journal.FindUndoAsync();
            Assert.NotNull(step);

            // A step found before something else happened is not applied.
            box.Commit(repo, "file", "three\n", "third");
            var head = box.Run(repo, "rev-parse HEAD");
            Assert.Null(await journal.FindUndoAsync());
            Assert.False(await journal.UndoAsync(step, Log()));
            Assert.Equal(head, box.Run(repo, "rev-parse HEAD"));

            // Another branch at the same commit is not the one that was reset.
            box.Run(repo, "reset --hard HEAD~1");
            box.Run(repo, "switch -c other");
            Assert.Null(await journal.FindUndoAsync());

            // Back on it, a local change in the way stops the undo and is kept.
            box.Run(repo, "switch main");
            step = await journal.FindUndoAsync();
            Assert.Equal(UndoAction.MoveBranch, step.Action);
            File.WriteAllText(Path.Combine(repo, "file"), "local work\n");
            Assert.False(await journal.UndoAsync(step, Log()));
            Assert.Equal("local work\n", File.ReadAllText(Path.Combine(repo, "file")));

            // During a merge, HEAD is not touched.
            box.Run(repo, "checkout -- file");
            File.WriteAllText(Path.Combine(repo, ".git", "MERGE_HEAD"), box.Run(repo, "rev-parse HEAD") + "\n");
            Assert.Null(await journal.FindUndoAsync());
        }

        [Fact]
        public async Task DeletedBranchIsRestoredAndDeletedAgainOnlyAtTheSameCommit()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "file", "one", "initial");
            box.Run(repo, "branch work");
            var sha = box.Run(repo, "rev-parse work");
            var journal = Open(repo);
            var delete = new Git.Branch(repo, "work");
            Assert.True(await journal.RunAsync(OperationKind.DeleteBranch, delete, () => delete.DeleteLocalAsync(true), "refs/heads/work"));

            var step = await journal.FindUndoAsync();
            Assert.Equal(UndoAction.RestoreBranch, step.Action);
            Assert.True(await journal.UndoAsync(step, Log()));
            Assert.Equal(sha, box.Run(repo, "rev-parse work"));

            var redo = await journal.FindUndoAsync();
            Assert.Equal(UndoAction.DeleteBranch, redo.Action);
            Assert.True(redo.IsRedo);

            // The branch got a commit meanwhile: deleting it again would lose it.
            box.Run(repo, "switch work");
            Assert.Null(await journal.FindUndoAsync());
            box.Commit(repo, "file", "two", "more");
            box.Run(repo, "switch main");
            Assert.Null(await journal.FindUndoAsync());
            Assert.False(await journal.UndoAsync(redo, Log()));
            Assert.NotEqual(sha, box.Run(repo, "rev-parse work"));
        }

        [Fact]
        public async Task ResetTracksBothTipsAndDistinguishesCancellationAndFailure()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "file", "one", "first");
            box.Commit(repo, "file", "two", "second");
            var before = box.Run(repo, "rev-parse HEAD");
            var journal = Open(repo);
            var cmd = new Git.Reset(repo, "HEAD~1", "--soft") { RaiseError = false };
            Assert.True(await journal.RunAsync(OperationKind.Reset, cmd, cmd.ExecAsync));
            Assert.False(await journal.RunAsync(OperationKind.Reset, cmd, cmd.ExecAsync));
            cmd.CancellationToken = new CancellationToken(true);
            Assert.False(await journal.RunAsync(OperationKind.Reset, cmd, cmd.ExecAsync));
            var entries = Open(repo).Read().Entries;
            Assert.Equal(OperationResult.Canceled, entries[0].Result);
            Assert.Equal(OperationResult.Failed, entries[1].Result);
            Assert.Equal(OperationResult.Success, entries[2].Result);
            Assert.Equal(before, entries[2].Before);
            Assert.Equal(box.Run(repo, "rev-parse HEAD"), entries[2].After);
        }

        [Fact]
        public async Task InterruptedOperationLeavesOnlyUnconfirmedTipAndOptOutPersists()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "file", "one", "first");
            var journal = Open(repo);
            var cmd = new Git.Command();
            await Assert.ThrowsAsync<OperationCanceledException>(() => journal.RunAsync(OperationKind.Amend, cmd,
                () => throw new OperationCanceledException()));
            Assert.Equal(OperationResult.Unknown, Assert.Single(Open(repo).Read().Entries).Result);
            Assert.True(journal.SetEnabled(false));
            Assert.True(journal.Clear());
            Assert.True(await Open(repo).RunAsync(OperationKind.Reset, cmd, () => Task.FromResult(true)));
            Assert.Empty(journal.Read().Entries);
        }

        [Fact]
        public async Task ConflictIsPartialAndKeepsOriginalTip()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "file", "one", "first");
            box.Run(repo, "checkout -b work");
            box.Commit(repo, "file", "work", "work");
            box.Run(repo, "checkout main");
            box.Commit(repo, "file", "main", "main");
            var before = box.Run(repo, "rev-parse HEAD");
            var cmd = new Git.Rebase(repo, "work", false, false) { RaiseError = false };
            Assert.False(await Open(repo).RunAsync(OperationKind.Rebase, cmd, cmd.ExecAsync));
            var entry = Assert.Single(Open(repo).Read().Entries);
            Assert.Equal(before, entry.Before);
            Assert.Equal(OperationResult.Partial, entry.Result);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task RecoverPreviousTipAfterRewritingHistory(bool amend)
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "file", "one", "first");
            box.Run(repo, "checkout -b work");
            box.Commit(repo, "other", "work", "work");
            box.Run(repo, "checkout main");
            box.Commit(repo, "file", "main", "main");
            var before = box.Run(repo, "rev-parse HEAD");
            var journal = Open(repo);
            if (amend)
            {
                var cmd = new Git.Commit(repo, "changed subject", false, false, true, false);
                Assert.True(await journal.RunAsync(OperationKind.Amend, cmd, cmd.RunAsync));
            }
            else
            {
                var cmd = new Git.Rebase(repo, "work", false, false);
                Assert.True(await journal.RunAsync(OperationKind.Rebase, cmd, cmd.ExecAsync));
            }

            var head = box.Run(repo, "rev-parse HEAD");
            Assert.NotEqual(before, head);
            var entry = Assert.Single(Open(repo).Read().Entries);
            Assert.Equal(OperationResult.Success, entry.Result);
            Assert.Equal(head, entry.After);
            Assert.True(await new Git.Branch(repo, "restored").RecoverAsync(entry.Before));
            Assert.Equal(before, box.Run(repo, "rev-parse restored"));
            Assert.Equal(head, box.Run(repo, "rev-parse HEAD"));
            Assert.Empty(box.Run(repo, "status --porcelain"));
        }

        [Fact]
        public async Task ReflogUsesEventTimeAndDoesNotPersistGitMessages()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "file", "one", "first");
            box.Commit(repo, "file", "two", "second");
            var tip = box.Run(repo, "rev-parse HEAD");
            box.Run(repo, "reset --hard HEAD~1");
            var entries = await new Git.QueryRecoveryLog(repo).GetResultAsync();
            Assert.Equal(3, entries.Count);
            Assert.Equal(tip, entries[1].Before);
            Assert.Equal("HEAD@{1}", entries[1].Reference);
            Assert.Equal(OperationKind.Reflog, entries[1].Kind);
            Assert.Empty(Open(repo).Read().Entries);
            box.Run(repo, "reflog expire --expire=all --all");
            Assert.Empty(await new Git.QueryRecoveryLog(repo).GetResultAsync());
        }

        [Fact]
        public void RetentionPrunesExpiredAndExcessEntriesOnRead()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            var path = Path.Combine(repo, ".git", "ramo.operations.json");
            var expired = "{\"Time\":\"2000-01-01T00:00:00Z\"}";
            File.WriteAllText(path, "{\"Entries\":[" + expired + "," +
                string.Join(",", System.Linq.Enumerable.Repeat("{}", 205)) + "]}");
            Assert.Equal(200, Open(repo).Read().Entries.Count);
            Assert.DoesNotContain("2000-01-01", File.ReadAllText(path));
        }

        [Fact]
        public async Task InvalidHistoryDoesNotPreventGitOrOverwriteEvidence()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            var file = Path.Combine(repo, ".git", "ramo.operations.json");
            File.WriteAllText(file, "invalid");
            var warned = false;
            var journal = new OperationJournal(repo, Path.Combine(repo, ".git"), () => warned = true);
            Assert.True(await journal.RunAsync(OperationKind.Amend, new Git.Command(), () => Task.FromResult(true)));
            Assert.True(warned);
            Assert.Equal("invalid", File.ReadAllText(file));
        }
    }
}
