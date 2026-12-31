using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    /// <summary>
    ///     Repositories of the accounts of hosting services, to be cloned.
    /// </summary>
    public class RemoteRepositories : ObservableObject
    {
        public AvaloniaList<Models.HostingAccount> Accounts => Preferences.Instance.HostingAccounts;

        public Models.HostingAccount SelectedAccount
        {
            get => _selectedAccount;
            set
            {
                if (SetProperty(ref _selectedAccount, value))
                    _ = LoadAsync(false);
            }
        }

        public string SearchFilter
        {
            get => _searchFilter;
            set
            {
                if (SetProperty(ref _searchFilter, value))
                    RefreshVisible();
            }
        }

        public bool ShowOrganizationRepositories
        {
            get => Preferences.Instance.ShowOrganizationRepositories;
            set
            {
                if (Preferences.Instance.ShowOrganizationRepositories != value)
                {
                    Preferences.Instance.ShowOrganizationRepositories = value;
                    OnPropertyChanged();
                    RefreshVisible();
                }
            }
        }

        public AvaloniaList<Models.HostedRepository> Visible
        {
            get;
        } = [];

        public bool IsLoading
        {
            get => _isLoading;
            private set => SetProperty(ref _isLoading, value);
        }

        /// <summary>Why the repositories can't be listed.</summary>
        public string Error
        {
            get => _error;
            private set => SetProperty(ref _error, value);
        }

        /// <summary>What is missing in the list, or why it's empty.</summary>
        public string Hint
        {
            get => _hint;
            private set => SetProperty(ref _hint, value);
        }

        public static string Describe(Exception e)
        {
            if (e is not Models.HostingApiException api)
                return e.Message;

            if (api.Error == Models.HostingApiError.RateLimited && !string.IsNullOrEmpty(api.Detail))
                return App.Text("HostingAccount.Error.RateLimitedUntil", api.Detail);

            return App.Text($"HostingAccount.Error.{api.Error}", api.Detail);
        }

        public void Activate()
        {
            var key = Preferences.Instance.GetActiveWorkspace().HostingAccountKey;
            if (!string.IsNullOrEmpty(key))
            {
                SelectedAccount = FindProfileAccount(Accounts, key);
            }
            else if (_selectedAccount == null && Accounts.Count > 0)
            {
                SelectedAccount = Accounts[0];
            }
            RefreshVisible();
        }

        public static Models.HostingAccount FindProfileAccount(IEnumerable<Models.HostingAccount> accounts, string key)
        {
            foreach (var account in accounts)
            {
                if (account.GetProfileKey() == key)
                    return account;
            }
            return null;
        }

        public Task RefreshAsync()
        {
            return LoadAsync(true);
        }

        public void OnAccountSaved(Models.HostingAccount account)
        {
            _loaded.Remove(account);

            if (_selectedAccount == account)
                _ = LoadAsync(false);
            else
                SelectedAccount = account;
        }

        public async Task RemoveAccountAsync(Models.HostingAccount account)
        {
            var isSelected = _selectedAccount == account;

            _loaded.Remove(account);
            Accounts.Remove(account);
            Preferences.Instance.Save();

            if (isSelected)
            {
                SelectedAccount = null;
                Activate();
            }

            try
            {
                await account.EraseTokenAsync();
            }
            catch (Exception e)
            {
                Models.Notification.Send(null, App.Text("HostingAccount.EraseFailed", e.Message), true);
            }
        }

        private async Task LoadAsync(bool force)
        {
            // Only the answer of the last request is shown.
            _cancellation?.Cancel();
            _cancellation = null;

            Error = string.Empty;
            IsLoading = false;

            var account = _selectedAccount;
            if (account != null && (force || !_loaded.ContainsKey(account)))
            {
                var cancellation = new CancellationTokenSource();
                _cancellation = cancellation;
                _loaded.Remove(account);
                IsLoading = true;
                RefreshVisible();

                var error = string.Empty;
                Models.HostedRepositoryList list = null;
                try
                {
                    var token = await account.ReadTokenAsync();
                    if (string.IsNullOrEmpty(token))
                        error = App.Text(Models.HostingAccount.CanKeepTokens ? "HostingAccount.NoToken" : "HostingAccount.NoKeychain");
                    else
                        list = await new Models.HostingApi(account.Service, account.Host, token).GetRepositoriesAsync(cancellation.Token);
                }
                catch (Exception e)
                {
                    error = Describe(e);
                }

                if (_cancellation != cancellation)
                    return;

                _cancellation = null;
                IsLoading = false;
                Error = error;
                if (list != null)
                    _loaded[account] = list;
            }

            RefreshVisible();
        }

        private void RefreshVisible()
        {
            Models.HostedRepositoryList list = null;
            if (_selectedAccount != null)
                _loaded.TryGetValue(_selectedAccount, out list);

            var visible = new List<Models.HostedRepository>();
            var hidden = 0;
            if (list != null)
            {
                var filter = _searchFilter?.Trim() ?? string.Empty;
                foreach (var repo in list.Repositories)
                {
                    if (!repo.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                        repo.FullName?.Contains(filter, StringComparison.OrdinalIgnoreCase) != true)
                        continue;

                    if (repo.IsFromOrganization && !ShowOrganizationRepositories)
                        hidden++;
                    else
                        visible.Add(repo);
                }
            }

            Visible.Clear();
            Visible.AddRange(visible);

            var hints = new List<string>();
            if (Accounts.Count == 0)
                hints.Add(App.Text("RemoteRepositories.NoAccounts"));
            else if (list != null && visible.Count == 0 && hidden == 0)
                hints.Add(App.Text("RemoteRepositories.Empty"));
            if (hidden > 0)
                hints.Add(App.Text("RemoteRepositories.HiddenFromOrganizations", hidden));
            if (list is { IsTruncated: true })
                hints.Add(App.Text("RemoteRepositories.Truncated", list.Repositories.Count));

            Hint = string.Join(' ', hints);
        }

        private readonly Dictionary<Models.HostingAccount, Models.HostedRepositoryList> _loaded = [];
        private CancellationTokenSource _cancellation = null;
        private Models.HostingAccount _selectedAccount = null;
        private string _searchFilter = string.Empty;
        private bool _isLoading = false;
        private string _error = string.Empty;
        private string _hint = string.Empty;
    }
}
