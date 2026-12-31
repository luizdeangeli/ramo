using System.Linq;
using System.Threading.Tasks;
using SourceGit.Models;
using Xunit;

namespace Ramo.Tests
{
    public class PublishReviewTests
    {
        private const string Head = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private const string Old = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

        [Theory]
        [InlineData(HostingService.GitHub)]
        [InlineData(HostingService.GitLab)]
        public async Task StaleHeadDoesNotPublishAndApprovalIsBoundToReviewedCommit(HostingService service)
        {
            using var server = new FakeHostingServer((request, response) =>
            {
                if (request.Path.EndsWith("/7"))
                    FakeHostingServer.Reply(response, $$$"""
                        {"number":7,"iid":7,"sha":"{{{Head}}}","head":{"sha":"{{{Head}}}","ref":"topic"},"base":{"ref":"main"}}
                        """);
                else
                    FakeHostingServer.Reply(response, "{}", 201);
            });
            var project = ReviewProject.Match(server.URL + "/team/repo", server.URL, service);
            var api = new HostingApi(service, server.URL, "fixture");
            await Assert.ThrowsAsync<ReviewChangedException>(() =>
                api.PublishReviewActionAsync(project, 7, Old, ReviewAction.Approve, "checked", default));
            Assert.Single(server.Requests);
            Assert.Empty(server.Requests.First().Body);

            await api.PublishReviewActionAsync(project, 7, Head, ReviewAction.Approve, "checked", default);
            var write = server.Requests.Last();
            Assert.Contains(Head, write.Body);
            Assert.EndsWith(service == HostingService.GitLab ? "/approve" : "/reviews", write.Path);
            Assert.Equal(3, server.Requests.Count);
        }

        [Fact]
        public async Task AmbiguousCreationCanBeReconciledWithoutAnotherWrite()
        {
            using var server = new FakeHostingServer((request, response) =>
            {
                if (request.Path.EndsWith("/branches/topic"))
                    FakeHostingServer.Reply(response, $$$"""{"name":"topic","commit":{"sha":"{{{Head}}}"}}""");
                else if (request.Path.EndsWith("/branches/main"))
                    FakeHostingServer.Reply(response, $$$"""{"name":"main","commit":{"sha":"{{{Old}}}"}}""");
                else if (!string.IsNullOrEmpty(request.Body))
                    FakeHostingServer.Reply(response, "{}", 502);
                else
                    FakeHostingServer.Reply(response, """
                        [{"number":9,"head":{"ref":"topic","repo":{"full_name":"team/repo"}},"base":{"ref":"main"}}]
                        """);
            });
            var project = ReviewProject.Match(server.URL + "/team/repo", server.URL);
            var api = new HostingApi(HostingService.GitHub, server.URL, "fixture");
            await Assert.ThrowsAsync<ReviewPublishUncertainException>(() => api.CreateReviewAsync(project,
                new ReviewBranch("topic", Head), new ReviewBranch("main", Old), "Title", "local draft", default));
            Assert.Equal(9, await api.FindOpenReviewAsync(project, "topic", "main", default));
            Assert.Single(server.Requests, x => x.Body.Length > 0);
        }
    }
}
