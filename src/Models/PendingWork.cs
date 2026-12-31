using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Models
{
    public enum PendingKind { ReviewRequested, Authored, AssignedIssue }

    /// <param name="Project">The owner and the name, as in the address of the project.</param>
    public record PendingItem(PendingKind Kind, int Number, string Project, string Title, string URL)
    {
        public bool IsIssue => Kind == PendingKind.AssignedIssue;

        /// <summary>
        ///     A branch name for the work on an issue: its number and the first words of its title.
        /// </summary>
        public string GetBranchName()
        {
            var builder = new StringBuilder($"issue-{Number}");
            var dash = true;
            foreach (var c in (Title ?? string.Empty).Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                    continue;

                if (char.IsAsciiLetterOrDigit(c))
                {
                    if (dash)
                        builder.Append('-');
                    builder.Append(char.ToLowerInvariant(c));
                    dash = false;
                }
                else
                {
                    dash = true;
                    if (builder.Length >= 48)
                        break;
                }

                if (builder.Length >= 60)
                    break;
            }

            return builder.ToString();
        }
    }

    public record PendingList(List<PendingItem> Items, bool IsTruncated);

    public partial class HostingApi
    {
        /// <summary>
        ///     What waits for the person of the account in every project of the service: reviews asked from them, their own
        ///     open requests and the issues assigned to them. Only the first page of each list is read.
        /// </summary>
        /// <param name="host">The address of the service in the account. Links to anywhere else are not kept.</param>
        public async Task<PendingList> GetPendingAsync(string host, string username, CancellationToken token)
        {
            if (!HostingAccount.TryNormalizeHost(host, out var normalized) || GetBaseURL(_service, normalized) != _baseURL)
                throw new HostingApiException(HostingApiError.InvalidHost);

            var web = new Uri(normalized).GetLeftPart(UriPartial.Authority);
            var items = new List<PendingItem>();
            var truncated = false;
            const int size = 50;

            async Task ReadAsync(PendingKind kind, string url, bool isGitLab)
            {
                using var answer = await GetAsync(url, token).ConfigureAwait(false);
                var root = answer.Content.RootElement;
                if (!isGitLab)
                {
                    if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("items", out root))
                        throw new HostingApiException(HostingApiError.UnexpectedResponse);
                }

                if (root.ValueKind != JsonValueKind.Array)
                    throw new HostingApiException(HostingApiError.UnexpectedResponse);

                truncated |= answer.HasNextPage;
                foreach (var item in root.EnumerateArray())
                {
                    var number = Number(item, isGitLab ? "iid" : "number");
                    var title = GetString(item, "title");
                    var address = GetString(item, isGitLab ? "web_url" : "html_url");
                    if (number <= 0 || string.IsNullOrWhiteSpace(title) || !Uri.TryCreate(address, UriKind.Absolute, out var link) ||
                        link.UserInfo.Length > 0 || link.GetLeftPart(UriPartial.Authority) != web)
                        continue;

                    // The project is read from the address of the item: `/owner/name/issues/1` or `/group/sub/name/-/issues/1`.
                    var path = link.AbsolutePath.Trim('/');
                    var end = path.IndexOf(isGitLab ? "/-/" : kind == PendingKind.AssignedIssue ? "/issues/" : "/pull/", StringComparison.Ordinal);
                    if (end <= 0)
                        continue;

                    items.Add(new PendingItem(kind, number, Uri.UnescapeDataString(path[..end]), title.Trim(), link.AbsoluteUri));
                }
            }

            switch (_service)
            {
                case HostingService.GitHub:
                    var search = $"{_baseURL}/search/issues?per_page={size}&sort=updated&q=";
                    await ReadAsync(PendingKind.ReviewRequested, search + Uri.EscapeDataString("is:open is:pr archived:false review-requested:@me"), false).ConfigureAwait(false);
                    await ReadAsync(PendingKind.Authored, search + Uri.EscapeDataString("is:open is:pr archived:false author:@me"), false).ConfigureAwait(false);
                    await ReadAsync(PendingKind.AssignedIssue, search + Uri.EscapeDataString("is:open is:issue archived:false assignee:@me"), false).ConfigureAwait(false);
                    break;
                case HostingService.GitLab:
                    var page = $"state=opened&order_by=updated_at&sort=desc&per_page={size}";
                    await ReadAsync(PendingKind.ReviewRequested, $"{_baseURL}/merge_requests?scope=all&reviewer_username={Uri.EscapeDataString(username ?? string.Empty)}&{page}", true).ConfigureAwait(false);
                    await ReadAsync(PendingKind.Authored, $"{_baseURL}/merge_requests?scope=created_by_me&{page}", true).ConfigureAwait(false);
                    await ReadAsync(PendingKind.AssignedIssue, $"{_baseURL}/issues?scope=assigned_to_me&{page}", true).ConfigureAwait(false);
                    break;
                default:
                    throw new HostingApiException(HostingApiError.InvalidHost);
            }

            return new PendingList(items, truncated);
        }
    }
}
