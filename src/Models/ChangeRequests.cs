using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Models
{
    public record ReviewRequest(int Number, string Title, string Author, string State, bool IsMergeRequest = false)
    {
        public string Label => $"{(IsMergeRequest ? '!' : '#')}{Number}  {Title}";
    }

    public record ReviewPage<T>(List<T> Items, bool HasNext);
    public partial record ReviewDetail(string Body, string Source, string Target, bool Merged, string Head)
    {
        public List<int> GetReferencedIssues()
        {
            var result = new List<int>();
            foreach (Match match in IssueReference().Matches(Body ?? string.Empty))
            {
                if (int.TryParse(match.Groups[1].Value, out var number) && number > 0 && !result.Contains(number))
                    result.Add(number);
                if (result.Count == 25)
                    break;
            }
            return result;
        }

        [GeneratedRegex(@"\b(?:close[sd]?|fix(?:e[sd])?|resolve[sd]?)\s+#([0-9]+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex IssueReference();
    }
    public record ReviewComment(string Author, string Body, string Path);
    public record ReviewFile(string Path, string Patch, int? Additions, int? Deletions);

    public record ReviewIssue(string Label, string URL)
    {
        public override string ToString() => Label;
    }

    public sealed partial record ReviewProject(string Host, string Owner, string Name, HostingService Service)
    {
        public bool IsGitLab => Service == HostingService.GitLab;
        public string WebURL => $"{Host}/{Owner}/{Name}";
        public string RequestsURL => $"{WebURL}/{(IsGitLab ? "-/merge_requests" : "pulls")}";
        public string RequestURL(int number) => IsGitLab ? $"{RequestsURL}/{number}" : $"{WebURL}/pull/{number}";
        public string Path => IsGitLab ? $"projects/{Uri.EscapeDataString($"{Owner}/{Name}")}" : $"repos/{Owner}/{Name}";

        public static ReviewProject Match(string remote, string host, HostingService service = HostingService.GitHub)
        {
            if (!HostingAccount.TryNormalizeHost(host, out var normalized) || !Uri.TryCreate(normalized, UriKind.Absolute, out var address))
                return null;

            string path;
            if (Uri.TryCreate(remote, UriKind.Absolute, out var url) && !string.IsNullOrEmpty(url.Host))
            {
                if (url.Scheme is not ("http" or "https" or "ssh" or "git") ||
                    !url.Host.Equals(address.Host, StringComparison.OrdinalIgnoreCase) ||
                    (url.Scheme is "http" or "https" && (url.Port != address.Port || url.Scheme != address.Scheme)) ||
                    url.Query.Length > 0 || url.Fragment.Length > 0)
                    return null;
                path = url.AbsolutePath;
            }
            else
            {
                var match = ScpRemote().Match(remote ?? "");
                if (!match.Success || !match.Groups[1].Value.Equals(address.Host, StringComparison.OrdinalIgnoreCase))
                    return null;
                path = match.Groups[2].Value;
            }

            var prefix = address.AbsolutePath.TrimEnd('/');
            path = "/" + path.Trim('/');
            if (!path.StartsWith(prefix + "/", StringComparison.Ordinal))
                return null;

            var parts = path[(prefix.Length + 1)..].Split('/');
            if (parts.Length < 2 || (service != HostingService.GitLab && parts.Length != 2))
                return null;
            var repository = parts[^1];
            if (repository.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                repository = repository[..^4];
            parts[^1] = repository;
            foreach (var part in parts)
            {
                if (!ValidPart().IsMatch(part) || part is "." or "..")
                    return null;
            }

            return new ReviewProject(normalized, string.Join('/', parts, 0, parts.Length - 1), repository, service);
        }

        [GeneratedRegex(@"^(?:[\w.-]+@)?([\w.-]+):([^?#]+)$")]
        private static partial Regex ScpRemote();

        [GeneratedRegex(@"^[a-zA-Z0-9_.-]+$")]
        private static partial Regex ValidPart();
    }

    public partial class HostingApi
    {
        public Task<ReviewPage<ReviewRequest>> GetPullRequestsAsync(ReviewProject project, string state, int page, CancellationToken token)
        {
            if (state is not ("open" or "closed" or "all") && !(project.IsGitLab && state == "merged"))
                throw new ArgumentException(nameof(state));

            if (project.IsGitLab)
            {
                var filter = state switch
                {
                    "all" => string.Empty,
                    "open" => "&state=opened",
                    _ => $"&state={state}",
                };
                return ReadReviewPageAsync(project, $"merge_requests?scope=all{filter}&order_by=updated_at&sort=desc&per_page=25&page={page}", item =>
                    new ReviewRequest(Number(item, "iid"), GetString(item, "title"), GitLabAuthor(item), GetString(item, "state"), true), token);
            }

            return ReadReviewPageAsync(project, $"pulls?state={state}&sort=updated&direction=desc&per_page=25&page={page}", item =>
                new ReviewRequest(Number(item, "number"), GetString(item, "title"), Author(item), GetString(item, "state")), token);
        }

        public async Task<ReviewDetail> GetPullRequestAsync(ReviewProject project, int number, CancellationToken token)
        {
            var collection = project.IsGitLab ? "merge_requests" : "pulls";
            using var answer = await GetAsync(ProjectURL(project, $"{collection}/{number}"), token).ConfigureAwait(false);
            var item = answer.Content.RootElement;
            if (item.ValueKind != JsonValueKind.Object || Number(item, project.IsGitLab ? "iid" : "number") != number)
                throw new HostingApiException(HostingApiError.UnexpectedResponse);
            if (project.IsGitLab)
                return new ReviewDetail(GetString(item, "description"), GetString(item, "source_branch"), GetString(item, "target_branch"), GetString(item, "state") == "merged", GetString(item, "sha") ?? GetString(GetObject(item, "diff_refs"), "head_sha"));

            return new ReviewDetail(GetString(item, "body"), GetString(GetObject(item, "head"), "ref"),
                GetString(GetObject(item, "base"), "ref"), IsTrue(item, "merged"), GetString(GetObject(item, "head"), "sha"));
        }

        public Task<ReviewPage<ReviewFile>> GetPullRequestFilesAsync(ReviewProject project, int number, int page, CancellationToken token)
        {
            if (project.IsGitLab)
                return ReadReviewPageAsync(project, $"merge_requests/{number}/diffs?per_page=25&page={page}", item =>
                    new ReviewFile(GetString(item, "new_path"), IsTrue(item, "too_large") || IsTrue(item, "collapsed") ||
                        string.IsNullOrEmpty(GetString(item, "diff")) ? null : GetString(item, "diff"), null, null), token);

            return ReadReviewPageAsync(project, $"pulls/{number}/files?per_page=25&page={page}", item =>
                new ReviewFile(GetString(item, "filename"), GetString(item, "patch"), Number(item, "additions"), Number(item, "deletions")), token);
        }

        public async Task<ReviewPage<ReviewComment>> GetPullRequestCommentsAsync(ReviewProject project, int number, bool review, int page, CancellationToken token)
        {
            if (!project.IsGitLab)
                return await ReadReviewPageAsync(project, $"{(review ? "pulls" : "issues")}/{number}/comments?per_page=25&page={page}", item =>
                    new ReviewComment(Author(item), GetString(item, "body"), GetString(item, "path")), token).ConfigureAwait(false);

            var result = await ReadReviewPageAsync(project, $"merge_requests/{number}/discussions?per_page=25&page={page}", item => item.Clone(), token).ConfigureAwait(false);
            var comments = new List<ReviewComment>();
            foreach (var thread in result.Items)
            {
                if (!thread.TryGetProperty("notes", out var notes) || notes.ValueKind != JsonValueKind.Array || notes.GetArrayLength() == 0)
                    continue;

                var position = GetObject(notes[0], "position");
                var path = GetString(position, "new_path") ?? GetString(position, "old_path");
                if ((path != null) != review)
                    continue;

                foreach (var note in notes.EnumerateArray())
                {
                    if (!IsTrue(note, "system"))
                        comments.Add(new ReviewComment(GitLabAuthor(note), GetString(note, "body"), path));
                }
            }
            return new ReviewPage<ReviewComment>(comments, result.HasNext);
        }

        public Task<ReviewPage<ReviewIssue>> GetMergeRequestIssuesAsync(ReviewProject project, int number, int page, CancellationToken token)
        {
            if (!project.IsGitLab)
                throw new ArgumentException(nameof(project));

            return ReadReviewPageAsync(project, $"merge_requests/{number}/related_issues?per_page=25&page={page}", item =>
            {
                var title = GetString(item, "title");
                var id = Number(item, "iid");
                var label = id > 0 ? $"#{id}  {title}" : $"{GetString(item, "id")}  {title}";
                var url = GetString(item, "web_url");
                if (!Uri.TryCreate(url, UriKind.Absolute, out var link) || link.UserInfo.Length > 0 ||
                    link.GetLeftPart(UriPartial.Authority) != new Uri(project.Host).GetLeftPart(UriPartial.Authority))
                    url = null;
                return new ReviewIssue(label.Trim(), url);
            }, token);
        }

        private async Task<ReviewPage<T>> ReadReviewPageAsync<T>(ReviewProject project, string path, Func<JsonElement, T> read, CancellationToken token)
        {
            using var answer = await GetAsync(ProjectURL(project, path), token).ConfigureAwait(false);
            if (answer.Content.RootElement.ValueKind != JsonValueKind.Array)
                throw new HostingApiException(HostingApiError.UnexpectedResponse);

            var entries = new List<T>();
            foreach (var item in answer.Content.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    throw new HostingApiException(HostingApiError.UnexpectedResponse);
                entries.Add(read(item));
            }
            return new ReviewPage<T>(entries, answer.HasNextPage);
        }

        private string ProjectURL(ReviewProject project, string suffix)
        {
            if (_service != project.Service || (_service != HostingService.GitHub && _service != HostingService.GitLab) || GetBaseURL(_service, project.Host) != _baseURL)
                throw new HostingApiException(HostingApiError.InvalidHost);
            return $"{_baseURL}/{project.Path}/{suffix}";
        }

        private static string Author(JsonElement item) => GetString(GetObject(item, "user"), "login");

        private static string GitLabAuthor(JsonElement item) => GetString(GetObject(item, "author"), "username");

        private static int Number(JsonElement item, string name) =>
            item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : 0;
    }
}
