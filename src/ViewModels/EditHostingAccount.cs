using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    /// <summary>
    ///     Adds or changes an account of a hosting service. It can only be saved after the service has accepted its token.
    /// </summary>
    public class EditHostingAccount : ObservableObject
    {
        public List<string> Services { get; } = [.. Enum.GetNames<Models.HostingService>()];

        public List<string> Protocols { get; } = ["HTTPS", "SSH"];

        public string Title => App.Text(_account == null ? "HostingAccount.Add" : "HostingAccount.Edit");

        public int ServiceIndex
        {
            get => (int)_service;
            set
            {
                var service = (Models.HostingService)value;
                if (value < 0 || !SetProperty(ref _service, service))
                    return;

                Host = Models.HostingAccount.GetDefaultHost(service);
                OnPropertyChanged(nameof(IsHostEditable));
                OnPropertyChanged(nameof(PermissionsTip));
                OnIdentityChanged();
            }
        }

        /// <summary>Bitbucket Data Center has another API, so only the public service is supported.</summary>
        public bool IsHostEditable => _service != Models.HostingService.Bitbucket;

        public string Host
        {
            get => _host;
            set
            {
                if (SetProperty(ref _host, value))
                    OnIdentityChanged();
            }
        }

        public int ProtocolIndex
        {
            get => _preferSSH ? 1 : 0;
            set => SetProperty(ref _preferSSH, value == 1);
        }

        public string Username
        {
            get => _username;
            set
            {
                if (SetProperty(ref _username, value))
                    OnIdentityChanged();
            }
        }

        public string Token
        {
            get => _token;
            set
            {
                if (SetProperty(ref _token, value))
                    OnIdentityChanged();
            }
        }

        public string TokenWatermark => _account == null ? string.Empty : App.Text("HostingAccount.Token.Saved");

        public string PermissionsTip => App.Text($"HostingAccount.Permissions.{_service}");

        public bool HasKeychain => Models.HostingAccount.CanKeepTokens;

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (SetProperty(ref _isBusy, value))
                    NotifyActions();
            }
        }

        public bool IsAuthenticated
        {
            get => _authenticatedToken != null;
        }

        public bool IsAuthenticationShown => IsAuthenticated && !_isBusy && string.IsNullOrEmpty(_error);

        public string Error
        {
            get => _error;
            private set
            {
                if (SetProperty(ref _error, value))
                    OnPropertyChanged(nameof(IsAuthenticationShown));
            }
        }

        public bool CanCheck => HasKeychain && !_isBusy;

        public bool CanSave => HasKeychain && !_isBusy && (IsAuthenticated || (_account != null && !_isIdentityChanged));

        public EditHostingAccount(Models.HostingAccount account)
        {
            _account = account;

            if (account != null)
            {
                _service = account.Service;
                _host = account.Host;
                _username = account.Username;
                _preferSSH = account.PreferSSH;
            }
            else
            {
                _host = Models.HostingAccount.GetDefaultHost(_service);
            }

            if (!HasKeychain)
                _error = App.Text("HostingAccount.NoKeychain");
        }

        public string GetTokenPageURL()
        {
            var isValid = Models.HostingAccount.TryNormalizeHost(_host, out var host);
            return _service switch
            {
                Models.HostingService.Bitbucket => "https://id.atlassian.com/manage-profile/security/api-tokens",
                Models.HostingService.GitLab => $"{(isValid ? host : Models.HostingAccount.GetDefaultHost(_service))}/-/user_settings/personal_access_tokens",
                _ => $"{(isValid ? host : Models.HostingAccount.GetDefaultHost(_service))}/settings/tokens",
            };
        }

        public async Task CheckAsync()
        {
            if (!CanCheck)
                return;

            SetAuthenticated(null);

            if (!Models.HostingAccount.TryNormalizeHost(_host, out var host))
            {
                Error = App.Text("HostingAccount.Error.InvalidHost");
                return;
            }

            // A saved token is never sent to another server.
            var typed = _token?.Trim();
            var canUseSaved = _account != null && _account.Service == _service && _account.Host.Equals(host, StringComparison.Ordinal);
            if (string.IsNullOrEmpty(typed) && !canUseSaved)
            {
                Error = App.Text("HostingAccount.Error.EmptyToken");
                return;
            }

            Error = string.Empty;
            IsBusy = true;

            _cancellation = new CancellationTokenSource();
            try
            {
                var token = string.IsNullOrEmpty(typed) ? await _account.ReadTokenAsync() : typed;
                if (string.IsNullOrEmpty(token))
                {
                    Error = App.Text("HostingAccount.NoToken");
                    return;
                }

                var username = await new Models.HostingApi(_service, host, token).GetUsernameAsync(_cancellation.Token);
                var expected = _username?.Trim();

                // The API of Bitbucket has no official field for the user name, so what was typed is kept.
                if (!string.IsNullOrEmpty(expected) && !expected.Equals(username, StringComparison.OrdinalIgnoreCase))
                {
                    if (_service != Models.HostingService.Bitbucket)
                    {
                        Error = App.Text("HostingAccount.Error.AnotherUser", username);
                        return;
                    }

                    username = expected;
                }

                Host = host;
                Username = username;

                foreach (var other in Preferences.Instance.HostingAccounts)
                {
                    if (other != _account && other.IsSameAs(ToAccount()))
                    {
                        Error = App.Text("HostingAccount.Error.Duplicated");
                        return;
                    }
                }

                SetAuthenticated(token);
            }
            catch (Exception e)
            {
                if (!_cancellation.IsCancellationRequested)
                    Error = RemoteRepositories.Describe(e);
            }
            finally
            {
                IsBusy = false;
            }
        }

        public void Cancel()
        {
            _cancellation?.Cancel();
        }

        /// <returns>The saved account, or null if its token can't be kept</returns>
        public async Task<Models.HostingAccount> SaveAsync()
        {
            if (!CanSave)
                return null;

            var saved = ToAccount();
            if (_authenticatedToken != null)
            {
                IsBusy = true;
                Error = string.Empty;

                try
                {
                    await saved.StoreTokenAsync(_authenticatedToken);

                    if (_account != null && !IsSameKey(_account, saved))
                        await _account.EraseTokenAsync();
                }
                catch (Exception e)
                {
                    Error = App.Text("HostingAccount.StoreFailed", e.Message);
                    return null;
                }
                finally
                {
                    IsBusy = false;
                }
            }

            var account = _account;
            if (account == null)
            {
                account = saved;
                Preferences.Instance.HostingAccounts.Add(account);
            }
            else
            {
                account.Service = saved.Service;
                account.Host = saved.Host;
                account.Username = saved.Username;
                account.PreferSSH = saved.PreferSSH;
            }

            Preferences.Instance.Save();
            return account;
        }

        private static bool IsSameKey(Models.HostingAccount l, Models.HostingAccount r)
        {
            return l.IsSameAs(r) && l.Username.Equals(r.Username, StringComparison.Ordinal);
        }

        private Models.HostingAccount ToAccount()
        {
            return new Models.HostingAccount()
            {
                Service = _service,
                Host = _host,
                Username = _username,
                PreferSSH = _preferSSH,
            };
        }

        private void OnIdentityChanged()
        {
            _isIdentityChanged = true;
            Error = HasKeychain ? string.Empty : App.Text("HostingAccount.NoKeychain");
            SetAuthenticated(null);
        }

        private void SetAuthenticated(string token)
        {
            _authenticatedToken = token;
            NotifyActions();
        }

        private void NotifyActions()
        {
            OnPropertyChanged(nameof(IsAuthenticated));
            OnPropertyChanged(nameof(IsAuthenticationShown));
            OnPropertyChanged(nameof(CanCheck));
            OnPropertyChanged(nameof(CanSave));
        }

        private readonly Models.HostingAccount _account = null;
        private Models.HostingService _service = Models.HostingService.GitHub;
        private string _host = string.Empty;
        private bool _preferSSH = false;
        private string _username = string.Empty;
        private string _token = string.Empty;
        private string _authenticatedToken = null;
        private bool _isIdentityChanged = false;
        private bool _isBusy = false;
        private string _error = string.Empty;
        private CancellationTokenSource _cancellation = null;
    }
}
