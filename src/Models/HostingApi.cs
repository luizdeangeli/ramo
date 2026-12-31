using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Models
{
    public enum HostingApiError
    {
        InvalidHost,
        InvalidToken,
        Unauthorized,
        Forbidden,
        RateLimited,
        NotFound,
        Redirected,
        ServerError,
        UnexpectedResponse,
        InsecureConnection,
        NoConnection,
        Timeout,
    }

    /// <param name="error">What went wrong</param>
    /// <param name="detail">Data to be shown with the message, such as a host or a time. It never has the token.</param>
    public class HostingApiException(HostingApiError error, string detail = "") : Exception($"{error} {detail}".TrimEnd())
    {
        public HostingApiError Error { get; } = error;
        public string Detail { get; } = detail;
    }

    public record HostedRepositoryList(List<HostedRepository> Repositories, bool IsTruncated);

    /// <summary>
    ///     Reads the user and the repositories of a hosting service. The token is only sent to the address of the API of the given
    ///     host, even if an answer redirects or links to another place.
    /// </summary>
    public partial class HostingApi
    {
        public const int PAGE_SIZE = 100;
        public const int MAX_PAGES = 30;

        public HostingApi(HostingService service, string host, string token)
        {
            // The preferences file may have been changed by hand.
            if (!HostingAccount.TryNormalizeHost(host, out var normalized))
                throw new HostingApiException(HostingApiError.InvalidHost);

            // Characters that are not valid in a header would raise an exception that shows the token.
            if (string.IsNullOrEmpty(token) || token.Any(c => c <= ' ' || c > '~'))
                throw new HostingApiException(HostingApiError.InvalidToken);

            _service = service;
            _token = token;
            _baseURL = GetBaseURL(service, normalized);
            _origin = new Uri(_baseURL);
        }

        public static string GetBaseURL(HostingService service, string host)
        {
            var uri = new Uri(host);
            switch (service)
            {
                case HostingService.GitLab:
                    return $"{host}/api/v4";
                case HostingService.Bitbucket:
                    return uri.Host.Equals("bitbucket.org", StringComparison.Ordinal) ? "https://api.bitbucket.org/2.0" : $"{host}/2.0";
                default:
                    if (uri.Host.Equals("github.com", StringComparison.Ordinal))
                        return "https://api.github.com";
                    if (uri.Host.EndsWith(".ghe.com", StringComparison.Ordinal))
                        return $"https://api.{uri.Host}";
                    return $"{host}/api/v3";
            }
        }

        public async Task<string> GetUsernameAsync(CancellationToken cancellation)
        {
            using var answer = await GetAsync($"{_baseURL}/user", cancellation).ConfigureAwait(false);

            var user = answer.Content.RootElement;
            var name = _service switch
            {
                HostingService.GitHub => GetString(user, "login"),
                HostingService.GitLab => GetString(user, "username"),
                _ => GetString(user, "username") ?? GetString(user, "nickname") ?? GetString(user, "display_name"),
            };

            if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl))
                throw new HostingApiException(HostingApiError.UnexpectedResponse);

            return name;
        }

        public async Task<HostedRepositoryList> GetRepositoriesAsync(CancellationToken cancellation)
        {
            var repos = new List<HostedRepository>();
            var isTruncated = false;

            if (_service == HostingService.Bitbucket)
            {
                var pages = MAX_PAGES;
                var workspaces = new List<string>();
                isTruncated = await ReadLinkedPagesAsync($"{_baseURL}/user/workspaces?pagelen={PAGE_SIZE}", pages, item =>
                {
                    if (item.TryGetProperty("workspace", out var workspace) && GetString(workspace, "slug") is { Length: > 0 } slug)
                        workspaces.Add(slug);
                }, p => pages -= p, cancellation).ConfigureAwait(false);

                foreach (var workspace in workspaces)
                {
                    if (pages <= 0)
                    {
                        isTruncated = true;
                        break;
                    }

                    var url = $"{_baseURL}/repositories/{Uri.EscapeDataString(workspace)}?role=member&pagelen={PAGE_SIZE}";
                    isTruncated |= await ReadLinkedPagesAsync(url, pages, item => Add(repos, ParseBitbucket(item)), p => pages -= p, cancellation).ConfigureAwait(false);
                }
            }
            else
            {
                var url = _service == HostingService.GitLab ?
                    $"{_baseURL}/projects?membership=true&order_by=path&sort=asc&per_page={PAGE_SIZE}" :
                    $"{_baseURL}/user/repos?sort=full_name&per_page={PAGE_SIZE}";

                for (var page = 1; ; page++)
                {
                    if (page > MAX_PAGES)
                    {
                        isTruncated = true;
                        break;
                    }

                    using var answer = await GetAsync($"{url}&page={page}", cancellation).ConfigureAwait(false);
                    if (answer.Content.RootElement.ValueKind != JsonValueKind.Array)
                        throw new HostingApiException(HostingApiError.UnexpectedResponse);

                    foreach (var item in answer.Content.RootElement.EnumerateArray())
                        Add(repos, _service == HostingService.GitLab ? ParseGitLab(item) : ParseGitHub(item));

                    if (!answer.HasNextPage)
                        break;
                }
            }

            repos.Sort((l, r) => NumericSort.Compare(l.Name, r.Name));
            return new HostedRepositoryList(repos, isTruncated);
        }

        /// <summary>
        ///     Reads a list whose answer has the address of its next page.
        /// </summary>
        /// <returns>True if there're more pages than allowed</returns>
        private async Task<bool> ReadLinkedPagesAsync(string url, int maxPages, Action<JsonElement> onItem, Action<int> onFinished, CancellationToken cancellation)
        {
            var count = 0;
            while (!string.IsNullOrEmpty(url) && count < maxPages)
            {
                using var answer = await GetAsync(url, cancellation).ConfigureAwait(false);
                count++;

                var root = answer.Content.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Array)
                    throw new HostingApiException(HostingApiError.UnexpectedResponse);

                foreach (var item in values.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object)
                        onItem(item);
                }

                url = GetString(root, "next");
            }

            onFinished(count);
            return !string.IsNullOrEmpty(url);
        }

        private sealed class Answer(JsonDocument content, bool hasNextPage) : IDisposable
        {
            public JsonDocument Content { get; } = content;
            public bool HasNextPage { get; } = hasNextPage;

            public void Dispose()
            {
                Content.Dispose();
            }
        }

        private async Task<Answer> GetAsync(string url, CancellationToken cancellation)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
                throw new HostingApiException(HostingApiError.UnexpectedResponse);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TIMEOUT);

            try
            {
                for (var redirects = 0; ; redirects++)
                {
                    if (!IsTrusted(uri))
                        throw new HostingApiException(HostingApiError.Redirected, $"{uri.Scheme}://{uri.Authority}");

                    if (redirects > MAX_REDIRECTS)
                        throw new HostingApiException(HostingApiError.UnexpectedResponse);

                    using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                    request.Headers.UserAgent.ParseAdd("git-client");
                    request.Headers.Accept.ParseAdd(_service == HostingService.GitHub ? "application/vnd.github+json" : "application/json");
                    if (_service == HostingService.GitLab)
                        request.Headers.Add("PRIVATE-TOKEN", _token);
                    else
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);

                    using var response = await _client.SendAsync(request, timeout.Token).ConfigureAwait(false);
                    if (response.StatusCode is >= HttpStatusCode.MovedPermanently and < HttpStatusCode.BadRequest && response.Headers.Location is { } location)
                    {
                        uri = new Uri(uri, location);
                        continue;
                    }

                    if (!response.IsSuccessStatusCode)
                        throw CreateError(response);

                    using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                    var content = await JsonDocument.ParseAsync(stream, default, timeout.Token).ConfigureAwait(false);
                    return new Answer(content, HasNextPage(response));
                }
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                throw new HostingApiException(HostingApiError.Timeout, uri.Host);
            }
            catch (JsonException)
            {
                throw new HostingApiException(HostingApiError.UnexpectedResponse);
            }
            catch (HttpRequestException e)
            {
                throw new HostingApiException(e.HttpRequestError switch
                {
                    HttpRequestError.SecureConnectionError => HostingApiError.InsecureConnection,
                    HttpRequestError.ConfigurationLimitExceeded or HttpRequestError.InvalidResponse => HostingApiError.UnexpectedResponse,
                    _ => HostingApiError.NoConnection,
                }, uri.Host);
            }
        }

        private bool IsTrusted(Uri uri)
        {
            return uri.Scheme.Equals(_origin.Scheme, StringComparison.Ordinal) &&
                uri.Host.Equals(_origin.Host, StringComparison.OrdinalIgnoreCase) &&
                uri.Port == _origin.Port;
        }

        private static HostingApiException CreateError(HttpResponseMessage response)
        {
            var isLimited = response.StatusCode == HttpStatusCode.TooManyRequests ||
                (response.StatusCode == HttpStatusCode.Forbidden && (response.Headers.RetryAfter != null || GetHeader(response, "x-ratelimit-remaining") == "0"));
            if (isLimited)
                return new HostingApiException(HostingApiError.RateLimited, GetRetryTime(response));

            return response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => new HostingApiException(HostingApiError.Unauthorized),
                HttpStatusCode.Forbidden => new HostingApiException(HostingApiError.Forbidden),
                HttpStatusCode.NotFound => new HostingApiException(HostingApiError.NotFound),
                >= HttpStatusCode.InternalServerError => new HostingApiException(HostingApiError.ServerError, $"{(int)response.StatusCode}"),
                _ => new HostingApiException(HostingApiError.UnexpectedResponse, $"{(int)response.StatusCode}"),
            };
        }

        private static string GetRetryTime(HttpResponseMessage response)
        {
            DateTimeOffset? time = null;
            if (response.Headers.RetryAfter is { } retry)
                time = retry.Date ?? DateTimeOffset.Now + (retry.Delta ?? TimeSpan.Zero);
            else if (long.TryParse(GetHeader(response, "x-ratelimit-reset") ?? GetHeader(response, "ratelimit-reset"), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) &&
                seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds())
                time = DateTimeOffset.FromUnixTimeSeconds(seconds);

            return time?.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty;
        }

        private static bool HasNextPage(HttpResponseMessage response)
        {
            if (!string.IsNullOrEmpty(GetHeader(response, "x-next-page")))
                return true;

            return GetHeader(response, "link")?.Contains("rel=\"next\"", StringComparison.OrdinalIgnoreCase) == true;
        }

        private static string GetHeader(HttpResponseMessage response, string name)
        {
            return response.Headers.TryGetValues(name, out var values) ? string.Join(", ", values) : null;
        }

        private static void Add(List<HostedRepository> repos, HostedRepository repo)
        {
            if (!string.IsNullOrEmpty(repo?.Name) && repo.GetCloneURL(false) != null)
                repos.Add(repo);
        }

        private static HostedRepository ParseGitHub(JsonElement item)
        {
            return new HostedRepository()
            {
                Name = GetString(item, "name"),
                FullName = GetString(item, "full_name"),
                ServiceName = nameof(HostingService.GitHub),
                HttpsURL = HostedRepository.CheckHttpsURL(GetString(item, "clone_url")),
                SshURL = HostedRepository.CheckSshURL(GetString(item, "ssh_url")),
                IsPrivate = IsTrue(item, "private"),
                IsFork = IsTrue(item, "fork"),
                IsFromOrganization = GetString(GetObject(item, "owner"), "type") == "Organization",
            };
        }

        private static HostedRepository ParseGitLab(JsonElement item)
        {
            return new HostedRepository()
            {
                Name = GetString(item, "name"),
                FullName = GetString(item, "path_with_namespace"),
                ServiceName = nameof(HostingService.GitLab),
                HttpsURL = HostedRepository.CheckHttpsURL(GetString(item, "http_url_to_repo")),
                SshURL = HostedRepository.CheckSshURL(GetString(item, "ssh_url_to_repo")),
                IsPrivate = GetString(item, "visibility") == "private",
                IsFork = GetObject(item, "forked_from_project").ValueKind == JsonValueKind.Object,
                IsFromOrganization = GetString(GetObject(item, "namespace"), "kind") == "group",
            };
        }

        private static HostedRepository ParseBitbucket(JsonElement item)
        {
            string https = null, ssh = null;
            if (GetObject(item, "links") is { ValueKind: JsonValueKind.Object } links && links.TryGetProperty("clone", out var clone) && clone.ValueKind == JsonValueKind.Array)
            {
                foreach (var link in clone.EnumerateArray())
                {
                    if (GetString(link, "name") == "https")
                        https = GetString(link, "href");
                    else if (GetString(link, "name") == "ssh")
                        ssh = GetString(link, "href");
                }
            }

            return new HostedRepository()
            {
                Name = GetString(item, "name"),
                FullName = GetString(item, "full_name"),
                ServiceName = nameof(HostingService.Bitbucket),
                HttpsURL = HostedRepository.CheckHttpsURL(https),
                SshURL = HostedRepository.CheckSshURL(ssh),
                IsPrivate = IsTrue(item, "is_private"),
                IsFork = GetObject(item, "parent").ValueKind == JsonValueKind.Object,
                IsFromOrganization = GetString(GetObject(item, "owner"), "type") == "team",
            };
        }

        private static JsonElement GetObject(JsonElement item, string name)
        {
            return item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : default;
        }

        private static string GetString(JsonElement item, string name)
        {
            return item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }

        private static bool IsTrue(JsonElement item, string name)
        {
            return item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
        }

        // Redirects are followed by hand, since the default ones may take the token to another host.
        private static readonly HttpClient _client = new(new SocketsHttpHandler()
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            Proxy = LocalBypassProxy.Instance,
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
        {
            Timeout = Timeout.InfiniteTimeSpan,
            MaxResponseContentBufferSize = 32 * 1024 * 1024,
        };

        private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(20);
        private const int MAX_REDIRECTS = 3;

        private readonly HostingService _service;
        private readonly string _token;
        private readonly string _baseURL;
        private readonly Uri _origin;
    }
}
