using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Models
{
    public record ReviewPipeline(long Id, long ProjectId, string Sha, string Name, string Status)
    {
        public string Label => $"{Name}  ·  {Status}";
    }

    public record ReviewStep(string Name, string Status, TimeSpan? Duration);
    public record ReviewJob(long Id, string Name, string Status, TimeSpan? Duration, string Stage, List<ReviewStep> Steps)
    {
        public string Label => $"{Name}  ·  {Status}";
        public bool Failed => Status is "failed" or "failure" or "timed_out" or "startup_failure";
    }

    public record ReviewLog(string Text, bool IsExcerpt, bool TransferLimitReached);

    public partial class HostingApi
    {
        public const int REVIEW_LOG_BYTES = 64 * 1024;
        private const int REVIEW_LOG_TRANSFER_LIMIT = 8 * 1024 * 1024;

        public async Task<ReviewPage<ReviewPipeline>> GetReviewPipelinesAsync(
            ReviewProject project, int request, string sha, int page, CancellationToken token)
        {
            if (request <= 0 || page <= 0 || !OperationJournal.IsCommitId(sha))
                throw new ArgumentException(nameof(sha));

            var query = project.IsGitLab
                ? $"merge_requests/{request}/pipelines?per_page=25&page={page}"
                : $"actions/runs?head_sha={sha}&per_page=25&page={page}";
            using var answer = await GetAsync(ProjectURL(project, query), token).ConfigureAwait(false);
            var entries = ReviewEntries(answer, project.IsGitLab ? null : "workflow_runs");
            var pipelines = new List<ReviewPipeline>();
            foreach (var item in entries.EnumerateArray())
            {
                var revision = GetString(item, project.IsGitLab ? "sha" : "head_sha");
                var id = ReviewId(item, "id");
                var projectId = ReviewId(item, "project_id");
                if (id == 0 || (project.IsGitLab && projectId == 0) || !sha.Equals(revision, StringComparison.OrdinalIgnoreCase))
                    continue;

                var name = GetString(item, "name");
                pipelines.Add(new ReviewPipeline(id, projectId, revision, name ?? $"#{id}", ReviewStatus(item)));
            }
            return new ReviewPage<ReviewPipeline>(pipelines, answer.HasNextPage);
        }

        public async Task<ReviewPage<ReviewJob>> GetReviewJobsAsync(ReviewProject project, ReviewPipeline pipeline, int page, CancellationToken token)
        {
            if (page <= 0 || pipeline.Id <= 0 || !OperationJournal.IsCommitId(pipeline.Sha))
                throw new ArgumentException(nameof(pipeline));

            var suffix = project.IsGitLab
                ? $"pipelines/{pipeline.Id}/jobs?per_page=25&page={page}"
                : $"actions/runs/{pipeline.Id}/jobs?filter=latest&per_page=25&page={page}";
            using var answer = await GetAsync(PipelineURL(project, pipeline, suffix), token).ConfigureAwait(false);
            var entries = ReviewEntries(answer, project.IsGitLab ? null : "jobs");
            var jobs = new List<ReviewJob>();
            foreach (var item in entries.EnumerateArray())
            {
                var id = ReviewId(item, "id");
                var parent = project.IsGitLab ? GetObject(item, "pipeline") : item;
                var run = ReviewId(parent, project.IsGitLab ? "id" : "run_id");
                var sha = GetString(parent, project.IsGitLab ? "sha" : "head_sha");
                if (id == 0 || (run != 0 && run != pipeline.Id) ||
                    (sha != null && !sha.Equals(pipeline.Sha, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var steps = new List<ReviewStep>();
                if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("steps", out var array) && array.ValueKind == JsonValueKind.Array)
                {
                    foreach (var step in array.EnumerateArray())
                        steps.Add(new ReviewStep(GetString(step, "name"), ReviewStatus(step), ReviewDuration(step)));
                }
                jobs.Add(new ReviewJob(id, GetString(item, "name") ?? $"#{id}", ReviewStatus(item),
                    ReviewDuration(item), GetString(item, "stage"), steps));
            }
            return new ReviewPage<ReviewJob>(jobs, answer.HasNextPage);
        }

        public async Task<ReviewLog> GetReviewLogAsync(ReviewProject project, ReviewPipeline pipeline, long job, CancellationToken token)
        {
            if (job <= 0)
                throw new ArgumentException(nameof(job));
            var url = PipelineURL(project, pipeline, project.IsGitLab ? $"jobs/{job}/trace" : $"actions/jobs/{job}/logs");
            var uri = new Uri(url);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TIMEOUT);

            try
            {
                var download = false;
                for (var redirect = 0; redirect <= MAX_REDIRECTS; redirect++)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                    request.Headers.UserAgent.ParseAdd("git-client");
                    if (!download)
                    {
                        if (project.IsGitLab)
                            request.Headers.Add("PRIVATE-TOKEN", _token);
                        else
                            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
                    }

                    using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                    if (response.StatusCode is >= HttpStatusCode.MovedPermanently and < HttpStatusCode.BadRequest && response.Headers.Location is { } location)
                    {
                        var next = new Uri(uri, location);
                        if (next.UserInfo.Length > 0 || next.Fragment.Length > 0 ||
                            ((download || !IsTrusted(next)) && (project.IsGitLab || !IsGitHubLogStorage(next))))
                            throw new HostingApiException(HostingApiError.Redirected);

                        download |= !IsTrusted(next);
                        uri = next;
                        continue;
                    }

                    if (!response.IsSuccessStatusCode)
                        throw CreateError(response);

                    using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                    return await ReadLogExcerptAsync(stream, timeout.Token).ConfigureAwait(false);
                }
                throw new HostingApiException(HostingApiError.UnexpectedResponse);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new HostingApiException(HostingApiError.Timeout);
            }
            catch (Exception e) when (e is HttpRequestException or System.IO.IOException)
            {
                throw new HostingApiException(HostingApiError.NoConnection);
            }
        }

        private static bool IsGitHubLogStorage(Uri address) =>
            address.Scheme == Uri.UriSchemeHttps && address.IsDefaultPort &&
            (address.Host.EndsWith(".blob.core.windows.net", StringComparison.OrdinalIgnoreCase) ||
                address.Host.Equals("actions.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
                address.Host.EndsWith(".actions.githubusercontent.com", StringComparison.OrdinalIgnoreCase));

        private static async Task<ReviewLog> ReadLogExcerptAsync(System.IO.Stream stream, CancellationToken token)
        {
            var buffer = new byte[REVIEW_LOG_BYTES];
            int total = 0;
            while (total < REVIEW_LOG_TRANSFER_LIMIT)
            {
                var offset = total % buffer.Length;
                var read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), token).ConfigureAwait(false);
                if (read == 0)
                    break;
                total += read;
            }

            var limited = total == REVIEW_LOG_TRANSFER_LIMIT && await stream.ReadAsync(new byte[1], token).ConfigureAwait(false) > 0;
            if (total <= buffer.Length)
                return new ReviewLog(Encoding.UTF8.GetString(buffer, 0, total), limited, limited);

            var start = total % buffer.Length;
            var tail = new byte[buffer.Length];
            buffer.AsSpan(start).CopyTo(tail);
            buffer.AsSpan(0, start).CopyTo(tail.AsSpan(buffer.Length - start));
            // The retained tail can start in the middle of an encoded character.
            var skip = 0;
            while (skip < tail.Length && (tail[skip] & 0xc0) == 0x80)
                skip++;
            return new ReviewLog(Encoding.UTF8.GetString(tail, skip, tail.Length - skip), true, limited);
        }

        private string PipelineURL(ReviewProject project, ReviewPipeline pipeline, string suffix)
        {
            var original = ProjectURL(project, suffix);
            if (!project.IsGitLab)
                return original;
            if (pipeline.ProjectId <= 0)
                throw new ArgumentException(nameof(pipeline));
            // A fork pipeline can belong to a different project on the same GitLab instance.
            return $"{_baseURL}/projects/{pipeline.ProjectId}/{suffix}";
        }

        private static JsonElement ReviewEntries(Answer answer, string key)
        {
            var root = answer.Content.RootElement;
            if (key != null)
                root = root.ValueKind == JsonValueKind.Object && root.TryGetProperty(key, out var array) ? array : default;
            if (root.ValueKind != JsonValueKind.Array)
                throw new HostingApiException(HostingApiError.UnexpectedResponse);
            return root;
        }

        private static long ReviewId(JsonElement item, string key) =>
            item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var id) &&
            id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var value) && value > 0 ? value : 0;

        private static string ReviewStatus(JsonElement item) => GetString(item, "conclusion") ?? GetString(item, "status") ?? "—";

        private static TimeSpan? ReviewDuration(JsonElement item)
        {
            if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("duration", out var duration) &&
                duration.ValueKind == JsonValueKind.Number && duration.TryGetDouble(out var seconds) &&
                seconds >= 0 && seconds < TimeSpan.MaxValue.TotalSeconds)
                return TimeSpan.FromSeconds(seconds);

            if (DateTimeOffset.TryParse(GetString(item, "started_at"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var start) &&
                DateTimeOffset.TryParse(GetString(item, "completed_at") ?? GetString(item, "finished_at"),
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var end) && end >= start)
                return end - start;
            return null;
        }
    }
}
