using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SourceGit.Models;
using Xunit;

namespace Ramo.Tests
{
    public class ReviewPipelineTests
    {
        private const string Head = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private const string Old = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

        [Fact]
        public async Task GitHubDoesNotShowRunsFromAnotherCommitAndReadsFailedJobOnDemand()
        {
            using var server = new FakeHostingServer((request, response) =>
            {
                var path = request.Path;
                if (path.EndsWith("/actions/runs"))
                {
                    response.Headers["Link"] = "<https://unused.invalid/next>; rel=\"next\"";
                    FakeHostingServer.Reply(response, $$"""
                        {"workflow_runs":[{"id":11,"name":"Build","head_sha":"{{Head}}","conclusion":"failure"},
                        {"id":12,"name":"Earlier","head_sha":"{{Old}}","conclusion":"success"}]}
                        """);
                }
                else if (path.EndsWith("/actions/runs/11/jobs"))
                    FakeHostingServer.Reply(response, $$"""
                        {"jobs":[{"id":4000000001,"run_id":11,"name":"Tests","head_sha":"{{Head}}","conclusion":"failure",
                        "started_at":"2026-01-01T12:00:00Z","completed_at":"2026-01-01T12:00:08Z",
                        "steps":[{"name":"Run tests","conclusion":"failure","started_at":"2026-01-01T12:00:01Z","completed_at":"2026-01-01T12:00:04Z"}]},
                        {"id":22,"run_id":11,"head_sha":"{{Old}}","conclusion":"success"}]}
                        """);
                else if (path.EndsWith("/actions/jobs/4000000001/logs"))
                    FakeHostingServer.Reply(response, new string('a', 80003) + "\nLast failure");
                else
                    FakeHostingServer.Reply(response, "{}", 404);
            });

            var project = ReviewProject.Match(server.URL + "/owner/repo.git", server.URL);
            var api = new HostingApi(HostingService.GitHub, server.URL, "fixture");
            var page = await api.GetReviewPipelinesAsync(project, 4, Head, 1, default);
            var pipeline = Assert.Single(page.Items);
            Assert.True(page.HasNext);
            Assert.Contains($"head_sha={Head}", server.Requests.First().Query);
            var job = Assert.Single((await api.GetReviewJobsAsync(project, pipeline, 1, default)).Items);
            Assert.True(job.Failed);
            Assert.Equal(TimeSpan.FromSeconds(8), job.Duration);
            Assert.Equal(TimeSpan.FromSeconds(3), Assert.Single(job.Steps).Duration);
            Assert.Equal(2, server.Requests.Count);

            var log = await api.GetReviewLogAsync(project, pipeline, job.Id, default);
            Assert.True(log.IsExcerpt);
            Assert.False(log.TransferLimitReached);
            Assert.Equal(HostingApi.REVIEW_LOG_BYTES, log.Text.Length);
            Assert.EndsWith("Last failure", log.Text);
        }

        [Fact]
        public async Task GitLabReadsForkPipelineJobsAndDoesNotDownloadLogsAutomatically()
        {
            using var server = new FakeHostingServer((request, response) =>
            {
                var path = Uri.UnescapeDataString(request.Path);
                var body = path switch
                {
                    "/api/v4/projects/group/sub/repo/merge_requests/7/pipelines" => $$"""
                        [{"id":11,"project_id":73,"sha":"{{Head}}","status":"failed"},{"id":12,"project_id":73,"sha":"{{Old}}","status":"success"}]
                        """,
                    "/api/v4/projects/73/pipelines/11/jobs" => $$"""
                        [{"id":20,"name":"lint","stage":"verify","status":"failed","duration":2.5,"pipeline":{"id":11,"sha":"{{Head}}"} }]
                        """,
                    "/api/v4/projects/73/jobs/20/trace" => "failure details",
                    _ => null,
                };
                FakeHostingServer.Reply(response, body ?? "{}", body == null ? 404 : 200);
            });

            var project = ReviewProject.Match(server.URL + "/group/sub/repo", server.URL, HostingService.GitLab);
            var api = new HostingApi(HostingService.GitLab, server.URL, "fixture");
            var pipeline = Assert.Single((await api.GetReviewPipelinesAsync(project, 7, Head, 1, default)).Items);
            var job = Assert.Single((await api.GetReviewJobsAsync(project, pipeline, 1, default)).Items);
            Assert.Equal("verify", job.Stage);
            Assert.Equal(TimeSpan.FromSeconds(2.5), job.Duration);
            Assert.Equal(2, server.Requests.Count);
            var log = await api.GetReviewLogAsync(project, pipeline, job.Id, default);
            Assert.Equal("failure details", log.Text);
            Assert.False(log.IsExcerpt);
            Assert.All(server.Requests, x => Assert.Equal("fixture", x.PrivateToken));
        }

        [Fact]
        public async Task LogTransferLimitStopsBeforeTheEnd()
        {
            using var server = new FakeHostingServer((_, response) =>
                FakeHostingServer.Reply(response, new string('x', 8 * 1024 * 1024) + "outside transfer limit"));
            var project = ReviewProject.Match(server.URL + "/owner/repo", server.URL);
            var api = new HostingApi(HostingService.GitHub, server.URL, "fixture");
            var pipeline = new ReviewPipeline(1, 0, Head, "test", "failure");
            var log = await api.GetReviewLogAsync(project, pipeline, 2, default);

            Assert.True(log.TransferLimitReached);
            Assert.True(log.IsExcerpt);
            Assert.Equal(HostingApi.REVIEW_LOG_BYTES, log.Text.Length);
            Assert.DoesNotContain("outside transfer limit", log.Text);
        }

        [Fact]
        public async Task LogRedirectToUnknownOriginIsRefusedAndCancellationIsPreserved()
        {
            using var other = new FakeHostingServer((_, response) => FakeHostingServer.Reply(response, "unexpected"));
            using var server = new FakeHostingServer((_, response) =>
            {
                response.StatusCode = 302;
                response.RedirectLocation = other.URL + "/trace";
            });
            var project = ReviewProject.Match(server.URL + "/owner/repo", server.URL);
            var api = new HostingApi(HostingService.GitHub, server.URL, "fixture");
            var pipeline = new ReviewPipeline(1, 0, Head, "test", "failure");
            var error = await Assert.ThrowsAsync<HostingApiException>(() => api.GetReviewLogAsync(project, pipeline, 2, default));
            Assert.Equal(HostingApiError.Redirected, error.Error);
            Assert.Empty(other.Requests);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => api.GetReviewLogAsync(project, pipeline, 2, new CancellationToken(true)));
        }
    }
}
