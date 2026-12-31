using System;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

using CommunityToolkit.Mvvm.ComponentModel;
using SourceGit.Native;

namespace SourceGit.Models
{
    public enum HostingService
    {
        GitHub = 0,
        GitLab,
        Bitbucket,
    }

    /// <summary>
    ///     Account of a hosting service whose repositories are listed to be cloned. It's saved in the preferences without its token,
    ///     that is kept only in the keychain of the system.
    /// </summary>
    public class HostingAccount : ObservableObject
    {
        public HostingService Service
        {
            get => _service;
            set
            {
                if (SetProperty(ref _service, value))
                    OnPropertyChanged(nameof(Description));
            }
        }

        /// <summary>Normalized by `TryNormalizeHost`, such as `https://github.com`</summary>
        public string Host
        {
            get => _host;
            set
            {
                if (SetProperty(ref _host, value))
                    OnPropertyChanged(nameof(Description));
            }
        }

        public string Username
        {
            get => _username;
            set => SetProperty(ref _username, value);
        }

        public bool PreferSSH
        {
            get => _preferSSH;
            set => SetProperty(ref _preferSSH, value);
        }

        /// <summary>Name of the service, followed by its address if it's not the public one.</summary>
        [JsonIgnore]
        public string Description
        {
            get
            {
                if (string.IsNullOrEmpty(_host) || _host.Equals(GetDefaultHost(_service), StringComparison.Ordinal))
                    return _service.ToString();

                return $"{_service} ({_host.Replace("https://", string.Empty)})";
            }
        }

        public string GetProfileKey() => $"{Service}\n{Host}\n{Username.ToUpperInvariant()}";

        public static bool CanKeepTokens => Native.OS.Keychain != null;

        public static string GetDefaultHost(HostingService service)
        {
            return service switch
            {
                HostingService.GitLab => "https://gitlab.com",
                HostingService.Bitbucket => "https://bitbucket.org",
                _ => "https://github.com",
            };
        }

        /// <summary>
        ///     Only `https` is accepted, since the token is sent to this address. Plain `http` is allowed for this same machine.
        /// </summary>
        public static bool TryNormalizeHost(string input, out string host)
        {
            host = null;

            var text = input?.Trim();
            if (string.IsNullOrEmpty(text))
                return false;

            if (!text.Contains("://", StringComparison.Ordinal))
                text = $"https://{text}";

            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
                return false;

            if (!IsSafe(uri) || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
                return false;

            var authority = uri.Authority;
            if (authority.Equals("www.github.com", StringComparison.Ordinal))
                authority = "github.com";

            host = $"{uri.Scheme}://{authority}{uri.AbsolutePath.TrimEnd('/')}";
            return true;
        }

        public static bool IsSafe(Uri uri)
        {
            return uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);
        }

        public bool IsSameAs(HostingAccount other)
        {
            return _service == other._service &&
                string.Equals(_host, other._host, StringComparison.Ordinal) &&
                string.Equals(_username, other._username, StringComparison.OrdinalIgnoreCase);
        }

        // The keychain may ask the user to unlock it, so it can't be used from the UI thread.
        public Task<string> ReadTokenAsync()
        {
            return Task.Run(() => Native.OS.Keychain?.Read(KeychainEntry, _username) ?? string.Empty);
        }

        public Task StoreTokenAsync(string token)
        {
            return Task.Run(() =>
            {
                Native.OS.Keychain.StoreAndConfirm(KeychainEntry, _username, token);
            });
        }

        public Task EraseTokenAsync()
        {
            return Task.Run(() => Native.OS.Keychain?.Erase(KeychainEntry, _username));
        }

        private string KeychainEntry => $"hosting:{_service}:{_host}";

        private HostingService _service = HostingService.GitHub;
        private string _host = string.Empty;
        private string _username = string.Empty;
        private bool _preferSSH = false;
    }
}
