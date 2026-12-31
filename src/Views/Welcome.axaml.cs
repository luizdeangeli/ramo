using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    public class RepositoryTreeNodeToggleButton : ToggleButton
    {
        protected override Type StyleKeyOverride => typeof(ToggleButton);

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed &&
                DataContext is ViewModels.RepositoryNode { IsRepository: false } node)
                ViewModels.Welcome.Instance.ToggleNodeIsExpanded(node);

            e.Handled = true;
        }
    }

    public class RepositoryListBox : ListBoxEx
    {
        protected override Type StyleKeyOverride => typeof(ListBox);

        protected override bool NeedsContainerOverride(object item, int index, out object recycleKey)
        {
            // Recycled containers keep the `:pointerover` state when rows are replaced under the mouse.
            var needs = base.NeedsContainerOverride(item, index, out recycleKey);
            recycleKey = null;
            return needs;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (SelectedItem is ViewModels.RepositoryNode node && e.KeyModifiers == KeyModifiers.None)
            {
                if (e.Key is Key.Left)
                {
                    if (node.IsExpanded && node.HasSubGroups)
                        ViewModels.Welcome.Instance.ToggleNodeIsExpanded(node);
                    else if (FindParent(node) is { } parent)
                        Select(parent);

                    e.Handled = true;
                }
                else if (e.Key is Key.Right && node.HasSubGroups)
                {
                    if (!node.IsExpanded)
                        ViewModels.Welcome.Instance.ToggleNodeIsExpanded(node);
                    else
                        Select(node.SubNodes[0]);
                }
            }

            if (!e.Handled)
                base.OnKeyDown(e);
        }

        private ViewModels.RepositoryNode FindParent(ViewModels.RepositoryNode item)
        {
            if (item.Depth == 0)
                return null;

            var idx = Items.IndexOf(item);
            if (idx < 1)
                return null;

            for (var i = idx - 1; i >= 0; i--)
            {
                if (Items[i] is ViewModels.RepositoryNode node && node.Depth < item.Depth)
                    return node;
            }

            return null;
        }
    }

    public partial class Welcome : UserControl
    {
        // Keep space for the `Add folder` button below the group list.
        public static readonly FuncValueConverter<double, double> ReserveAddFolderHeight =
            new(v => Math.Max(56, v - 56));

        public Welcome()
        {
            InitializeComponent();
        }

        private CancellationTokenSource _panelLifetime;

        protected override async void OnLoaded(RoutedEventArgs e)
        {
            base.OnLoaded(e);
            SearchBox.Focus(NavigationMethod.Directional);
            var welcome = ViewModels.Welcome.Instance;
            var pref = ViewModels.Preferences.Instance;
            var workspace = pref.GetActiveWorkspace();
            welcome.Refresh();

            using var lifetime = new CancellationTokenSource();
            _panelLifetime = lifetime;
            try
            {
                if (pref.CheckRepositoryStatusOnWelcome)
                {
                    using var check = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, welcome.StatusCheckCancellationToken);
                    await welcome.UpdateStatusAsync(false, check.Token);
                }

                var last = DateTime.UtcNow;
                using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
                while (await timer.WaitForNextTickAsync(lifetime.Token))
                {
                    if (!workspace.IsActive)
                        break;
                    if (!workspace.FetchFavorites || welcome.IsRemotePage || !IsEffectivelyVisible)
                    {
                        last = DateTime.UtcNow;
                        continue;
                    }

                    if ((DateTime.UtcNow - last).TotalMinutes < Math.Clamp(workspace.FavoriteFetchMinutes, 1, 60))
                        continue;

                    await ViewModels.PanelRefresh.RunAsync(pref.RepositoryNodes, true, lifetime.Token, node =>
                        workspace.IsActive && workspace.FetchFavorites && workspace.FavoriteRepositories.Contains(node.Id) &&
                        !workspace.Repositories.Contains(node.Id));
                    if (!lifetime.IsCancellationRequested && !string.IsNullOrWhiteSpace(welcome.SearchFilter))
                        welcome.Refresh();
                    last = DateTime.UtcNow;
                }
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
            {
                // The panel was closed.
            }
            finally
            {
                if (_panelLifetime == lifetime)
                    _panelLifetime = null;
            }
        }

        protected override void OnUnloaded(RoutedEventArgs e)
        {
            _panelLifetime?.Cancel();
            base.OnUnloaded(e);
        }

        private void OnToggleFavorite(object sender, RoutedEventArgs e)
        {
            if (sender is Button { DataContext: ViewModels.RepositoryNode node })
                ViewModels.Welcome.Instance.ToggleFavorite(node);
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (ViewModels.Welcome.Instance.IsRemotePage)
                return;

            if (GroupContainer.IsKeyboardFocusWithin)
            {
                if (!e.Handled && e is { KeyModifiers: KeyModifiers.None, Key: Key.Delete or Key.Back } &&
                    ViewModels.Welcome.Instance.SelectedGroup is { } group &&
                    group != ViewModels.Welcome.AllGroup)
                {
                    group.Delete();
                    e.Handled = true;
                }

                return;
            }

            if (!e.Handled && e.KeyModifiers == KeyModifiers.None)
            {
                if (e.Key == Key.Down && ViewModels.Welcome.Instance.Rows.Count > 0)
                {
                    TreeContainer.SelectedIndex = 0;
                    TreeContainer.Focus(NavigationMethod.Directional);
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    var page = this.FindAncestorOfType<LauncherPage>();
                    if (page is { DataContext: ViewModels.LauncherPage ctx } && ctx.Popup == null)
                        OnClearSearchFilter(this, e);
                }
                else if (e.Key == Key.Enter)
                {
                    if (TreeContainer.SelectedItem is ViewModels.RepositoryNode { IsRepository: true } node)
                    {
                        node.Open();
                        e.Handled = true;
                    }
                }
                else if (e.Key == Key.Delete || e.Key == Key.Back)
                {
                    if (TreeContainer.SelectedItem is ViewModels.RepositoryNode node)
                    {
                        node.Delete();
                        e.Handled = true;
                    }
                }
            }
        }

        private void OnSearchHotKey(object sender, RoutedEventArgs e)
        {
            if (ViewModels.Welcome.Instance.IsRemotePage)
                RemotePage.FocusSearch();
            else
                SearchBox.Focus(NavigationMethod.Directional);
            e.Handled = true;
        }

        private void OnClearSearchFilter(object sender, RoutedEventArgs e)
        {
            ViewModels.Welcome.Instance.ClearSearchFilter();
            SearchBox.Focus(NavigationMethod.Directional);
            e.Handled = true;
        }

        private async void OnRefreshClicked(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            await ViewModels.Welcome.Instance.UpdateStatusAsync(true, _panelLifetime?.Token);
        }

        private void OnToggleStatusCheckClicked(object sender, RoutedEventArgs e)
        {
            var pref = ViewModels.Preferences.Instance;
            pref.CheckRepositoryStatusOnWelcome = !pref.CheckRepositoryStatusOnWelcome;
            e.Handled = true;
        }

        private void OnTreeNodeContextRequested(object sender, ContextRequestedEventArgs ev)
        {
            if (sender is Grid { DataContext: ViewModels.RepositoryNode node } grid)
            {
                var menu = new ContextMenu();

                if (node.IsRepository)
                {
                    var diagnose = new MenuItem { Header = App.Text("Panel.Diagnose") };
                    diagnose.Click += async (_, e) =>
                    {
                        e.Handled = true;
                        var configured = ViewModels.Preferences.Instance.IsGitConfigured();
                        if (configured)
                            await node.UpdateStatusAsync(true, _panelLifetime?.Token);
                        if (TopLevel.GetTopLevel(this) is not Window owner)
                            return;

                        var result = node.Diagnose(configured);
                        var dialog = new PanelDiagnosis();
                        dialog.SetReport(result);
                        if (!await dialog.ShowDialog<bool>(owner))
                            return;

                        if (result.Action == Models.PanelAction.Preferences)
                            App.OpenPreferencesCommand.Execute(null);
                        else if (result.Action == Models.PanelAction.Locate)
                            ViewModels.Welcome.Instance.OpenLocalRepository();
                        else
                            node.Open();
                    };
                    menu.Items.Add(diagnose);
                    var apply = new MenuItem { Header = App.Text("WorkProfile.Apply") };
                    apply.Click += async (_, e) =>
                    {
                        e.Handled = true;
                        var workspace = ViewModels.Preferences.Instance.GetActiveWorkspace();
                        var command = new Commands.ApplyWorkProfile(node.Id, workspace.GitName, workspace.GitEmail, workspace.SSHRemote, workspace.SSHKeyPath);
                        try
                        {
                            var preview = await command.PreviewAsync();
                            if (preview == null)
                            {
                                Models.Notification.Send(null, App.Text("WorkProfile.Invalid"), true);
                                return;
                            }
                            if (!await App.AskConfirmAsync($"{node.Name}\n\n{preview}"))
                                return;

                            var applied = await command.ApplyAsync();
                            if (applied && App.GetLauncher() is { } launcher)
                            {
                                foreach (var page in launcher.Pages)
                                {
                                    if (page.Data is ViewModels.Repository repository && repository.FullPath == node.Id)
                                        repository.RefreshBranches();
                                }
                            }
                            Models.Notification.Send(null, App.Text(applied ? "WorkProfile.Applied" : "WorkProfile.Failed"), !applied);
                        }
                        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                        {
                            Models.Notification.Send(null, App.Text("WorkProfile.Failed"), true);
                        }
                    };
                    menu.Items.Add(apply);
                }

                var refreshStatus = new MenuItem();
                refreshStatus.Header = App.Text("Welcome.RefreshStatus");
                refreshStatus.Icon = this.CreateMenuIcon("Icons.Loading");
                refreshStatus.Click += async (_, e) =>
                {
                    await node.UpdateStatusAsync(true, _panelLifetime?.Token);
                    ViewModels.Welcome.Instance.Refresh();
                    e.Handled = true;
                };

                var edit = new MenuItem();
                edit.Header = App.Text("Welcome.Edit");
                edit.Icon = this.CreateMenuIcon("Icons.Edit");
                edit.Click += (_, e) =>
                {
                    node.Edit();
                    e.Handled = true;
                };

                var move = new MenuItem();
                move.Header = App.Text("Welcome.Move");
                move.Icon = this.CreateMenuIcon("Icons.MoveTo");
                move.Click += (_, e) =>
                {
                    node.Move();
                    e.Handled = true;
                };

                var delete = new MenuItem();
                delete.Header = App.Text("Welcome.Delete");
                delete.Icon = this.CreateMenuIcon("Icons.Clear");
                delete.Click += (_, e) =>
                {
                    node.Delete();
                    e.Handled = true;
                };

                if (node == ViewModels.Welcome.AllGroup)
                {
                    var addRootFolder = new MenuItem();
                    addRootFolder.Header = App.Text("Welcome.AddRootFolder");
                    addRootFolder.Icon = this.CreateMenuIcon("Icons.Folder.Add");
                    addRootFolder.Click += (_, e) =>
                    {
                        ViewModels.Welcome.Instance.AddRootNode();
                        e.Handled = true;
                    };

                    menu.Items.Add(addRootFolder);
                }
                else if (!node.IsRepository)
                {
                    if (node.SubNodes.Count > 0)
                    {
                        var openAll = new MenuItem();
                        openAll.Header = App.Text("Welcome.OpenAllInNode");
                        openAll.Icon = this.CreateMenuIcon("Icons.Folder.Open");
                        openAll.Click += (_, e) =>
                        {
                            node.Open();
                            e.Handled = true;
                        };

                        menu.Items.Add(openAll);
                        menu.Items.Add(refreshStatus);
                        menu.Items.Add(new MenuItem() { Header = "-" });
                    }

                    var addSubFolder = new MenuItem();
                    addSubFolder.Header = App.Text("Welcome.AddSubFolder");
                    addSubFolder.Icon = this.CreateMenuIcon("Icons.Folder.Add");
                    addSubFolder.Click += (_, e) =>
                    {
                        node.AddSubFolder();
                        e.Handled = true;
                    };

                    menu.Items.Add(addSubFolder);
                    menu.Items.Add(edit);
                    menu.Items.Add(move);
                    menu.Items.Add(new MenuItem() { Header = "-" });
                    menu.Items.Add(delete);
                }
                else if (Directory.Exists(node.Id))
                {
                    var open = new MenuItem();
                    open.Header = App.Text("Welcome.OpenOrInit");
                    open.Icon = this.CreateMenuIcon("Icons.Folder.Open");
                    open.Click += (_, e) =>
                    {
                        node.Open();
                        e.Handled = true;
                    };

                    var explore = new MenuItem();
                    explore.Header = App.Text("Repository.Explore");
                    explore.Icon = this.CreateMenuIcon("Icons.Explore");
                    explore.Click += (_, e) =>
                    {
                        node.OpenInFileManager();
                        e.Handled = true;
                    };

                    var terminal = new MenuItem();
                    terminal.Header = App.Text("Repository.Terminal");
                    terminal.Icon = this.CreateMenuIcon("Icons.Terminal");
                    terminal.Click += (_, e) =>
                    {
                        node.OpenTerminal();
                        e.Handled = true;
                    };

                    menu.Items.Add(open);
                    menu.Items.Add(refreshStatus);
                    menu.Items.Add(new MenuItem() { Header = "-" });
                    menu.Items.Add(explore);
                    menu.Items.Add(terminal);
                    menu.Items.Add(new MenuItem() { Header = "-" });
                    menu.Items.Add(edit);
                    menu.Items.Add(move);
                    menu.Items.Add(new MenuItem() { Header = "-" });
                    menu.Items.Add(delete);
                }
                else
                {
                    menu.Items.Add(delete);
                }

                menu.Open(grid);
            }

            ev.Handled = true;
        }

        private void OnPointerPressedTreeNode(object sender, PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(sender as Visual).Properties.IsLeftButtonPressed)
            {
                _pressTreeNodeEvent = e;
                _startDragTreeNode = false;
            }
            else
            {
                _pressTreeNodeEvent = null;
                _startDragTreeNode = false;
            }
        }

        private void OnPointerReleasedOnTreeNode(object _1, PointerReleasedEventArgs _2)
        {
            _pressTreeNodeEvent = null;
            _startDragTreeNode = false;
        }

        private async void OnPointerMovedOverTreeNode(object sender, PointerEventArgs e)
        {
            if (_pressTreeNodeEvent != null &&
                !_startDragTreeNode &&
                sender is Grid { DataContext: ViewModels.RepositoryNode node } grid)
            {
                var delta = e.GetPosition(grid) - _pressTreeNodeEvent.GetPosition(grid);
                var sizeSquired = delta.X * delta.X + delta.Y * delta.Y;
                if (sizeSquired < 64)
                    return;

                _startDragTreeNode = true;

                var data = new DataTransfer();
                data.Add(DataTransferItem.Create(_dndRepoNode, node.Id));
                await DragDrop.DoDragDropAsync(_pressTreeNodeEvent, data, DragDropEffects.Move);
            }
        }

        private void OnTreeViewLostFocus(object _1, RoutedEventArgs _2)
        {
            _pressTreeNodeEvent = null;
            _startDragTreeNode = false;
        }

        private void DragOverTreeView(object sender, DragEventArgs e)
        {
            // Repository list is flat, so nodes can only be moved by dropping them on the group list.
            if (e.DataTransfer.Contains(DataFormat.File) || (sender != TreeContainer && e.DataTransfer.Contains(_dndRepoNode)))
            {
                e.DragEffects = DragDropEffects.Move;
                e.Handled = true;
            }
            else
            {
                e.DragEffects = DragDropEffects.None;
                e.Handled = true;
            }
        }

        private async void DropOnTreeView(object sender, DragEventArgs e)
        {
            // Folders dropped on repository list are added to the group being shown.
            var parent = sender == TreeContainer ? ViewModels.Welcome.Instance.SelectedGroup : null;
            if (parent == ViewModels.Welcome.AllGroup)
                parent = null;

            if (e.DataTransfer.TryGetValue(_dndRepoNode) is { Length: > 1 } nodeId)
            {
                if (sender != TreeContainer)
                {
                    var moved = ViewModels.Welcome.Instance.FindNodeById(nodeId);
                    ViewModels.Welcome.Instance.MoveNode(moved, null);
                }

                e.Handled = true;
            }
            else if (e.DataTransfer.Contains(DataFormat.File))
            {
                e.Handled = true;

                await AddDroppedFoldersAsync(e.DataTransfer.TryGetFiles() ?? [], parent, parent != null || sender != TreeContainer);
            }

            _pressTreeNodeEvent = null;
            _startDragTreeNode = false;
        }

        private void DragOverTreeNode(object sender, DragEventArgs e)
        {
            if (e.DataTransfer.Contains(DataFormat.File) || e.DataTransfer.Contains(_dndRepoNode))
            {
                if (sender is not Grid { DataContext: ViewModels.RepositoryNode })
                    return;

                e.DragEffects = DragDropEffects.Move;
                e.Handled = true;
            }
        }

        private async void DropOnTreeNode(object sender, DragEventArgs e)
        {
            if (sender is not Grid grid)
                return;

            if (grid.DataContext is not ViewModels.RepositoryNode to)
            {
                e.Handled = true;
                return;
            }

            if (to == ViewModels.Welcome.AllGroup)
                to = null;

            if (e.DataTransfer.TryGetValue(_dndRepoNode) is { } nodeId)
            {
                e.Handled = true;

                var moved = ViewModels.Welcome.Instance.FindNodeById(nodeId);
                if (to != moved)
                    ViewModels.Welcome.Instance.MoveNode(moved, to);
            }
            else if (e.DataTransfer.Contains(DataFormat.File))
            {
                e.Handled = true;

                await AddDroppedFoldersAsync(e.DataTransfer.TryGetFiles() ?? [], to, true);
            }

            _pressTreeNodeEvent = null;
            _startDragTreeNode = false;
        }

        private async Task AddDroppedFoldersAsync(IStorageItem[] items, ViewModels.RepositoryNode parent, bool moveNode)
        {
            if (!ViewModels.Preferences.Instance.IsGitConfigured())
            {
                Models.Notification.Send(null, App.Text("NotConfigured"), true);
                return;
            }

            // A popup in progress can't be replaced by the ones opened here.
            if (this.FindAncestorOfType<LauncherPage>() is not { DataContext: ViewModels.LauncherPage page } || !page.CanCreatePopup())
                return;

            var refresh = false;
            foreach (var item in items)
            {
                var root = item.Path.LocalPath;
                if (!Directory.Exists(root))
                {
                    if (File.Exists(root))
                        root = Path.GetDirectoryName(root);
                    else
                        continue;
                }

                // A folder that is not a repository itself: ask which one to open instead of adding the one that contains it.
                if (Directory.Exists(item.Path.LocalPath) && !await new Commands.IsRepositoryRoot(root).GetResultAsync())
                {
                    if (page.CanCreatePopup())
                    {
                        page.Popup = new ViewModels.OpenLocalRepository(page.Node.Id, parent, root);
                        await page.ProcessPopupAsync();
                    }

                    break;
                }

                var rs = await ViewModels.Welcome.Instance.GetRepositoryRootAsync(root);
                if (rs.IsSuccess)
                {
                    await ViewModels.Welcome.Instance.AddRepositoryAsync(rs.StdOut.Trim(), parent, moveNode, false);
                    refresh = true;
                }
                else if (Models.SafeDirectories.IsUntrustedRepository(rs.StdErr) &&
                    Models.SafeDirectories.TryGetSafeDirectoryValue(root, rs.StdErr, out var safeDirectory) &&
                    page.CanCreatePopup())
                {
                    page.Popup = new ViewModels.TrustRepository(page.Node.Id, root, rs.StdErr, safeDirectory, parent, false, false, 0);
                    break; // Stop processing further because `SourceGit` only supports processing one popup at a time.
                }
            }

            if (refresh)
                ViewModels.Welcome.Instance.Refresh();
        }

        private void OnDoubleTappedTreeNode(object sender, TappedEventArgs e)
        {
            if (sender is Grid { DataContext: ViewModels.RepositoryNode node })
            {
                if (node.IsRepository)
                    node.Open();
                else if (node.HasSubGroups)
                    ViewModels.Welcome.Instance.ToggleNodeIsExpanded(node);

                e.Handled = true;
            }
        }

        private PointerPressedEventArgs _pressTreeNodeEvent = null;
        private bool _startDragTreeNode = false;
        private readonly DataFormat<string> _dndRepoNode = DataFormat.CreateStringApplicationFormat("sourcegit-dnd-repo-node");
    }
}
