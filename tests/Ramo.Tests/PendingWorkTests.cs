using System;
using System.Linq;
using System.Threading.Tasks;
using SourceGit.Models;
using Xunit;

namespace Ramo.Tests
{
    public class PendingWorkTests
    {
        [Fact]
        public async Task GitHubListsReviewsOwnRequestsAndIssuesAcrossProjects()
        {
            string url = null;
            using var server = new FakeHostingServer((request, response) =>
            {
                var query = Uri.UnescapeDataString(request.Query);
                var body = request.Path != "/api/v3/search/issues" ? null :
                    query.Contains("review-requested:@me") ?
                        $$"""{"total_count":2,"items":[{"number":4,"title":"Review this","html_url":"{{url}}/owner/repo/pull/4"},{"number":5,"title":"Elsewhere","html_url":"https://elsewhere.invalid/owner/repo/pull/5"}]}""" :
                    query.Contains("author:@me") ?
                        $$"""{"items":[{"number":9,"title":"Mine","html_url":"{{url}}/other/thing/pull/9"}]}""" :
                    query.Contains("assignee:@me") ?
                        $$"""{"items":[{"number":12,"title":"Corrigir o início de sessão: não abre!","html_url":"{{url}}/owner/repo/issues/12"},{"number":0,"title":"bad","html_url":"{{url}}/owner/repo/issues/0"}]}""" :
                        null;
                if (query.Contains("author:@me"))
                    response.Headers["Link"] = $"<{url}/api/v3/search/issues?page=2>; rel=\"next\"";
                FakeHostingServer.Reply(response, body ?? "{}", body == null ? 404 : 200);
            });
            url = server.URL;

            var api = new HostingApi(HostingService.GitHub, server.URL, "fixture-token");
            var list = await api.GetPendingAsync(server.URL, "me", default);
            Assert.True(list.IsTruncated);
            Assert.Equal([PendingKind.ReviewRequested, PendingKind.Authored, PendingKind.AssignedIssue], list.Items.ConvertAll(x => x.Kind));
            Assert.Equal(["owner/repo", "other/thing", "owner/repo"], list.Items.ConvertAll(x => x.Project));
            Assert.Equal([4, 9, 12], list.Items.ConvertAll(x => x.Number));
            Assert.Equal("issue-12-corrigir-o-inicio-de-sessao-nao-abre", list.Items[2].GetBranchName());
            Assert.True(RefName.IsValidBranchName(list.Items[2].GetBranchName()));
            Assert.Equal(3, server.Requests.Count);
            Assert.All(server.Requests, r => Assert.Equal("Bearer fixture-token", r.Authorization));
            Assert.All(server.Requests, r => Assert.Contains("is:open", Uri.UnescapeDataString(r.Query)));

            // A conta de outro servidor não é consultada com este token.
            await Assert.ThrowsAsync<HostingApiException>(() => api.GetPendingAsync("https://elsewhere.invalid", "me", default));
            Assert.Equal(3, server.Requests.Count);
        }

        [Fact]
        public async Task GitLabUsesTheAccountNameAndReadsSubgroups()
        {
            string url = null;
            using var server = new FakeHostingServer((request, response) =>
            {
                var body = request.Path switch
                {
                    "/api/v4/merge_requests" when request.Query.Contains("reviewer_username=some%20one") =>
                        $$"""[{"iid":7,"title":"Review me","web_url":"{{url}}/group/sub/project/-/merge_requests/7"}]""",
                    "/api/v4/merge_requests" when request.Query.Contains("scope=created_by_me") => "[]",
                    "/api/v4/issues" when request.Query.Contains("scope=assigned_to_me") =>
                        $$"""[{"iid":3,"title":"  ","web_url":"{{url}}/group/project/-/issues/3"},{"iid":8,"title":"Do it","web_url":"{{url}}/group/project/-/issues/8"}]""",
                    _ => null,
                };
                FakeHostingServer.Reply(response, body ?? "{}", body == null ? 404 : 200);
            });
            url = server.URL;

            var api = new HostingApi(HostingService.GitLab, server.URL, "fixture-token");
            var list = await api.GetPendingAsync(server.URL, "some one", default);
            Assert.False(list.IsTruncated);
            Assert.Equal(2, list.Items.Count);
            Assert.Equal("group/sub/project", list.Items[0].Project);
            Assert.Equal(PendingKind.AssignedIssue, list.Items[1].Kind);
            Assert.Equal("issue-8-do-it", list.Items[1].GetBranchName());
            Assert.All(server.Requests, r => Assert.Contains("state=opened", r.Query));
            Assert.All(server.Requests, r => Assert.Equal("fixture-token", r.PrivateToken));
            Assert.Equal("issue-1", new PendingItem(PendingKind.AssignedIssue, 1, "a/b", "日本語", "x").GetBranchName());
            Assert.True(new PendingItem(PendingKind.AssignedIssue, 1, "a/b", string.Concat(Enumerable.Repeat("palavra ", 40)), "x").GetBranchName().Length <= 60);
        }
    }
}
