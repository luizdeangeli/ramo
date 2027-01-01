using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Models
{
    public enum BoardChecks { None, Running, Failed, Passed }
    public enum BoardReview { None, Approved, ChangesRequested }

    /// <summary>
    ///     A pull request or merge request, as much as the board shows of it.
    /// </summary>
    public class BoardRequest
    {
        public int Number { get; init; }
        public string Title { get; init; }
        public string Author { get; init; }
        /// <summary>The name of the branch that is proposed, in the same project.</summary>
        public string Source { get; init; }
        public string Head { get; init; }
        public string URL { get; init; }
        public bool IsMergeRequest { get; init; }
        public bool IsMerged { get; init; }
        public bool IsDraft { get; set; }
        public bool HasConflict { get; set; }
        /// <summary>The provider says that it can be merged now, by the rules of the project.</summary>
        public bool IsReady { get; set; }
        public BoardChecks Checks { get; set; }
        public BoardReview Review { get; set; }

        public string Label => $"{(IsMergeRequest ? '!' : '#')}{Number}";
    }

    public record BoardRequestList(List<BoardRequest> Items, bool IsTruncated);

    public partial class HostingApi
    {
        /// <summary>The open requests that are asked about one by one, the most recently updated first.</summary>
        public const int BOARD_DETAILS = 20;

        /// <summary>
        ///     Reads the open requests of a project and the ones merged lately. Only reads. A request whose branch is in
        ///     another project (a fork) is left out, because its branch is not one of this repository.
        /// </summary>
        public async Task<BoardRequestList> GetBoardRequestsAsync(ReviewProject project, DateTimeOffset now, CancellationToken token)
        {
            var gitLab = project.IsGitLab;
            var open = await ReadReviewPageAsync(project, gitLab ?
                "merge_requests?scope=all&state=opened&order_by=updated_at&sort=desc&per_page=100&page=1" :
                "pulls?state=open&sort=updated&direction=desc&per_page=100&page=1", item => ReadBoardRequest(project, item, false), token).ConfigureAwait(false);
            var merged = await ReadReviewPageAsync(project, gitLab ?
                "merge_requests?scope=all&state=merged&order_by=updated_at&sort=desc&per_page=50&page=1" :
                "pulls?state=closed&sort=updated&direction=desc&per_page=50&page=1", item =>
                {
                    var when = GetString(item, "merged_at");
                    if (when == null || !DateTimeOffset.TryParse(when, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) || (now - time).TotalDays > Board.MergedDays)
                        return null;
                    return ReadBoardRequest(project, item, true);
                }, token).ConfigureAwait(false);

            var items = new List<BoardRequest>();
            var truncated = open.HasNext;
            var detailed = 0;
            foreach (var request in open.Items)
            {
                if (request == null)
                    continue;

                items.Add(request);
                if (detailed++ >= BOARD_DETAILS)
                {
                    truncated = true;
                    continue;
                }

                if (gitLab)
                    await ReadGitLabStateAsync(project, request, token).ConfigureAwait(false);
                else
                    await ReadGitHubStateAsync(project, request, token).ConfigureAwait(false);
            }

            foreach (var request in merged.Items)
            {
                if (request != null)
                    items.Add(request);
            }

            return new BoardRequestList(items, truncated);
        }

        private static BoardRequest ReadBoardRequest(ReviewProject project, JsonElement item, bool merged)
        {
            var gitLab = project.IsGitLab;
            var number = Number(item, gitLab ? "iid" : "number");
            string source, head;
            bool sameProject;
            if (gitLab)
            {
                source = GetString(item, "source_branch");
                head = GetString(item, "sha");
                sameProject = ReviewId(item, "source_project_id") is var from && from != 0 && from == ReviewId(item, "target_project_id");
            }
            else
            {
                var branch = GetObject(item, "head");
                source = GetString(branch, "ref");
                head = GetString(branch, "sha");
                sameProject = $"{project.Owner}/{project.Name}".Equals(GetString(GetObject(branch, "repo"), "full_name"), StringComparison.OrdinalIgnoreCase);
            }

            if (number <= 0 || !sameProject || string.IsNullOrEmpty(source) || !OperationJournal.IsCommitId(head))
                return null;

            return new BoardRequest
            {
                Number = number,
                Title = GetString(item, "title") ?? string.Empty,
                Author = (gitLab ? GitLabAuthor(item) : Author(item)) ?? string.Empty,
                Source = source,
                Head = head,
                // Built here, so that nothing the provider answers can send the browser elsewhere.
                URL = project.RequestURL(number),
                IsMergeRequest = gitLab,
                IsMerged = merged,
                IsDraft = IsTrue(item, "draft"),
                HasConflict = gitLab && IsTrue(item, "has_conflicts"),
            };
        }

        /// <summary>
        ///     What is missing is left as unknown: a token may read the requests and not their checks.
        /// </summary>
        private async Task ReadGitHubStateAsync(ReviewProject project, BoardRequest request, CancellationToken token)
        {
            try
            {
                using var answer = await GetAsync(ProjectURL(project, $"pulls/{request.Number}"), token).ConfigureAwait(false);
                var item = answer.Content.RootElement;
                if (request.Head.Equals(GetString(GetObject(item, "head"), "sha"), StringComparison.OrdinalIgnoreCase))
                {
                    var state = GetString(item, "mergeable_state");
                    request.IsDraft = IsTrue(item, "draft");
                    request.HasConflict = state == "dirty";
                    request.IsReady = state == "clean" && !request.IsDraft;
                }
            }
            catch (HostingApiException e) when (IsMissing(e))
            {
            }

            try
            {
                using var answer = await GetAsync(ProjectURL(project, $"commits/{request.Head}/check-runs?per_page=100"), token).ConfigureAwait(false);
                var runs = GetArray(answer.Content.RootElement, "check_runs");
                if (runs.ValueKind == JsonValueKind.Array)
                {
                    var checks = BoardChecks.None;
                    foreach (var run in runs.EnumerateArray())
                    {
                        var one = GetString(run, "status") != "completed" ? BoardChecks.Running :
                            GetString(run, "conclusion") is "success" or "neutral" or "skipped" ? BoardChecks.Passed : BoardChecks.Failed;
                        checks = Worst(checks, one);
                    }
                    request.Checks = checks;
                }
            }
            catch (HostingApiException e) when (IsMissing(e))
            {
            }

            try
            {
                using var answer = await GetAsync(ProjectURL(project, $"pulls/{request.Number}/reviews?per_page=100"), token).ConfigureAwait(false);
                if (answer.Content.RootElement.ValueKind == JsonValueKind.Array)
                {
                    // The last word of each reviewer counts. A comment doesn't take back an approval.
                    var last = new Dictionary<string, BoardReview>(StringComparer.OrdinalIgnoreCase);
                    foreach (var review in answer.Content.RootElement.EnumerateArray())
                    {
                        var who = Author(review);
                        if (string.IsNullOrEmpty(who))
                            continue;

                        switch (GetString(review, "state"))
                        {
                            case "APPROVED":
                                last[who] = BoardReview.Approved;
                                break;
                            case "CHANGES_REQUESTED":
                                last[who] = BoardReview.ChangesRequested;
                                break;
                            case "DISMISSED":
                                last.Remove(who);
                                break;
                        }
                    }

                    foreach (var state in last.Values)
                    {
                        if (state == BoardReview.ChangesRequested || request.Review == BoardReview.None)
                            request.Review = state;
                    }
                }
            }
            catch (HostingApiException e) when (IsMissing(e))
            {
            }
        }

        private async Task ReadGitLabStateAsync(ReviewProject project, BoardRequest request, CancellationToken token)
        {
            try
            {
                using var answer = await GetAsync(ProjectURL(project, $"merge_requests/{request.Number}"), token).ConfigureAwait(false);
                var item = answer.Content.RootElement;
                if (request.Head.Equals(GetString(item, "sha"), StringComparison.OrdinalIgnoreCase))
                {
                    request.IsDraft = IsTrue(item, "draft");
                    request.HasConflict = IsTrue(item, "has_conflicts");
                    request.Checks = GetString(GetObject(item, "head_pipeline"), "status") switch
                    {
                        null => BoardChecks.None,
                        "success" or "skipped" or "manual" => BoardChecks.Passed,
                        "failed" or "canceled" => BoardChecks.Failed,
                        _ => BoardChecks.Running,
                    };

                    // The detailed state exists from GitLab 15.6 on. Before it, the simple one doesn't know the pipeline.
                    var detailed = GetString(item, "detailed_merge_status");
                    var can = detailed != null ? detailed == "mergeable" :
                        GetString(item, "merge_status") == "can_be_merged" && request.Checks is BoardChecks.None or BoardChecks.Passed;
                    request.IsReady = can && !request.IsDraft && !request.HasConflict;
                }
            }
            catch (HostingApiException e) when (IsMissing(e))
            {
            }

            try
            {
                using var answer = await GetAsync(ProjectURL(project, $"merge_requests/{request.Number}/approvals"), token).ConfigureAwait(false);
                var by = GetArray(answer.Content.RootElement, "approved_by");
                if (by.ValueKind == JsonValueKind.Array && by.GetArrayLength() > 0)
                    request.Review = BoardReview.Approved;
            }
            catch (HostingApiException e) when (IsMissing(e))
            {
            }
        }

        private static JsonElement GetArray(JsonElement item, string name)
        {
            return item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array ? value : default;
        }

        private static bool IsMissing(HostingApiException e) => e.Error is HostingApiError.NotFound or HostingApiError.Forbidden or HostingApiError.UnexpectedResponse;

        private static BoardChecks Worst(BoardChecks l, BoardChecks r)
        {
            if (l == BoardChecks.Failed || r == BoardChecks.Failed)
                return BoardChecks.Failed;
            if (l == BoardChecks.Running || r == BoardChecks.Running)
                return BoardChecks.Running;
            return l == BoardChecks.Passed || r == BoardChecks.Passed ? BoardChecks.Passed : BoardChecks.None;
        }
    }
}
