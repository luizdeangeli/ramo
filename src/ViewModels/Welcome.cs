using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;

using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public class Welcome : ObservableObject
    {
        // Pseudo group shown as the first item of the folder list. It's never saved in preferences.
        // Must be declared before `Instance`, which uses it while being created.
        public static RepositoryNode AllGroup { get; } = new() { IsRepository = false };

        public static Welcome Instance { get; } = new();

        public AvaloniaList<RepositoryNode> Groups
        {
            get;
            private set;
        } = [];

        public AvaloniaList<RepositoryNode> Rows
        {
            get;
            private set;
        } = [];

        public RepositoryNode SelectedGroup
        {
            get => _selectedGroup;
            set
            {
                // `null` is only written by the ListBox while its items are changing.
                if (value != null && SetProperty(ref _selectedGroup, value))
                    RefreshRows();
            }
        }

        public bool IsRemotePage
        {
            get => _isRemotePage;
            set => SetProperty(ref _isRemotePage, value);
        }

        public RemoteRepositories Remote
        {
            get;
        } = new();

        public string RemoteURL
        {
            get => _remoteURL;
            set
            {
                if (SetProperty(ref _remoteURL, value))
                    OnPropertyChanged(nameof(IsRemoteURLValid));
            }
        }

        public bool IsRemoteURLValid => Models.Remote.IsValidURL(_remoteURL?.Trim());

        public bool IsUpdatingStatus
        {
            get => _isUpdatingStatus;
            private set => SetProperty(ref _isUpdatingStatus, value);
        }

        public bool FavoritesOnly
        {
            get => _favoritesOnly;
            set
            {
                if (SetProperty(ref _favoritesOnly, value))
                    RefreshRows();
            }
        }

        public void ToggleFavorite(RepositoryNode node)
        {
            var pref = Preferences.Instance;
            var favorites = pref.GetActiveWorkspace().FavoriteRepositories;
            if (!favorites.Remove(node.Id))
                favorites.Add(node.Id);
            pref.Save();
            RefreshRows();
        }

        public string SearchFilter
        {
            get => _searchFilter;
            set
            {
                if (SetProperty(ref _searchFilter, value))
                    Refresh();
            }
        }

        public CancellationToken StatusCheckCancellationToken => _statusCheckCancellation.Token;

        public Welcome()
        {
            Refresh();
            Preferences.Instance.PropertyChanged += OnPreferencesPropertyChanged;
        }

        public void Refresh()
        {
            if (string.IsNullOrWhiteSpace(_searchFilter))
            {
                foreach (var node in Preferences.Instance.RepositoryNodes)
                    ResetVisibility(node);
            }
            else
            {
                foreach (var node in Preferences.Instance.RepositoryNodes)
                    SetVisibilityBySearch(node);
            }

            RefreshGroups();
            RefreshRows();
        }

        public async Task UpdateStatusAsync(bool force, CancellationToken? token)
        {
            if (_isUpdatingStatus)
                return;

            IsUpdatingStatus = true;

            try
            {
                await PanelRefresh.RunAsync(Preferences.Instance.RepositoryNodes, force, token ?? CancellationToken.None);
                if (!string.IsNullOrWhiteSpace(SearchFilter))
                    Refresh();
            }
            finally
            {
                IsUpdatingStatus = false;
            }
        }

        private async void OnPreferencesPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(Preferences.CheckRepositoryStatusOnWelcome))
                return;

            if (Preferences.Instance.CheckRepositoryStatusOnWelcome)
            {
                while (_isUpdatingStatus)
                    await Task.Delay(50);

                if (!Preferences.Instance.CheckRepositoryStatusOnWelcome)
                    return;

                await UpdateStatusAsync(false, _statusCheckCancellation.Token);
            }
            else
            {
                _statusCheckCancellation.Cancel();
                _statusCheckCancellation = new CancellationTokenSource();
            }
        }

        public void ToggleNodeIsExpanded(RepositoryNode node)
        {
            node.IsExpanded = !node.IsExpanded;

            var old = _selectedGroup;
            RefreshGroups();
            if (old != _selectedGroup)
                RefreshRows();
        }

        public async Task<Commands.Command.Result> GetRepositoryRootAsync(string path)
        {
            if (!Preferences.Instance.IsGitConfigured())
                return Commands.Command.Result.Failed(App.Text("NotConfigured"));

            var isBare = await new Commands.IsBareRepository(path).GetResultAsync();
            if (isBare)
                return new Commands.Command.Result { IsSuccess = true, StdOut = path };

            return await new Commands.QueryRepositoryRootPath(path).GetResultAsync();
        }

        public async Task AddRepositoryAsync(string path, RepositoryNode parent, bool moveNode, bool open)
        {
            var node = Preferences.Instance.FindOrAddNodeByRepositoryPath(path, parent, moveNode);
            await node.UpdateStatusAsync(false, null);

            if (open)
                node.Open();
        }

        public void ShowLocal()
        {
            IsRemotePage = false;
        }

        public void ShowRemote()
        {
            IsRemotePage = true;
            Remote.Activate();
        }

        public void Clone()
        {
            OpenClonePopup(null);
        }

        public void CloneFromRemoteURL()
        {
            if (IsRemoteURLValid)
                OpenClonePopup(_remoteURL.Trim());
        }

        public void CloneHostedRepository(Models.HostedRepository repo, bool preferSSH)
        {
            OpenClonePopup(repo.GetCloneURL(preferSSH));
        }

        public void CreateRepository()
        {
            if (!Preferences.Instance.IsGitConfigured())
            {
                Models.Notification.Send(null, App.Text("NotConfigured"), true);
                return;
            }

            var activePage = App.GetLauncher().ActivePage;
            if (activePage != null && activePage.CanCreatePopup())
                activePage.Popup = new CreateRepository(activePage.Node.Id, _selectedGroup == AllGroup ? null : _selectedGroup);
        }

        private void OpenClonePopup(string url)
        {
            if (!Preferences.Instance.IsGitConfigured())
            {
                Models.Notification.Send(null, App.Text("NotConfigured"), true);
                return;
            }

            var activePage = App.GetLauncher().ActivePage;
            if (activePage != null && activePage.CanCreatePopup())
            {
                var popup = new Clone(activePage.Node.Id);
                if (!string.IsNullOrEmpty(url))
                    popup.Remote = url;
                activePage.Popup = popup;
            }
        }

        public void OpenLocalRepository()
        {
            if (!Preferences.Instance.IsGitConfigured())
            {
                Models.Notification.Send(null, App.Text("NotConfigured"), true);
                return;
            }

            var activePage = App.GetLauncher().ActivePage;
            if (activePage != null && activePage.CanCreatePopup())
                activePage.Popup = new OpenLocalRepository(activePage.Node.Id, null);
        }

        public void OpenTerminal()
        {
            if (!Preferences.Instance.IsGitConfigured())
                Models.Notification.Send(null, App.Text("NotConfigured"), true);
            else
                Native.OS.OpenTerminal(null);
        }

        public void ScanDefaultCloneDir()
        {
            if (!Preferences.Instance.IsGitConfigured())
            {
                Models.Notification.Send(null, App.Text("NotConfigured"), true);
                return;
            }

            var activePage = App.GetLauncher().ActivePage;
            if (activePage != null && activePage.CanCreatePopup())
                activePage.Popup = new ScanRepositories();
        }

        public void ClearSearchFilter()
        {
            SearchFilter = string.Empty;
            IsRemotePage = false; // New or reset welcome page always starts with local repositories.
        }

        public void AddRootNode()
        {
            var activePage = App.GetLauncher().ActivePage;
            if (activePage != null && activePage.CanCreatePopup())
                activePage.Popup = new CreateGroup(null);
        }

        public RepositoryNode FindNodeById(string id, RepositoryNode root = null)
        {
            var collection = (root == null) ? Preferences.Instance.RepositoryNodes : root.SubNodes;
            foreach (var node in collection)
            {
                if (node.Id.Equals(id, StringComparison.Ordinal))
                    return node;

                var sub = FindNodeById(id, node);
                if (sub != null)
                    return sub;
            }

            return null;
        }

        public RepositoryNode FindParentGroup(RepositoryNode node, RepositoryNode group = null)
        {
            var collection = (group == null) ? Preferences.Instance.RepositoryNodes : group.SubNodes;
            if (collection.Contains(node))
                return group;

            foreach (var item in collection)
            {
                if (!item.IsRepository)
                {
                    var parent = FindParentGroup(node, item);
                    if (parent != null)
                        return parent;
                }
            }

            return null;
        }

        public void MoveNode(RepositoryNode from, RepositoryNode to)
        {
            // A group can NOT be moved into itself or any of its sub-groups.
            if (from == null || (to != null && (from == to || FindNodeById(to.Id, from) != null)))
                return;

            Preferences.Instance.MoveNode(from, to, true);
            Refresh();
        }

        private void ResetVisibility(RepositoryNode node)
        {
            node.IsVisible = true;
            foreach (var subNode in node.SubNodes)
                ResetVisibility(subNode);
        }

        private void SetVisibilityBySearch(RepositoryNode node)
        {
            if (!node.IsRepository)
            {
                if (node.Name.Contains(_searchFilter, StringComparison.OrdinalIgnoreCase))
                {
                    node.IsVisible = true;
                    foreach (var subNode in node.SubNodes)
                        ResetVisibility(subNode);
                }
                else
                {
                    bool hasVisibleSubNode = false;
                    foreach (var subNode in node.SubNodes)
                    {
                        SetVisibilityBySearch(subNode);
                        hasVisibleSubNode |= subNode.IsVisible;
                    }
                    node.IsVisible = hasVisibleSubNode;
                }
            }
            else
            {
                node.IsVisible = node.Matches(_searchFilter);
            }
        }

        private void RefreshGroups()
        {
            var rows = new List<RepositoryNode>() { AllGroup };
            MakeGroupRows(rows, Preferences.Instance.RepositoryNodes, 0);

            // The selected group may be removed or hidden by its collapsed parent.
            var selected = _selectedGroup;
            while (selected != null && !rows.Contains(selected))
                selected = FindParentGroup(selected);

            // Only replace the changed range to keep the focus of the unchanged items.
            var start = 0;
            while (start < rows.Count && start < Groups.Count && rows[start] == Groups[start])
                start++;

            var end = 0;
            while (end < rows.Count - start && end < Groups.Count - start && rows[^(end + 1)] == Groups[Groups.Count - end - 1])
                end++;

            if (Groups.Count > start + end)
                Groups.RemoveRange(start, Groups.Count - start - end);
            if (rows.Count > start + end)
                Groups.InsertRange(start, rows.GetRange(start, rows.Count - start - end));

            // Notify twice, since the ListBox has cleared its selection if the selected item was in the replaced range.
            _selectedGroup = null;
            OnPropertyChanged(nameof(SelectedGroup));
            _selectedGroup = selected ?? AllGroup;
            OnPropertyChanged(nameof(SelectedGroup));
        }

        private void RefreshRows()
        {
            var rows = new List<RepositoryNode>();
            CollectVisibleRepositories(rows, _selectedGroup == AllGroup ? Preferences.Instance.RepositoryNodes : _selectedGroup.SubNodes);
            var favorites = new HashSet<string>(Preferences.Instance.GetActiveWorkspace().FavoriteRepositories);
            foreach (var row in rows)
                row.IsFavorite = favorites.Contains(row.Id);
            if (FavoritesOnly)
                rows.RemoveAll(x => !x.IsFavorite);
            rows.Sort((l, r) => l.IsFavorite == r.IsFavorite ?
                Models.NumericSort.Compare(l.Name, r.Name) : r.IsFavorite.CompareTo(l.IsFavorite));

            Rows.Clear();
            Rows.AddRange(rows);
        }

        private void MakeGroupRows(List<RepositoryNode> rows, List<RepositoryNode> nodes, int depth)
        {
            foreach (var node in nodes)
            {
                if (node.IsRepository)
                    continue;

                node.Depth = depth;
                node.HasSubGroups = node.SubNodes.Exists(x => !x.IsRepository);
                rows.Add(node);

                if (node.IsExpanded)
                    MakeGroupRows(rows, node.SubNodes, depth + 1);
            }
        }

        private void CollectVisibleRepositories(List<RepositoryNode> outs, List<RepositoryNode> nodes)
        {
            foreach (var node in nodes)
            {
                if (!node.IsVisible)
                    continue;

                if (node.IsRepository)
                {
                    node.Depth = 0;
                    outs.Add(node);
                }
                else
                {
                    CollectVisibleRepositories(outs, node.SubNodes);
                }
            }
        }

        private RepositoryNode _selectedGroup = AllGroup;
        private bool _favoritesOnly;
        private bool _isRemotePage = false;
        private string _remoteURL = string.Empty;
        private string _searchFilter = string.Empty;
        private bool _isUpdatingStatus = false;
        private CancellationTokenSource _statusCheckCancellation = new();
    }
}
