using System;
using System.Linq;
using System.Threading.Tasks;
using SourceGit.Models;
using Xunit;

namespace Ramo.Tests
{
    public class GitLabMergeRequestTests
    {
        [Theory]
        [InlineData("git@gitlab.com:group/sub/project.git", "https://gitlab.com")]
        [InlineData("https://example.invalid/gitlab/group/sub/project.git", "https://example.invalid/gitlab")]
        public void ResolvesNestedNamespaces(string remote, string host)
        {
            var project = ReviewProject.Match(remote, host, HostingService.GitLab);
            Assert.Equal("group/sub", project.Owner);
            Assert.Equal("projects/group%2Fsub%2Fproject", project.Path);
            Assert.Equal($"{host}/group/sub/project/-/merge_requests/7", project.RequestURL(7));
            Assert.Null(ReviewProject.Match(remote, host));
        }

        [Fact]
        public async Task ReadsGitLabMergeRequestsUsingProjectPathAndLocalNumber()
        {
            using var server = new FakeHostingServer((request, response) =>
            {
                var path = Uri.UnescapeDataString(request.Path);
                const string prefix = "/api/v4/projects/group/sub/project/merge_requests";
                var body = path switch
                {
                    prefix when request.Query.EndsWith("page=1") =>
                        """[{"id":1007,"iid":7,"title":"Review me","state":"opened","author":{"username":"one"}}]""",
                    prefix => "[]",
                    prefix + "/7" => """{"iid":7,"description":"fix","source_branch":"feature","target_branch":"main","state":"merged","sha":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}""",
                    prefix + "/7/diffs" => """[{"new_path":"a.txt","diff":"@@ -1 +1 @@"},{"new_path":"b","diff":"","too_large":true}]""",
                    prefix + "/7/discussions" => """
                        [{"notes":[{"body":"Conversation","author":{"username":"one"}},{"body":"system log","system":true}]},
                         {"notes":[{"body":"Review","position":{"old_path":"a.txt"},"author":{"username":"two"}},{"body":"Reply"}]}]
                        """,
                    prefix + "/7/related_issues" => """[{"iid":3,"title":"Issue","web_url":"https://elsewhere.invalid/issue"}]""",
                    _ => null,
                };
                if (path == prefix && request.Query.EndsWith("page=1"))
                    response.Headers["X-Next-Page"] = "2";
                FakeHostingServer.Reply(response, body ?? "{}", body == null ? 404 : 200);
            });

            var api = new HostingApi(HostingService.GitLab, server.URL, "fixture-token");
            var project = ReviewProject.Match(server.URL + "/group/sub/project.git", server.URL, HostingService.GitLab);
            var page = await api.GetPullRequestsAsync(project, "open", 1, default);
            Assert.Equal(7, Assert.Single(page.Items).Number);
            Assert.True(page.HasNext);
            Assert.Empty((await api.GetPullRequestsAsync(project, "all", 2, default)).Items);
            var detail = await api.GetPullRequestAsync(project, 7, default);
            Assert.True(detail.Merged);
            Assert.Equal(new string('a', 40), detail.Head);
            Assert.Equal("feature", detail.Source);
            var files = (await api.GetPullRequestFilesAsync(project, 7, 1, default)).Items;
            Assert.Contains("@@", files[0].Patch);
            Assert.Null(files[1].Patch);
            Assert.Equal("Conversation", Assert.Single((await api.GetPullRequestCommentsAsync(project, 7, false, 1, default)).Items).Body);
            var review = (await api.GetPullRequestCommentsAsync(project, 7, true, 1, default)).Items;
            Assert.Equal(2, review.Count);
            Assert.All(review, note => Assert.Equal("a.txt", note.Path));
            var issue = Assert.Single((await api.GetMergeRequestIssuesAsync(project, 7, 1, default)).Items);
            Assert.Contains("#3", issue.Label);
            Assert.Null(issue.URL);
            Assert.Contains("state=opened", server.Requests.First().Query);
            Assert.All(server.Requests, r =>
            {
                Assert.Equal("fixture-token", r.PrivateToken);
                Assert.True(string.IsNullOrEmpty(r.Authorization));
            });
        }

        [Theory]
        [InlineData("open", "state=opened")]
        [InlineData("closed", "state=closed")]
        [InlineData("merged", "state=merged")]
        [InlineData("all", null)]
        public async Task SendsTheSelectedGitLabState(string filter, string expected)
        {
            using var server = new FakeHostingServer((_, response) => FakeHostingServer.Reply(response, "[]"));
            var api = new HostingApi(HostingService.GitLab, server.URL, "fixture-token");
            var project = ReviewProject.Match(server.URL + "/group/project.git", server.URL, HostingService.GitLab);

            await api.GetPullRequestsAsync(project, filter, 1, default);

            var state = Assert.Single(server.Requests).Query.TrimStart('?').Split('&')
                .SingleOrDefault(part => part.StartsWith("state=", StringComparison.Ordinal));
            Assert.Equal(expected, state);
        }

        [Fact]
        public async Task RejectsUsingAnAccountFromAnotherProvider()
        {
            using var server = new FakeHostingServer((_, response) => FakeHostingServer.Reply(response, "[]"));
            var api = new HostingApi(HostingService.GitHub, server.URL, "fixture-token");
            var project = ReviewProject.Match(server.URL + "/group/project.git", server.URL, HostingService.GitLab);
            var error = await Assert.ThrowsAsync<HostingApiException>(() => api.GetPullRequestsAsync(project, "open", 1, default));
            Assert.Equal(HostingApiError.InvalidHost, error.Error);
            Assert.Empty(server.Requests);
        }
    }
}
