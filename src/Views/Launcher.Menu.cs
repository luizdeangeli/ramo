using System;
using System.Collections.Generic;

using Avalonia.Controls;
using Avalonia.Input;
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

            var repo = (DataContext as ViewModels.Launcher)?.ActivePage?.Data as ViewModels.Repository;
            foreach (var one in root.Items)
            {
                if (one is not MenuItem { CommandParameter: string cmd } item)
                    continue;

                if (cmd.StartsWith("repo."))
                    item.IsEnabled = repo != null && (!repo.IsBare || !_worktreeCommands.Contains(cmd)) && IsAvailable(repo, cmd) && IsSelectionEnough(repo, cmd);
                else if (cmd.StartsWith("edit."))
                    item.IsEnabled = _editTarget?.CanRun(cmd) == true;
                else if (cmd.Equals("tab.refresh", StringComparison.Ordinal))
                    item.IsEnabled = (DataContext as ViewModels.Launcher)?.ActivePage?.Data is ViewModels.Repository or ViewModels.Welcome;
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
                case "tab.refresh":
                    await RefreshActivePageAsync(vm);
                    break;
                case "edit.cut":
                case "edit.copy":
                case "edit.paste":
                case "edit.selectall":
                    _editTarget?.Run(cmd);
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
                case "app.pending":
                    var pending = new PendingWork();
                    pending.SetContext(vm.ActivePage.Data as ViewModels.Repository);
                    await this.ShowDialogAsync(pending);
                    break;
                case "app.preferences":
                    App.OpenPreferencesCommand.Execute(null);
                    break;
                case "app.hotkeys":
                    App.OpenHotkeysCommand.Execute(null);
                    break;
                case "app.update":
                    App.CheckForUpdateCommand.Execute(null);
                    break;
                case "app.about":
                    App.OpenAboutCommand.Execute(null);
                    break;
                case "app.quit":
                    App.RequestQuit();
                    break;
            }
        }

        private async System.Threading.Tasks.Task RunRepositoryCommandAsync(ViewModels.Launcher vm, ViewModels.Repository repo, string cmd)
        {
            if (cmd.StartsWith("file.", StringComparison.Ordinal))
            {
                await RunFileCommandAsync(repo, cmd.Substring(5));
                return;
            }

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
                case "board":
                    repo.OpenPage(ViewModels.RepositoryPage.Board);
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
                case "undo":
                    await repo.UndoLastOperationAsync();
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
                case "commit":
                    StartCommit(repo);
                    break;
                case "checkout":
                    vm.CommandPalette = new ViewModels.CheckoutCommandPalette(repo);
                    break;
                case "remotestatus":
                    await repo.FetchAsync(true);
                    break;
                case "terminal":
                    Native.OS.OpenTerminal(repo.FullPath);
                    break;
                case "ai.review":
                    this.RunAgent(x => ViewModels.AgentTask.Review(repo, x, repo.WorkingCopy.Staged));
                    break;
                case "ai.chat":
                    if (AgentMenu.FindAgent() is { } chatAgent)
                        this.ShowWindow(new ViewModels.AgentChat(repo, chatAgent));
                    break;
                case "ai.terminal":
                    if (AgentMenu.FindAgent() is { } agent)
                        Native.OS.OpenTerminal(repo.FullPath, agent.ExecFile);
                    break;
                case "pullrequests":
                case "createprai":
                    var pullRequests = new PullRequests();
                    pullRequests.SetRepository(repo, cmd == "createprai");
                    await this.ShowDialogAsync(pullRequests);
                    break;
                case "createpr":
                    CreatePullRequest(repo);
                    break;
                case "palette":
                    vm.CommandPalette = new ViewModels.RepositoryCommandPalette(repo);
                    break;
                default:
                    this.FindDescendantOfType<RepositoryToolbar>()?.Run(cmd);
                    break;
            }
        }

        private static async System.Threading.Tasks.Task RefreshActivePageAsync(ViewModels.Launcher vm)
        {
            if (vm.ActivePage.Data is ViewModels.Repository repo)
                await repo.RefreshFromRemotesAsync();
            else if (vm.ActivePage.Data is ViewModels.Welcome welcome)
                await welcome.UpdateStatusAsync(true, null);
        }

        /// <summary>
        ///     The same conditions of the buttons in the toolbar.
        /// </summary>
        private static bool IsAvailable(ViewModels.Repository repo, string cmd)
        {
            return cmd switch
            {
                "repo.stash" or "repo.discard" => repo.LocalChangesCount > 0,
                "repo.merge" => repo.CurrentBranch != null,
                "repo.ai.review" => ViewModels.Preferences.Instance.AIAgent != AI.CliAgentType.None && repo.WorkingCopy?.Staged is { Count: > 0 },
                "repo.ai.chat" => ViewModels.Preferences.Instance.AIAgent != AI.CliAgentType.None,
                "repo.ai.terminal" => ViewModels.Preferences.Instance.HasAIAgentOptions,
                _ => true,
            };
        }

        /// <summary>
        ///     The menu takes the focus, and a text without the focus loses its selection. So, both are kept before it opens.
        /// </summary>
        private void OnPreviewMainMenuPressed(object sender, PointerPressedEventArgs e)
        {
            RememberEditTarget();
        }

        private void RememberEditTarget()
        {
            if (FocusManager?.GetFocusedElement() is not MenuItem and var focused)
                _editTarget = MainMenuEditTarget.From(focused);
        }

        // Commands that need a working tree, so they are not available in bare repositories.
        private static readonly HashSet<string> _worktreeCommands =
        [
            "repo.status", "repo.stashes", "repo.pull", "repo.merge", "repo.stash", "repo.discard",
            "repo.addsubmodule", "repo.gitflow", "repo.lfs", "repo.applypatch", "repo.bisect",
            "repo.commit", "repo.checkout", "repo.file.stage", "repo.file.unstage", "repo.file.remove", "repo.file.untrack",
            "repo.file.ignore", "repo.file.commit", "repo.ai.review",
        ];

        private MainMenuEditTarget _editTarget = null;
    }
}
