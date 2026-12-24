using System;

namespace SourceGit.Models
{
    /// <summary>
    ///     Repository of an account of a hosting service.
    /// </summary>
    public class HostedRepository
    {
        public string Name { get; init; }
        public string FullName { get; init; }
        public string ServiceName { get; init; }
        public string HttpsURL { get; init; }
        public string SshURL { get; init; }
        public bool IsPrivate { get; init; }
        public bool IsFork { get; init; }
        public bool IsFromOrganization { get; init; }

        public string GetCloneURL(bool preferSSH)
        {
            return preferSSH ? SshURL ?? HttpsURL : HttpsURL ?? SshURL;
        }

        /// <summary>
        ///     Addresses come from the answer of the server, so anything but a plain clone URL is refused.
        /// </summary>
        public static string CheckHttpsURL(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !HostingAccount.IsSafe(uri))
                return null;

            // Keeps the user name, but never a password.
            var separator = uri.UserInfo.IndexOf(':');
            if (separator >= 0)
                url = new UriBuilder(uri) { UserName = uri.UserInfo.Substring(0, separator), Password = string.Empty }.Uri.AbsoluteUri;

            return Remote.IsValidURL(url) ? url : null;
        }

        public static string CheckSshURL(string url)
        {
            return Remote.IsSSH(url) ? url : null;
        }
    }
}
