using System.Collections.Generic;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    /// <summary>
    ///     Handlers of the main menu shown in the title bar.
    /// </summary>
    public partial class Launcher
    {
        private void OnMainMenuOpened(object sender, RoutedEventArgs e)
        {
            if (sender is not MenuItem root || !ReferenceEquals(e.Source, root))
                return;

            // The menu takes the focus, so remember which text box "Edit" should act on.
            var repo = (DataContext as ViewModels.Launcher)?.ActivePage?.Data as ViewModels.Repository;
            foreach (var one in root.Items)
            {
                if (one is not MenuItem { CommandParameter: string cmd } item)
                    continue;

                if (cmd.StartsWith("repo."))
                    item.IsEnabled = repo != null && (!repo.IsBare || !_worktreeCommands.Contains(cmd));
                else if (cmd.StartsWith("edit."))
                    item.IsEnabled = _lastFocusedTextBox is { IsEffectivelyVisible: true };
            }
        }

        private void OnMainMenuClicked(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            // Wait until the menu is closed, otherwise popups opened here would be dismissed with it.
            if (sender is MenuItem { CommandParameter: string cmd })
                Dispatcher.UIThread.Post(() => RunMenuCommand(cmd), DispatcherPriority.Background);
        }

        private async void RunMenuCommand(string cmd)
        {
            if (DataContext is not ViewModels.Launcher vm)
                return;

            if (cmd.StartsWith("repo."))
            {
                if (vm.ActivePage.Data is ViewModels.Repository repo)
                    await RunRepositoryCommandAsync(vm, repo, cmd.Substring(5));
                return;
            }

            switch (cmd)
            {
                case "tab.new":
                    vm.AddNewTab();
                    break;
                case "tab.clone":
                    if (vm.ActivePage.Data is not ViewModels.Welcome)
                        vm.AddNewTab();
                    ViewModels.Welcome.Instance.Clone();
                    break;
                case "tab.create":
                    if (vm.ActivePage.Data is not ViewModels.Welcome)
                        vm.AddNewTab();
                    ViewModels.Welcome.Instance.CreateRepository();
                    break;
                case "tab.open":
                    if (vm.ActivePage.Data is not ViewModels.Welcome)
                        vm.AddNewTab();
                    ViewModels.Welcome.Instance.OpenLocalRepository();
                    break;
                case "tab.close":
                    vm.CloseTab(null);
                    break;
                case "edit.cut":
                    _lastFocusedTextBox?.Cut();
                    break;
                case "edit.copy":
                    _lastFocusedTextBox?.Copy();
                    break;
                case "edit.paste":
                    _lastFocusedTextBox?.Paste();
                    break;
                case "edit.selectall":
                    _lastFocusedTextBox?.Focus();
                    _lastFocusedTextBox?.SelectAll();
                    break;
                case "app.pages":
                    OnOpenPagesCommandPalette(BtnPages, new RoutedEventArgs());
                    break;
                case "app.workspaces":
                    OnOpenWorkspaceMenu(BtnWorkspaces, new RoutedEventArgs());
                    break;
                case "app.ssh":
                    App.OpenSSHKeyHelperCommand.Execute(null);
                    break;
                case "app.configdir":
                    App.OpenAppConfigDirCommand.Execute(null);
                    break;
                case "app.cachedir":
                    App.OpenAppDataDirCommand.Execute(null);
                    break;
                case "app.preferences":
                    App.OpenPreferencesCommand.Execute(null);
                    break;
                case "app.hotkeys":
                    App.OpenHotkeysCommand.Execute(null);
                    break;
                case "app.about":
                    App.OpenAboutCommand.Execute(null);
                    break;
                case "app.quit":
                    App.Quit(0);
                    break;
            }
        }

        private async System.Threading.Tasks.Task RunRepositoryCommandAsync(ViewModels.Launcher vm, ViewModels.Repository repo, string cmd)
        {
            switch (cmd)
            {
                case "status":
                    repo.OpenPage(ViewModels.RepositoryPage.FileStatus);
                    break;
                case "history":
                    repo.OpenPage(ViewModels.RepositoryPage.History);
                    break;
                case "search":
                    repo.OpenPage(ViewModels.RepositoryPage.Search);
                    break;
                case "stashes":
                    repo.OpenPage(ViewModels.RepositoryPage.Stashes);
                    break;
                case "refresh":
                    repo.RefreshAll();
                    break;
                case "pull":
                    await repo.PullAsync(false);
                    break;
                case "push":
                    await repo.PushAsync(false);
                    break;
                case "fetch":
                    await repo.FetchAsync(false);
                    break;
                case "stash":
                    await repo.StashAllAsync(false);
                    break;
                case "branch":
                    repo.CreateNewBranch();
                    break;
                case "tag":
                    repo.CreateNewTag();
                    break;
                case "addremote":
                    repo.AddRemote();
                    break;
                case "addsubmodule":
                    repo.AddSubmodule();
                    break;
                case "addworktree":
                    repo.AddWorktree();
                    break;
                case "applypatch":
                    repo.ApplyPatch();
                    break;
                case "palette":
                    vm.CommandPalette = new ViewModels.RepositoryCommandPalette(repo);
                    break;
                default:
                    this.FindDescendantOfType<RepositoryToolbar>()?.Run(cmd);
                    break;
            }
        }

        protected override void OnGotFocus(Avalonia.Input.GotFocusEventArgs e)
        {
            base.OnGotFocus(e);

            if (e.Source is TextBox box)
                _lastFocusedTextBox = box;
            else if (e.Source is not MenuItem and not Menu)
                _lastFocusedTextBox = null;
        }

        // Commands that need a working tree, so they are not available in bare repositories.
        private static readonly HashSet<string> _worktreeCommands =
        [
            "repo.status", "repo.stashes", "repo.pull", "repo.merge", "repo.stash", "repo.discard",
            "repo.addsubmodule", "repo.gitflow", "repo.lfs", "repo.applypatch", "repo.bisect",
        ];

        private TextBox _lastFocusedTextBox = null;
    }
}
