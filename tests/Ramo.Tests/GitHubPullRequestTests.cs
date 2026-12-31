using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SourceGit.Models;
using Xunit;

namespace Ramo.Tests
{
    public class GitHubPullRequestTests
    {
        [Theory]
        [InlineData("git@github.com:owner/repo.git", "https://github.com")]
        [InlineData("https://github.com/owner/repo.git", "https://github.com")]
        [InlineData("ssh://git@enterprise.example/owner/repo.git", "https://enterprise.example")]
        public void ResolvesRemoteAgainstAccount(string remote, string host)
        {
            var project = ReviewProject.Match(remote, host);
            Assert.Equal("owner", project.Owner);
            Assert.Equal("repo", project.Name);
            Assert.Equal($"{host}/owner/repo", project.WebURL);
        }

        [Theory]
        [InlineData("https://github.com.evil.invalid/owner/repo")]
        [InlineData("https://github.com:8443/owner/repo")]
        [InlineData("https://github.com/owner/repo?query=1")]
        [InlineData("file:///owner/repo")]
        public void OtherOriginsCannotUseAccount(string remote)
        {
            Assert.Null(ReviewProject.Match(remote, "https://github.com"));
        }

        [Fact]
        public async Task ReadsPagesDetailsDiffAndCommentsUsingSelectedAccount()
        {
            using var server = new FakeHostingServer((request, response) =>
            {
                var result = request.Path switch
                {
                    "/api/v3/repos/owner/repo/pulls" when request.Query.EndsWith("page=1") =>
                        """[{"number":1,"title":"First","state":"open","user":{"login":"someone"}}]""",
                    "/api/v3/repos/owner/repo/pulls" => "[]",
                    "/api/v3/repos/owner/repo/pulls/1" =>
                        """{"number":1,"merged":true,"body":"Fixes #9","head":{"ref":"topic","sha":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"},"base":{"ref":"main"}}""",
                    "/api/v3/repos/owner/repo/pulls/1/files" =>
                        """[{"filename":"file.txt","patch":"@@ -1 +1 @@","additions":1,"deletions":1}]""",
                    "/api/v3/repos/owner/repo/issues/1/comments" => """[{"body":"discussion","user":{"login":"alice"}}]""",
                    "/api/v3/repos/owner/repo/pulls/1/comments" => """[{"path":"file.txt","body":"review"}]""",
                    _ => "[]",
                };
                if (request.Path.EndsWith("/pulls") && request.Query.EndsWith("page=1"))
                    response.Headers["Link"] = "<https://untrusted.invalid/next>; rel=\"next\"";
                FakeHostingServer.Reply(response, result);
            });

            var first = new HostingApi(HostingService.GitHub, server.URL, "first-token");
            var second = new HostingApi(HostingService.GitHub, server.URL, "second-token");
            var project = ReviewProject.Match(server.URL + "/owner/repo.git", server.URL);
            var page = await first.GetPullRequestsAsync(project, "open", 1, default);
            Assert.True(page.HasNext);
            Assert.Equal("First", Assert.Single(page.Items).Title);
            Assert.Empty((await second.GetPullRequestsAsync(project, "closed", 2, default)).Items);
            var detail = await second.GetPullRequestAsync(project, 1, default);
            Assert.True(detail.Merged);
            Assert.Equal(new string('a', 40), detail.Head);
            Assert.Equal(9, Assert.Single(detail.GetReferencedIssues()));
            Assert.Contains("@@", Assert.Single((await second.GetPullRequestFilesAsync(project, 1, 1, default)).Items).Patch);
            Assert.Equal("discussion", Assert.Single((await second.GetPullRequestCommentsAsync(project, 1, false, 1, default)).Items).Body);
            Assert.Equal("review", Assert.Single((await second.GetPullRequestCommentsAsync(project, 1, true, 1, default)).Items).Body);
            Assert.Equal(6, server.Requests.Count);
            Assert.Equal("Bearer first-token", server.Requests.First().Authorization);
            Assert.All(server.Requests.Skip(1), x => Assert.Equal("Bearer second-token", x.Authorization));
        }

        [Theory]
        [InlineData(403, HostingApiError.Forbidden)]
        [InlineData(429, HostingApiError.RateLimited)]
        public async Task ReportsProviderErrorsAndSupportsCancellation(int status, HostingApiError expected)
        {
            using var server = new FakeHostingServer((_, response) => FakeHostingServer.Reply(response, "{}", status));
            var api = new HostingApi(HostingService.GitHub, server.URL, "fixture");
            var project = ReviewProject.Match(server.URL + "/owner/repo", server.URL);
            var error = await Assert.ThrowsAsync<HostingApiException>(() => api.GetPullRequestsAsync(project, "open", 1, default));
            Assert.Equal(expected, error.Error);
            await Assert.ThrowsAnyAsync<System.OperationCanceledException>(() => api.GetPullRequestsAsync(project, "open", 1, new CancellationToken(true)));
        }
    }
}
