using System;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SourceGit.Models;

namespace SourceGit.Views
{
    /// <summary>
    ///     What waits for the person in the hosting service, across projects: reviews, their own requests and issues.
    /// </summary>
    public partial class PendingWork : ChromelessWindow
    {
        public sealed record AccountChoice(HostingAccount Account)
        {
            public string Label => $"{Account.Username} · {Account.Service} · {Account.Host}";
        }

        public sealed record Row(PendingItem Item, string Kind, bool IsGitLab)
        {
            public string Origin => $"{Item.Project} {(IsGitLab && !Item.IsIssue ? '!' : '#')}{Item.Number}";
        }

        public PendingWork()
        {
            InitializeComponent();
            CloseOnESC = true;
        }

        /// <param name="repo">The repository of the active tab, where a branch for an issue can be created. May be null.</param>
        public void SetContext(ViewModels.Repository repo)
        {
            _repository = repo;
            var pref = ViewModels.Preferences.Instance;
            var choices = pref.HostingAccounts
                .Where(x => x.Service is HostingService.GitHub or HostingService.GitLab)
                .Select(x => new AccountChoice(x)).ToList();
            Accounts.ItemsSource = choices;
            if (choices.Count == 0)
            {
                Status.Text = App.Text("Pending.NoAccount");
                Refresh.IsEnabled = false;
                return;
            }

            var preferred = pref.GetActiveWorkspace().HostingAccountKey;
            Accounts.SelectedItem = choices.Find(x => x.Account.GetProfileKey() == preferred) ?? choices[0];
        }

        protected override void OnClosed(EventArgs e)
        {
            _pending?.Cancel();
            base.OnClosed(e);
        }

        private async void OnAccountChanged(object sender, SelectionChangedEventArgs e) => await LoadAsync();
        private async void OnRefresh(object sender, RoutedEventArgs e) => await LoadAsync();

        private async System.Threading.Tasks.Task LoadAsync()
        {
            _pending?.Cancel();
            Items.ItemsSource = null;
            if (Accounts.SelectedItem is not AccountChoice { Account: var account })
                return;

            using var cancellation = new CancellationTokenSource();
            _pending = cancellation;
            Status.Text = App.Text("PR.Loading");
            try
            {
                var token = await account.ReadTokenAsync();
                if (cancellation.IsCancellationRequested)
                    return;

                if (string.IsNullOrEmpty(token))
                {
                    Status.Text = App.Text("HostingAccount.NoToken");
                    return;
                }

                var api = new HostingApi(account.Service, account.Host, token);
                var list = await api.GetPendingAsync(account.Host, account.Username, cancellation.Token);
                if (cancellation.IsCancellationRequested)
                    return;

                Items.ItemsSource = list.Items.ConvertAll(x => new Row(x, App.Text($"Pending.{x.Kind}"), account.Service == HostingService.GitLab));
                Status.Text = list.Items.Count == 0 ? App.Text("Pending.Empty") :
                    list.IsTruncated ? App.Text("Pending.Truncated") : string.Empty;
            }
            catch (HostingApiException error)
            {
                Status.Text = ViewModels.RemoteRepositories.Describe(error);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
                if (!cancellation.IsCancellationRequested)
                    Status.Text = App.Text("Pending.Failed");
            }
            finally
            {
                if (_pending == cancellation)
                    _pending = null;
            }
        }

        private void OnItemSelected(object sender, SelectionChangedEventArgs e)
        {
            var row = Items.SelectedItem as Row;
            Browser.IsEnabled = row != null;
            CreateBranch.IsEnabled = row is { Item.IsIssue: true } && IsInRepository(row.Item);
            CreateBranch.SetValue(ToolTip.TipProperty, row is { Item.IsIssue: true } && !CreateBranch.IsEnabled ? App.Text("Pending.OtherProject") : null);
        }

        /// <summary>
        ///     A branch for an issue is only offered in the repository of that issue's project.
        /// </summary>
        private bool IsInRepository(PendingItem item)
        {
            if (_repository == null || Accounts.SelectedItem is not AccountChoice { Account: var account })
                return false;

            return _repository.Remotes.Any(remote => ReviewProject.Match(remote.URL, account.Host, account.Service) is { } project &&
                $"{project.Owner}/{project.Name}".Equals(item.Project, StringComparison.OrdinalIgnoreCase));
        }

        private void OnCreateBranch(object sender, RoutedEventArgs e)
        {
            if (Items.SelectedItem is not Row { Item.IsIssue: true } row || !IsInRepository(row.Item) || !_repository.CanCreatePopup())
                return;

            _repository.ShowPopup(new ViewModels.CreateBranch(_repository) { Name = row.Item.GetBranchName() });
            Close();
        }

        private void OnBrowser(object sender, RoutedEventArgs e)
        {
            if (Items.SelectedItem is Row row)
                Native.OS.OpenBrowser(row.Item.URL);
        }

        private ViewModels.Repository _repository;
        private CancellationTokenSource _pending;
    }
}
