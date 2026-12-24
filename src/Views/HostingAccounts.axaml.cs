using System.Threading.Tasks;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class HostingAccounts : ChromelessWindow
    {
        public HostingAccounts()
        {
            CloseOnESC = true;
            InitializeComponent();
        }

        /// <param name="control">Its window owns the dialog</param>
        /// <param name="vm">Where the account is shown</param>
        /// <param name="account">The account to be changed, or null to add one</param>
        public static async Task EditAsync(Control control, ViewModels.RemoteRepositories vm, Models.HostingAccount account)
        {
            if (vm == null || TopLevel.GetTopLevel(control) is not Window owner)
                return;

            var dialog = new EditHostingAccount() { DataContext = new ViewModels.EditHostingAccount(account) };
            if (await dialog.ShowDialog<Models.HostingAccount>(owner) is { } saved)
                vm.OnAccountSaved(saved);
        }

        public static async Task RemoveAsync(Control control, ViewModels.RemoteRepositories vm, Models.HostingAccount account)
        {
            if (vm == null || TopLevel.GetTopLevel(control) is not Window owner)
                return;

            var confirm = new Confirm();
            confirm.SetData(App.Text("HostingAccount.Remove.Confirm", account.Username, account.Description), Models.ConfirmButtonType.OkCancel);
            if (await confirm.ShowDialog<bool>(owner))
                await vm.RemoveAccountAsync(account);
        }

        private async void OnAdd(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            await EditAsync(this, DataContext as ViewModels.RemoteRepositories, null);
        }

        private async void OnEdit(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (AccountList.SelectedItem is Models.HostingAccount account)
                await EditAsync(this, DataContext as ViewModels.RemoteRepositories, account);
        }

        private async void OnRemove(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (AccountList.SelectedItem is Models.HostingAccount account)
                await RemoveAsync(this, DataContext as ViewModels.RemoteRepositories, account);
        }

        private async void OnAccountDoubleTapped(object sender, TappedEventArgs e)
        {
            e.Handled = true;

            if (sender is Control { DataContext: Models.HostingAccount account })
                await EditAsync(this, DataContext as ViewModels.RemoteRepositories, account);
        }

        private void OnCloseClicked(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
