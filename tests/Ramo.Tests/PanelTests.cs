using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SourceGit.Commands;
using SourceGit.ViewModels;
using Xunit;
using Diagnosis = SourceGit.Models.PanelDiagnosis;

namespace Ramo.Tests
{
    public class PanelTests
    {
        private static RepositoryNode Node(string path) => new() { Id = path, Name = Path.GetFileName(path), IsRepository = true };

        [Fact]
        public async Task DiagnosticReportsConflictAndMissingUpstreamWithoutChangingTheIndex()
        {
            using var box = new GitSandbox();
            var repo = box.Init("project");
            box.Commit(repo, "file", "base", "base");
            box.Run(repo, "checkout -b secret-branch");
            box.Commit(repo, "file", "branch", "branch");
            box.Run(repo, "checkout main");
            box.Commit(repo, "file", "main", "main");
            box.Run(repo, "merge secret-branch", true);
            box.Run(repo, "remote add origin https://example.invalid/repo");
            box.Run(repo, "config branch.main.remote origin");
            box.Run(repo, "config branch.main.merge refs/heads/secret-branch");
            var index = Path.Combine(repo, ".git", "index");
            var before = File.ReadAllBytes(index);
            var node = Node(repo);
            await node.UpdateStatusAsync(true, null);
            var report = node.Diagnose(true).Report;
            Assert.Equal("merge", node.Status.Operation);
            Assert.Equal(1, node.Status.Conflicts);
            Assert.Contains("Panel.Pending", report);
            Assert.Contains("Panel.Removed", report);
            Assert.DoesNotContain("secret-branch", report);
            Assert.DoesNotContain(repo, report);
            Assert.Equal(before, File.ReadAllBytes(index));
        }

        [Fact]
        public void DiagnosticDoesNotExposeCredentialsOrServerResponse()
        {
            const string error = "fatal: Authentication failed for https://user:private@example.invalid/";
            var report = new Diagnosis(true, true, new SourceGit.Models.RepositoryStatus(), true, Diagnosis.NeedsAuthentication(error));
            Assert.Contains("Panel.Authentication", report.Report);
            Assert.DoesNotContain("private", report.Report);
            Assert.DoesNotContain("example.invalid", report.Report);
            Assert.False(Diagnosis.NeedsAuthentication("connection refused"));
            var missing = Node("/invalid");
            Assert.Equal(SourceGit.Models.PanelAction.Preferences, missing.Diagnose(false).Action);
            Assert.Equal(SourceGit.Models.PanelAction.Locate, missing.Diagnose(true).Action);
        }

        [Fact]
        public async Task SearchFindsBranchAndCountsFilesInsideUntrackedFolders()
        {
            using var box = new GitSandbox();
            var repo = box.Init("project");
            box.Commit(repo, "file", "one", "one");
            box.Run(repo, "checkout -b feature/dashboard");
            var folder = Directory.CreateDirectory(Path.Combine(repo, "folder"));
            File.WriteAllText(Path.Combine(folder.FullName, "first"), "a");
            File.WriteAllText(Path.Combine(folder.FullName, "second"), "b");
            var node = Node(repo);
            await node.UpdateStatusAsync(true, null);
            Assert.True(node.Matches("DASHBOARD"));
            Assert.True(node.Matches("project"));
            Assert.Equal(2, node.Status.LocalChanges);
            Assert.Null(node.Status.Upstream);

            box.Run(repo, "checkout --detach");
            await node.UpdateStatusAsync(true, null);
            Assert.True(node.Status.IsDetached);
            Assert.False(node.Matches("dashboard"));
            Assert.StartsWith(node.Status.CurrentBranch, box.Run(repo, "rev-parse HEAD"));
        }

        [Fact]
        public async Task FailedReadKeepsLastStatusAndNeverReportsParentRepository()
        {
            using var box = new GitSandbox();
            var parent = box.Init("parent");
            var path = box.Init("parent/child");
            var node = Node(path);
            await node.UpdateStatusAsync(true, null);
            var last = node.Status;
            Assert.NotNull(last);
            Directory.Move(Path.Combine(path, ".git"), Path.Combine(parent, "saved"));
            await node.UpdateStatusAsync(true, null);
            Assert.True(node.IsStale);
            Assert.Same(last, node.Status);
            Assert.Null(await new QueryRepositoryStatus(path).GetResultAsync());
            Assert.True((await new QueryRepositoryStatus(box.Init("bare", true)).GetResultAsync()).IsBare);
        }

        [Fact]
        public async Task LocalReadDoesNotFetchAndOnlyOptedInRepositoriesUpdate()
        {
            using var box = new GitSandbox();
            var origin = box.Init("origin");
            box.Commit(origin, "file", "one", "first");
            var nodes = new List<RepositoryNode>();
            foreach (var name in new[] { "favorite", "other", "disabled" })
            {
                box.Run(box.Root, $"clone origin {name}");
                nodes.Add(Node(Path.Combine(box.Root, name)));
            }
            box.Run(nodes[2].Id, "config remote.origin.disableautofetch true");
            box.Commit(origin, "file", "two", "second");
            box.Commit(nodes[0].Id, "local", "one", "local");
            await PanelRefresh.RunAsync(nodes, true, default);
            Assert.All(nodes, node => Assert.Equal(0, node.Status.Behind));
            Assert.Equal(1, nodes[0].Status.Ahead);

            await PanelRefresh.RunAsync(nodes, true, default, node => node.Name != "other");
            Assert.False(nodes[0].FetchFailed);
            Assert.Equal("origin/main", nodes[0].Status.Upstream);
            Assert.Equal(1, nodes[0].Status.Behind);
            Assert.Equal(1, nodes[0].Status.Ahead);
            Assert.All(nodes.Skip(1), node => Assert.Equal(0, node.Status.Behind));
            Assert.Equal("one", File.ReadAllText(Path.Combine(nodes[0].Id, "file")));

            Directory.Move(origin, origin + "-offline");
            await PanelRefresh.RunAsync(nodes, true, default, node => node.Name == "favorite");
            Assert.True(nodes[0].FetchFailed);
            Assert.False(nodes[0].IsStale);
        }

        [Fact]
        public async Task FiftyRepositoriesHandleSlowRemoteAndCancellationWithoutDuplicateFetch()
        {
            using var box = new GitSandbox();
            var nodes = Enumerable.Range(0, 50).Select(i => Node(box.Init($"repo-{i}"))).ToList();
            var remote = box.Init("remote", true);
            var slow = nodes[0];
            box.Run(slow.Id, $"remote add origin {remote}");
            var marker = Path.Combine(box.Root, "calls");
            var script = Path.Combine(box.Root, "slow");
            GitSandbox.WriteScript(script, $"#!/bin/sh\necho called >> '{marker}'\nexec sleep 30\n");
            box.Run(slow.Id, $"config remote.origin.uploadpack {script}");
            var tree = new RepositoryNode { SubNodes = [slow, new RepositoryNode { SubNodes = nodes }] };
            Assert.Equal(50, PanelRefresh.Flatten([tree]).Count);

            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var refresh = PanelRefresh.RunAsync([tree], true, cancel.Token, _ => true);
            try
            {
                while (!File.Exists(marker) || nodes[^1].Status == null)
                    await Task.Delay(20, cancel.Token);

                Assert.False(refresh.IsCompleted);
                Assert.True(nodes[^1].Matches("main"));
                await PanelRefresh.RunAsync([slow], true, cancel.Token, _ => true);
                Assert.Single(File.ReadAllLines(marker));
            }
            finally
            {
                cancel.Cancel();
                await refresh.WaitAsync(TimeSpan.FromSeconds(5));
            }
            Assert.Null(slow.Status);
            Assert.False(slow.FetchFailed);
        }
    }
}
