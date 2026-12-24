using System;

using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class RemoteRepositories : UserControl
    {
        // Keep space for the actions below the list of accounts.
        public static readonly FuncValueConverter<double, double> ReserveAccountActions =
            new(v => Math.Max(56, v - 190));

        public RemoteRepositories()
        {
            InitializeComponent();
        }

        public void FocusSearch()
        {
            SearchBox.Focus(NavigationMethod.Directional);
        }

        protected override async void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (!e.Handled && e is { Key: Key.F5, KeyModifiers: KeyModifiers.None } && DataContext is ViewModels.RemoteRepositories vm)
            {
                e.Handled = true;
                await vm.RefreshAsync();
            }
        }

        private async void OnAddAccount(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            await HostingAccounts.EditAsync(this, DataContext as ViewModels.RemoteRepositories, null);
        }

        private async void OnEditAccounts(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (TopLevel.GetTopLevel(this) is Window owner)
                await new HostingAccounts() { DataContext = DataContext }.ShowDialog(owner);
        }

        private void OnAccountContextRequested(object sender, ContextRequestedEventArgs e)
        {
            if (sender is Control { DataContext: Models.HostingAccount account } control && DataContext is ViewModels.RemoteRepositories vm)
            {
                var edit = new MenuItem();
                edit.Header = App.Text("HostingAccount.Edit.Menu");
                edit.Icon = this.CreateMenuIcon("Icons.Edit");
                edit.Click += async (_, ev) =>
                {
                    ev.Handled = true;
                    await HostingAccounts.EditAsync(this, vm, account);
                };

                var remove = new MenuItem();
                remove.Header = App.Text("HostingAccount.Remove.Menu");
                remove.Icon = this.CreateMenuIcon("Icons.Clear");
                remove.Click += async (_, ev) =>
                {
                    ev.Handled = true;
                    await HostingAccounts.RemoveAsync(this, vm, account);
                };

                var menu = new ContextMenu();
                menu.Items.Add(edit);
                menu.Items.Add(remove);
                menu.Open(control);
            }

            e.Handled = true;
        }

        private async void OnRefresh(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is ViewModels.RemoteRepositories vm)
                await vm.RefreshAsync();
        }

        private void OnClearSearch(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.RemoteRepositories vm)
                vm.SearchFilter = string.Empty;

            FocusSearch();
            e.Handled = true;
        }

        private void OnCloneRepository(object sender, RoutedEventArgs e)
        {
            Clone((sender as Control)?.DataContext as Models.HostedRepository);
            e.Handled = true;
        }

        private void OnRepositoryDoubleTapped(object sender, TappedEventArgs e)
        {
            Clone((sender as Control)?.DataContext as Models.HostedRepository);
            e.Handled = true;
        }

        private void Clone(Models.HostedRepository repo)
        {
            if (repo != null && DataContext is ViewModels.RemoteRepositories { SelectedAccount: { } account })
                ViewModels.Welcome.Instance.CloneHostedRepository(repo, account.PreferSSH);
        }

        private void OnCloneFromURL(object sender, RoutedEventArgs e)
        {
            ViewModels.Welcome.Instance.CloneFromRemoteURL();
            e.Handled = true;
        }

        private void OnRemoteURLKeyDown(object sender, KeyEventArgs e)
        {
            if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None })
            {
                ViewModels.Welcome.Instance.CloneFromRemoteURL();
                e.Handled = true;
            }
        }
    }
}
