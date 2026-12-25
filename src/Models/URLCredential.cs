using System;

namespace SourceGit.Models
{
    /// <summary>
    ///     Password or token that was written in the URL of a remote, where any program can read it.
    /// </summary>
    public class URLCredential
    {
        /// <summary>
        ///     The same URL without the secret.
        /// </summary>
        public string CleanURL { get; init; }
        public string Username { get; init; }
        public string Password { get; init; }

        public bool IsSameServer(string url)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out var other) &&
                Uri.TryCreate(CleanURL, UriKind.Absolute, out var self) &&
                other.Scheme == self.Scheme &&
                other.Authority == self.Authority;
        }

        /// <summary>
        ///     See https://git-scm.com/docs/git-credential#IOFMT. Returns null if git can't represent it.
        /// </summary>
        public string ToGitInput(bool includePassword)
        {
            if (!Uri.TryCreate(CleanURL, UriKind.Absolute, out var uri) || $"{Username}{Password}".AsSpan().ContainsAny('\n', '\r', '\0'))
                return null;

            var path = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
            if (path.AsSpan().ContainsAny('\n', '\r', '\0'))
                return null;

            var input = $"protocol={uri.Scheme}\nhost={uri.Authority}\npath={path}\nusername={Username}\n";
            return includePassword ? $"{input}password={Password}\n\n" : $"{input}\n";
        }
    }
}
