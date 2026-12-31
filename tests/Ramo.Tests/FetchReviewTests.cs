using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SourceGit.Commands;
using SourceGit.Models;
using Xunit;

namespace Ramo.Tests
{
    public class FetchReviewTests
    {
        [Theory]
        [InlineData(HostingService.GitHub, "refs/pull/7/head")]
        [InlineData(HostingService.GitLab, "refs/merge-requests/7/head")]
        public async Task CreatesBranchAtReviewedCommitAndPreservesLocalState(HostingService service, string reference)
        {
            using var box = new GitSandbox();
            var local = box.Init("local");
            var fork = box.Init("fork");
            var remote = box.Init("remote", true);
            box.Commit(local, "file", "base", "base");
            box.Commit(fork, "other", "from fork", "proposal");
            var reviewed = box.Run(fork, "rev-parse HEAD");
            box.Run(fork, $"push {remote} HEAD:{reference}");
            box.Run(remote, "update-server-info");
            using var server = Serve(remote);
            var url = $"{server.URL}/owner/repo.git";
            box.Run(local, $"remote add origin {url}");
            var project = ReviewProject.Match(url, server.URL, service);
            var command = new FetchReview(local, new SourceGit.Models.Remote { Name = "origin", URL = url }, project) { RaiseError = false };

            File.WriteAllText(Path.Combine(local, "file"), "staged");
            box.Run(local, "add file");
            File.WriteAllText(Path.Combine(local, "file"), "unstaged");
            var previous = box.Run(local, "rev-parse HEAD");
            File.WriteAllText(Path.Combine(local, ".git", "FETCH_HEAD"), "original fetch metadata");
            var hookMarker = Path.Combine(box.Root, "checkout-ran");
            GitSandbox.WriteScript(Path.Combine(local, ".git", "hooks", "post-checkout"), $"#!/bin/sh\ntouch '{hookMarker}'\n");

            Assert.Equal(FetchReviewResult.Created, await command.CreateBranchAsync(7, reviewed, "review/topic", default));
            Assert.Equal(reviewed, box.Run(local, "rev-parse review/topic"));
            Assert.Equal("main", box.Run(local, "branch --show-current"));
            Assert.Equal(previous, box.Run(local, "rev-parse HEAD"));
            Assert.Equal("staged", box.Run(local, "show :file"));
            Assert.Equal("unstaged", File.ReadAllText(Path.Combine(local, "file")));
            Assert.Equal("original fetch metadata", File.ReadAllText(Path.Combine(local, ".git", "FETCH_HEAD")));
            Assert.False(File.Exists(hookMarker));
            Assert.Empty(box.Run(local, "for-each-ref refs/ramo/reviews refs/remotes"));

            Assert.Equal(FetchReviewResult.BranchRejected, await command.CreateBranchAsync(7, reviewed, "main", default));
            Assert.Equal(previous, box.Run(local, "rev-parse main"));
        }

        [Fact]
        public async Task ChangedProposalAndRemoteDoNotCreateABranch()
        {
            using var box = new GitSandbox();
            var local = box.Init("local");
            var fork = box.Init("fork");
            var remote = box.Init("remote", true);
            box.Commit(local, "file", "base", "local");
            box.Commit(fork, "file", "before", "reviewed");
            var reviewed = box.Run(fork, "rev-parse HEAD");
            box.Commit(fork, "file", "after", "new commit");
            box.Run(fork, $"push {remote} HEAD:refs/pull/7/head");
            box.Run(remote, "update-server-info");
            using var server = Serve(remote);
            var url = $"{server.URL}/owner/repo.git";
            box.Run(local, $"remote add origin {url}");
            var command = new FetchReview(local, new SourceGit.Models.Remote { Name = "origin", URL = url }, ReviewProject.Match(url, server.URL)) { RaiseError = false };
            Assert.Equal(FetchReviewResult.RevisionChanged, await command.CreateBranchAsync(7, reviewed, "review", default));
            Assert.Equal(FetchReviewResult.Canceled, await command.CreateBranchAsync(7, reviewed, "review", new CancellationToken(true)));
            box.Run(local, $"remote set-url origin {server.URL}/owner/other.git");
            Assert.Equal(FetchReviewResult.RemoteChanged, await command.CreateBranchAsync(7, reviewed, "review", default));
            Assert.Empty(box.Run(local, "for-each-ref refs/heads/review refs/ramo/reviews"));
        }

        private static FakeHostingServer Serve(string remote)
        {
            const string prefix = "/owner/repo.git/";
            return new FakeHostingServer((request, response) =>
            {
                if (!request.Path.StartsWith(prefix, System.StringComparison.Ordinal) || request.Path.Contains(".."))
                {
                    response.StatusCode = 404;
                    return;
                }
                var path = Path.Combine(remote, request.Path[prefix.Length..]);
                if (!File.Exists(path))
                {
                    response.StatusCode = 404;
                    return;
                }
                var bytes = File.ReadAllBytes(path);
                response.ContentType = "application/octet-stream";
                response.OutputStream.Write(bytes);
            });
        }
    }
}
