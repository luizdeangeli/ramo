using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Web;

namespace SourceGit.Models
{
    public partial class Remote
    {
        [GeneratedRegex(@"^https?://[^/]+/.+[^/\.]$")]
        private static partial Regex REG_HTTPS();

        [GeneratedRegex(@"^git://[^/]+/.+[^/\.]$")]
        private static partial Regex REG_GIT();

        [GeneratedRegex(@"^[\w\-]+@[\w\.\-]+(\:[0-9]+)?:/?([a-zA-z0-9~%][\w\-\./~%]*)?[a-zA-Z0-9](\.git)?$")]
        private static partial Regex REG_SSH1();

        [GeneratedRegex(@"^ssh://([\w\-]+@)?[\w\.\-]+(\:[0-9]+)?/([a-zA-z0-9~%][\w\-\./~%]*)?[a-zA-Z0-9](\.git)?$")]
        private static partial Regex REG_SSH2();

        [GeneratedRegex(@"^git@([\w\.\-]+):([\w\.\-/~%]+/[\w\-\.%]+)\.git$")]
        private static partial Regex REG_TO_VISIT_URL_CAPTURE();

        // In a text. A password with `/`, `?` or `#` is only recognized after the name of the user, and one with a space only inside quotes.
        [GeneratedRegex(@"([a-zA-Z][a-zA-Z0-9+.\-]*://)([^\s/?#]*|[^\s/?#:@\[]*:(?!\d+(?:[/?#\s""']|$))[^\s]*|(?<=""[a-zA-Z][a-zA-Z0-9+.\-]*://)[^/?#""]*)@")]
        private static partial Regex REG_URL_CREDENTIALS();

        // In a single URL. When the password has `/`, `?` or `#`, what comes before looks like a host with a port that is not a number.
        [GeneratedRegex(@"^([a-zA-Z][a-zA-Z0-9+.\-]*://)(?:([^/?#]*)|([^/?#:@\[]*:(?!\d*(?:[/?#]|$)).*))@")]
        private static partial Regex REG_PASSWORD_IN_URL();

        // `http.extraHeader` as an argument or as a line of the configuration. It goes to the end of the quotes.
        [GeneratedRegex(@"(extraheader[""']?(?:\s*=\s*|\s+)[""']?[^\s:""'=]+:)[^""'\r\n]+", RegexOptions.IgnoreCase)]
        private static partial Regex REG_EXTRA_HEADER();

        [GeneratedRegex(@"(\b(?:(?:proxy-)?authorization|private-token|(?:[\w]+-)*(?:api-?key|token|secret))\s*:\s*)(?!\*\*\*)(?:(?:basic|bearer|token|negotiate)\s+)?[^\s""']+", RegexOptions.IgnoreCase)]
        private static partial Regex REG_SECRET_HEADER();

        private static readonly Regex[] URL_FORMATS = [
            REG_HTTPS(),
            REG_GIT(),
            REG_SSH1(),
            REG_SSH2(),
        ];

        private static readonly string[] TOKEN_PREFIXES = ["ghp_", "gho_", "ghu_", "ghs_", "ghr_", "github_pat_", "glpat-", "gldt-", "ATBB", "ATCTT"];

        public string Name { get; set; }
        public string URL { get; set; }
        public string PushURL { get; set; }
        public string PrivateSSHKey { get; set; }
        public bool DisableAutoFetch { get; set; }

        /// <summary>
        ///     Removes the password or access token from an URL, such as `https://user:password@host/path` and
        ///     `https://token@host/path`, to show it on screen. It also works on a text with URLs in it, such as a command line.
        /// </summary>
        public static string HidePassword(string url)
        {
            if (string.IsNullOrEmpty(url))
                return url;

            var single = REG_PASSWORD_IN_URL().Match(url);
            return single.Success ?
                HideCredentials(single) + REG_URL_CREDENTIALS().Replace(url[single.Length..], HideCredentials) :
                REG_URL_CREDENTIALS().Replace(url, HideCredentials);
        }

        /// <summary>
        ///     For what is shown or logged: besides the passwords in URLs, hides the values of the HTTP headers that identify the user.
        /// </summary>
        public static string HideSecrets(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text;

            text = REG_EXTRA_HEADER().Replace(HidePassword(text), "$1***");
            return REG_SECRET_HEADER().Replace(text, "$1***");
        }

        private static string HideCredentials(Match m)
        {
            var scheme = m.Groups[1].Value;
            var user = m.Value[scheme.Length..^1].Split(':', 2)[0];
            var isHTTP = scheme.StartsWith("http", StringComparison.OrdinalIgnoreCase);
            return user.Length == 0 || (isHTTP && LooksLikeToken(user)) ? $"{scheme}***@" : $"{scheme}{user}@";
        }

        public static bool HasPassword(string url)
        {
            return !string.IsNullOrEmpty(url) && REG_PASSWORD_IN_URL().IsMatch(url) && HidePassword(url) != url;
        }

        /// <summary>
        ///     Takes the password or the token out of an HTTP(S) URL. Returns null if there is none.
        /// </summary>
        public static URLCredential ExtractPassword(string url)
        {
            if (!HasPassword(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                return null;

            var match = REG_PASSWORD_IN_URL().Match(url);
            var scheme = match.Groups[1].Value;
            var parts = match.Value[scheme.Length..^1].Split(':', 2);
            var rest = url.Substring(match.Length);

            // It's not possible to know which `@` ends the password, and a part of it could be lost.
            if (match.Groups[3].Success && match.Groups[3].Value.Contains('@'))
                return null;

            var user = Uri.UnescapeDataString(parts[0]);
            var password = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty;

            // The services take any user name with a token, except Bitbucket.
            var tokenUser = rest.StartsWith("bitbucket.org", StringComparison.OrdinalIgnoreCase) ? "x-token-auth" : "x-access-token";
            var isToken = LooksLikeToken(parts[0]);
            if (isToken && password is "" or "x-oauth-basic")
                return new() { CleanURL = scheme + rest, Username = tokenUser, Password = user };

            if (user.Length == 0)
                return new() { CleanURL = scheme + rest, Username = tokenUser, Password = password };

            return new() { CleanURL = isToken ? scheme + rest : $"{scheme}{parts[0]}@{rest}", Username = user, Password = password };
        }

        /// <summary>
        ///     Hosting services accept the access token in the place of the user name.
        /// </summary>
        private static bool LooksLikeToken(string user)
        {
            foreach (var prefix in TOKEN_PREFIXES)
            {
                if (user.StartsWith(prefix, StringComparison.Ordinal))
                    return true;
            }

            // Tokens without a known prefix are long and have digits. An e-mail (with `@` encoded) is not a token.
            return user.Length >= 20 &&
                user.AsSpan().ContainsAnyInRange('0', '9') &&
                !user.Contains("%40", StringComparison.Ordinal) &&
                !user.Contains('@');
        }

        public static bool IsSSH(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return false;

            if (REG_SSH1().IsMatch(url))
                return true;

            return REG_SSH2().IsMatch(url);
        }

        public static bool IsValidURL(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return false;

            foreach (var fmt in URL_FORMATS)
            {
                if (fmt.IsMatch(url))
                    return true;
            }

            return url.StartsWith("file://", StringComparison.Ordinal) ||
                url.StartsWith("./", StringComparison.Ordinal) ||
                url.StartsWith("../", StringComparison.Ordinal) ||
                Directory.Exists(url);
        }

        public bool TryGetVisitURL(out string url)
        {
            url = null;

            if (URL.StartsWith("http://", StringComparison.Ordinal) || URL.StartsWith("https://", StringComparison.Ordinal))
            {
                var trimmed = URL.EndsWith(".git", StringComparison.Ordinal) ? URL.Substring(0, URL.Length - 4) : URL;
                var uri = new Uri(trimmed);
                if (uri.Port != 80 && uri.Port != 443)
                    url = $"{uri.Scheme}://{uri.Host}:{uri.Port}{uri.AbsolutePath}";
                else
                    url = $"{uri.Scheme}://{uri.Host}{uri.AbsolutePath}";
                return true;
            }

            var match = REG_TO_VISIT_URL_CAPTURE().Match(URL);
            if (match.Success)
            {
                var host = match.Groups[1].Value;

                // Bitbucket Cloud serves SSH from `ssh.bitbucket.org`, but its web pages live on `bitbucket.org`.
                if (host.Equals("ssh.bitbucket.org", StringComparison.Ordinal))
                    host = "bitbucket.org";

                var supportHTTPS = HTTPSValidator.IsSupported(host);
                var scheme = supportHTTPS ? "https" : "http";
                url = $"{scheme}://{host}/{match.Groups[2].Value}";
                return true;
            }

            return false;
        }

        public bool TryGetCreatePullRequestURL(out string url, string mergeBranch)
        {
            url = null;

            if (!TryGetVisitURL(out var baseURL))
                return false;

            var uri = new Uri(baseURL);
            var host = uri.Host;
            var encodedBranch = HttpUtility.UrlEncode(mergeBranch);

            if (host.Contains("github.com", StringComparison.Ordinal))
            {
                url = $"{baseURL}/compare/{encodedBranch}?expand=1";
                return true;
            }

            if (host.Contains("gitlab", StringComparison.Ordinal))
            {
                url = $"{baseURL}/-/merge_requests/new?merge_request%5Bsource_branch%5D={encodedBranch}";
                return true;
            }

            if (host.Equals("gitee.com", StringComparison.Ordinal))
            {
                url = $"{baseURL}/pulls/new?source={encodedBranch}";
                return true;
            }

            if (host.Equals("bitbucket.org", StringComparison.Ordinal))
            {
                url = $"{baseURL}/pull-requests/new?source={encodedBranch}";
                return true;
            }

            if (host.Equals("gitea.org", StringComparison.Ordinal))
            {
                url = $"{baseURL}/compare/{encodedBranch}";
                return true;
            }

            if (host.Contains("azure.com", StringComparison.Ordinal) ||
                host.Contains("visualstudio.com", StringComparison.Ordinal))
            {
                url = $"{baseURL}/pullrequestcreate?sourceRef={encodedBranch}";
                return true;
            }

            return false;
        }
    }
}
