using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace SourceGit.Views
{
    public partial class ConfigureWorkspace : ChromelessWindow
    {
        public ConfigureWorkspace()
        {
            CloseOnESC = true;
            InitializeComponent();
        }

        protected override void OnClosing(WindowClosingEventArgs e)
        {
            base.OnClosing(e);

            if (!Design.IsDesignMode)
                ViewModels.Preferences.Instance.Save();
        }

        private void OnAccountsLoaded(object sender, RoutedEventArgs e)
        {
            if (sender is not ComboBox { DataContext: ViewModels.Workspace workspace } box)
                return;

            var accounts = ViewModels.Preferences.Instance.HostingAccounts;
            box.ItemsSource = accounts;
            foreach (var account in accounts)
            {
                if (account.GetProfileKey() == workspace.HostingAccountKey)
                {
                    box.SelectedItem = account;
                    break;
                }
            }
        }

        private void OnAccountSelected(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox { DataContext: ViewModels.Workspace workspace, SelectedItem: Models.HostingAccount account })
                workspace.HostingAccountKey = account.GetProfileKey();
        }

        private void OnClearAccount(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { DataContext: ViewModels.Workspace workspace, Parent: StackPanel panel })
                return;

            workspace.HostingAccountKey = string.Empty;
            foreach (var child in panel.Children)
            {
                if (child is ComboBox box)
                    box.SelectedItem = null;
            }
        }

        private async void SelectDefaultCloneDir(object _, RoutedEventArgs e)
        {
            var workspace = DataContext as ViewModels.ConfigureWorkspace;
            if (workspace?.Selected == null)
                return;

            var options = new FolderPickerOpenOptions() { AllowMultiple = false };
            try
            {
                var selected = await StorageProvider.OpenFolderPickerAsync(options);
                if (selected.Count == 1)
                {
                    var folder = selected[0];
                    var folderPath = folder is { Path: { IsAbsoluteUri: true } path } ? path.LocalPath : folder?.Path.ToString();
                    workspace.Selected.DefaultCloneDir = folderPath;
                }
            }
            catch (Exception ex)
            {
                await new Alert().ShowAsync(this, $"Failed to select default clone directory: {ex.Message}", true);
            }

            e.Handled = true;
        }
    }
}
