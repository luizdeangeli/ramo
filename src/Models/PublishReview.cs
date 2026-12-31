using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Models
{
    public enum ReviewAction { Comment, Approve, RequestChanges }
    public record ReviewBranch(string Name, string Sha);

    public class ReviewPublishUncertainException : Exception { }
    public class ReviewChangedException : Exception { }

    public partial class HostingApi
    {
        public async Task<ReviewBranch> GetReviewBranchAsync(ReviewProject project, string branch, CancellationToken token)
        {
            if (!RefName.IsValidBranchName(branch))
                throw new ArgumentException(nameof(branch));
            var suffix = (project.IsGitLab ? "repository/branches/" : "branches/") + Uri.EscapeDataString(branch);
            using var answer = await GetAsync(ProjectURL(project, suffix), token).ConfigureAwait(false);
            var item = answer.Content.RootElement;
            var commit = GetString(GetObject(item, "commit"), project.IsGitLab ? "id" : "sha");
            if (GetString(item, "name") != branch || !OperationJournal.IsCommitId(commit))
                throw new HostingApiException(HostingApiError.UnexpectedResponse);
            return new ReviewBranch(branch, commit);
        }

        public async Task<int> CreateReviewAsync(ReviewProject project, ReviewBranch source, ReviewBranch destination, string title, string body, CancellationToken token, bool draft = false)
        {
            if (source.Name == destination.Name || string.IsNullOrWhiteSpace(title))
                throw new ArgumentException(nameof(title));
            var actualSource = await GetReviewBranchAsync(project, source.Name, token).ConfigureAwait(false);
            var actualTarget = await GetReviewBranchAsync(project, destination.Name, token).ConfigureAwait(false);
            if (actualSource != source || actualTarget != destination)
                throw new ReviewChangedException();

            if (project.IsGitLab)
            {
                if (draft && !title.StartsWith("Draft:", StringComparison.OrdinalIgnoreCase) &&
                    !title.StartsWith("[Draft]", StringComparison.OrdinalIgnoreCase) &&
                    !title.StartsWith("(Draft)", StringComparison.OrdinalIgnoreCase))
                    title = $"Draft: {title}";

                return await PostReviewAsync(project, "merge_requests",
                    [("source_branch", source.Name), ("target_branch", destination.Name), ("title", title), ("description", body)],
                    "iid", token).ConfigureAwait(false);
            }
            else
            {
                return await PostReviewAsync(project, "pulls",
                    [("head", source.Name), ("base", destination.Name), ("title", title), ("body", body)],
                    "number", token, draft).ConfigureAwait(false);
            }
        }

        public async Task<int?> FindOpenReviewAsync(ReviewProject project, string source, string destination, CancellationToken token)
        {
            var head = Uri.EscapeDataString(source);
            var target = Uri.EscapeDataString(destination);
            var url = project.IsGitLab
                ? $"merge_requests?scope=all&state=opened&source_branch={head}&target_branch={target}&per_page=25"
                : $"pulls?state=open&head={Uri.EscapeDataString(project.Owner + ":" + source)}&base={target}&per_page=25";
            using var answer = await GetAsync(ProjectURL(project, url), token).ConfigureAwait(false);
            var items = ReviewEntries(answer, null);
            foreach (var item in items.EnumerateArray())
            {
                var number = Number(item, project.IsGitLab ? "iid" : "number");
                if (number <= 0)
                    continue;

                var headBranch = project.IsGitLab ? GetString(item, "source_branch") : GetString(GetObject(item, "head"), "ref");
                var baseBranch = project.IsGitLab ? GetString(item, "target_branch") : GetString(GetObject(item, "base"), "ref");
                if (headBranch != source || baseBranch != destination)
                    continue;

                if (project.IsGitLab)
                {
                    var sourceProject = Number(item, "source_project_id");
                    if (sourceProject <= 0 || sourceProject != Number(item, "target_project_id"))
                        continue;
                }
                else if (GetString(GetObject(GetObject(item, "head"), "repo"), "full_name") is not { } repository ||
                    !repository.Equals($"{project.Owner}/{project.Name}", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                return number;
            }
            return null;
        }

        public async Task PublishReviewActionAsync(ReviewProject project, int number, string reviewedHead, ReviewAction action, string body, CancellationToken token)
        {
            if (number <= 0 || !OperationJournal.IsCommitId(reviewedHead) ||
                (action != ReviewAction.Approve && string.IsNullOrWhiteSpace(body)) ||
                (project.IsGitLab && action == ReviewAction.RequestChanges))
                throw new ArgumentException(nameof(action));

            var actual = await GetPullRequestAsync(project, number, token).ConfigureAwait(false);
            if (!reviewedHead.Equals(actual.Head, StringComparison.OrdinalIgnoreCase))
                throw new ReviewChangedException();

            if (action == ReviewAction.Comment)
            {
                var path = project.IsGitLab ? $"merge_requests/{number}/notes" : $"issues/{number}/comments";
                await PostReviewAsync(project, path, [("body", body)], null, token).ConfigureAwait(false);
            }
            else if (project.IsGitLab)
            {
                await PostReviewAsync(project, $"merge_requests/{number}/approve", [("sha", reviewedHead)], null, token).ConfigureAwait(false);
            }
            else
            {
                var verdict = action == ReviewAction.Approve ? "APPROVE" : "REQUEST_CHANGES";
                await PostReviewAsync(project, $"pulls/{number}/reviews", [("commit_id", reviewedHead), ("event", verdict), ("body", body)], null, token).ConfigureAwait(false);
            }
        }

        private async Task<int> PostReviewAsync(ReviewProject project, string suffix, (string Key, string Value)[] data, string id, CancellationToken token, bool draft = false)
        {
            using var bytes = new MemoryStream();
            using (var writer = new Utf8JsonWriter(bytes))
            {
                writer.WriteStartObject();
                foreach (var (key, value) in data)
                    writer.WriteString(key, value ?? string.Empty);
                if (draft)
                    writer.WriteBoolean("draft", true);
                writer.WriteEndObject();
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, ProjectURL(project, suffix))
            {
                Content = new ByteArrayContent(bytes.ToArray()),
            };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            request.Headers.UserAgent.ParseAdd("git-client");
            if (project.IsGitLab)
                request.Headers.Add("PRIVATE-TOKEN", _token);
            else
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);

            token.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TIMEOUT);
            try
            {
                using var response = await _client.SendAsync(request, timeout.Token).ConfigureAwait(false);
                if ((int)response.StatusCode >= 500)
                    throw new ReviewPublishUncertainException();
                if (response.StatusCode is >= HttpStatusCode.MovedPermanently and < HttpStatusCode.BadRequest)
                    throw new HostingApiException(HostingApiError.Redirected);
                if (!response.IsSuccessStatusCode)
                    throw CreateError(response);

                if (id == null)
                    return 0;

                using var raw = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                using var answer = await JsonDocument.ParseAsync(raw, cancellationToken: timeout.Token).ConfigureAwait(false);
                var number = Number(answer.RootElement, id);
                if (number <= 0)
                    throw new ReviewPublishUncertainException();
                return number;
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or System.IO.IOException)
            {
                throw new ReviewPublishUncertainException();
            }
        }
    }
}
