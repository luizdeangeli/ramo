using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Avalonia.Collections;
using Avalonia.Threading;

using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public class Repository : ObservableObject, Models.IRepository
    {
        public bool IsBare
        {
            get;
        }

        public string FullPath
        {
            get;
        }

        public string GitDir
        {
            get;
        }

        public Models.RepositorySettings Settings
        {
            get => _settings;
        }

        public Models.RepositoryUIStates UIStates
        {
            get => _uiStates;
        }

        public Models.GitFlow GitFlow
        {
            get;
            set;
        } = new();

        public bool FocusOnCurrentBranch
        {
            get => _uiStates.FocusOnCurrentBranch;
            set
            {
                if (value != _uiStates.FocusOnCurrentBranch)
                {
                    _uiStates.FocusOnCurrentBranch = value;
                    OnPropertyChanged();

                    if (value && _historyFilterMode != Models.FilterMode.None)
                        ClearHistoryFilters();
                    else
                        RefreshCommits();
                }
            }
        }

        public Models.FilterMode HistoryFilterMode
        {
            get => _historyFilterMode;
            private set => SetProperty(ref _historyFilterMode, value);
        }

        public bool IsHistoryFiltersCollapsed
        {
            get => _uiStates.IsHistoryFiltersCollapsed;
            set
            {
                if (value != _uiStates.IsHistoryFiltersCollapsed)
                {
                    _uiStates.IsHistoryFiltersCollapsed = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool HasAllowedSignersFile
        {
            get => _hasAllowedSignersFile;
        }

        public int SelectedViewIndex
        {
            get => _selectedViewIndex;
            set
            {
                if (SetProperty(ref _selectedViewIndex, value))
                {
                    OnPropertyChanged(nameof(IsDashboardVisible));
                    OnPropertyChanged(nameof(IsWorkingCopyVisible));
                    OnPropertyChanged(nameof(IsStashesVisible));
                    OnPropertyChanged(nameof(IsBoardVisible));
                    NotifyActivePageChanged();
                    NotifySelectedStashChanged();
                }
            }
        }

        public bool IsHistoryPageActive
        {
            get => IsDashboardVisible && _histories is not { IsSearchingCommits: true };
        }

        public bool IsSearchPageActive
        {
            get => IsDashboardVisible && _histories is { IsSearchingCommits: true };
        }

        public void OpenPage(RepositoryPage page)
        {
            switch (page)
            {
                case RepositoryPage.FileStatus:
                    if (!IsBare)
                        SelectedViewIndex = 1;
                    break;
                case RepositoryPage.Stashes:
                    if (!IsBare)
                        SelectedViewIndex = 2;
                    break;
                case RepositoryPage.Board:
                    SelectedViewIndex = 3;
                    _board.Open();
                    break;
                case RepositoryPage.Search:
                    SelectedViewIndex = 0;
                    _histories.IsSearchingCommits = true;
                    _histories.SearchCommitContext.RequestFocus();
                    break;
                default:
                    if (_histories.IsSearchingCommits)
                        _histories.IsSearchingCommits = false;
                    SelectedViewIndex = 0;
                    break;
            }
        }

        public void OpenStash(Models.Stash stash)
        {
            SelectedViewIndex = 2;
            _stashesPage.SelectedStash = stash;
        }

        /// <summary>The one highlighted in the sidebar, which is none when another page is shown.</summary>
        public Models.Stash ActiveStash
        {
            get => IsStashesVisible ? _stashesPage?.SelectedStash : null;
        }

        public bool IsStashesPageActive
        {
            get => IsStashesVisible && _stashesPage?.SelectedStash == null;
        }

        public void NotifySelectedStashChanged()
        {
            OnPropertyChanged(nameof(ActiveStash));
            OnPropertyChanged(nameof(IsStashesPageActive));
        }

        public void NotifyActivePageChanged()
        {
            OnPropertyChanged(nameof(IsHistoryPageActive));
            OnPropertyChanged(nameof(IsSearchPageActive));
        }

        public Histories Histories
        {
            get => _histories;
        }

        public WorkingCopy WorkingCopy
        {
            get => _workingCopy;
        }

        public StashesPage StashesPage
        {
            get => _stashesPage;
        }

        public Board Board
        {
            get => _board;
        }

        public bool IsBoardVisible
        {
            get => SelectedViewIndex == 3;
        }

        public bool IsDashboardVisible
        {
            get => SelectedViewIndex == 0;
        }

        public bool IsWorkingCopyVisible
        {
            get => SelectedViewIndex == 1;
        }

        public bool IsStashesVisible
        {
            get => SelectedViewIndex == 2;
        }

        public string Filter
        {
            get => _filter;
            set
            {
                if (SetProperty(ref _filter, value))
                {
                    var builder = BuildBranchTree(_branches, _remotes);
                    LocalBranchTrees = builder.Locals;
                    RemoteBranchTrees = builder.Remotes;
                    RebuildPinnedBranchTrees();
                    VisibleTags = BuildVisibleTags();
                    VisibleSubmodules = BuildVisibleSubmodules();
                }
            }
        }

        public List<Models.Remote> Remotes
        {
            get => _remotes;
            private set
            {
                if (SetProperty(ref _remotes, value))
                {
                    if (_histories != null)
                        _histories.HasSingleRemote = value != null && value.Count == 1;
                }
            }
        }

        public List<Models.Branch> Branches
        {
            get => _branches;
            private set
            {
                if (SetProperty(ref _branches, value))
                    _board?.MarkDirty();
            }
        }

        public Models.Branch CurrentBranch
        {
            get => _currentBranch;
            private set
            {
                var oldHead = _currentBranch?.Head;
                if (SetProperty(ref _currentBranch, value))
                {
                    if (_histories != null)
                        _histories.CurrentBranch = value;

                    if (value != null && !value.Head.Equals(oldHead, StringComparison.Ordinal) && _workingCopy is { UseAmend: true })
                        _workingCopy.UseAmend = false;

                    _workingCopy?.RefreshPushTarget();
                    OnPropertyChanged(nameof(CurrentBranchDescription));
                    OnPropertyChanged(nameof(UpstreamDescription));
                    OnPropertyChanged(nameof(LastFetchDescription));
                }
            }
        }

        public string CurrentBranchDescription
        {
            get
            {
                if (_currentBranch is { IsDetachedHead: false })
                    return _currentBranch.Name;

                var head = _currentBranch?.Head ?? ReadHeadFile();
                return head.StartsWith("ref: refs/heads/", StringComparison.Ordinal)
                    ? head.Substring(16)
                    : App.Text("StatusBar.Detached", head.Substring(0, Math.Min(10, head.Length)));
            }
        }

        public string UpstreamDescription
        {
            get
            {
                if (_currentBranch == null || _currentBranch.IsDetachedHead)
                    return string.Empty;
                if (string.IsNullOrEmpty(_currentBranch.Upstream))
                    return App.Text("StatusBar.NoUpstream");

                var name = _currentBranch.Upstream.StartsWith("refs/remotes/", StringComparison.Ordinal) ? _currentBranch.Upstream.Substring(13) : _currentBranch.Upstream;
                return _currentBranch.IsUpstreamGone ? App.Text("StatusBar.UpstreamGone", name) : name;
            }
        }

        /// <summary>
        ///     Says, before any pull, that what the current branch has conflicts with what its upstream has. Empty when it doesn't,
        ///     or when it's not known.
        /// </summary>
        public string UpstreamConflictsDescription
        {
            get => _upstreamConflictsDescription;
            private set => SetProperty(ref _upstreamConflictsDescription, value);
        }

        public string UpstreamConflictsTip
        {
            get => _upstreamConflictsTip;
            private set => SetProperty(ref _upstreamConflictsTip, value);
        }

        /// <summary>
        ///     Only branches that went apart can conflict. The answer is kept for the same pair of commits.
        /// </summary>
        private async Task CheckUpstreamConflictsAsync(List<Models.Branch> branches, CancellationToken token)
        {
            var current = branches.Find(x => x.IsCurrent);
            var upstream = current == null || current.IsDetachedHead || string.IsNullOrEmpty(current.Upstream) ? null : branches.Find(x => x.FullName.Equals(current.Upstream, StringComparison.Ordinal));
            var key = upstream == null || current.Ahead.Count == 0 || current.Behind.Count == 0 ? string.Empty : $"{current.Head} {upstream.Head}";
            if (key == _upstreamConflictsKey)
                return;

            var files = key.Length == 0 ? null : await new Commands.QueryMergeConflicts(FullPath, current.Head, upstream.Head).GetResultAsync().ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                if (token.IsCancellationRequested)
                    return;

                _upstreamConflictsKey = key;
                if (files is { Count: > 0 })
                {
                    var shown = files.Count > 20 ? files.GetRange(0, 20) : files;
                    UpstreamConflictsDescription = App.Text("StatusBar.UpstreamConflicts", files.Count);
                    UpstreamConflictsTip = App.Text("StatusBar.UpstreamConflicts.Tip", upstream.FriendlyName) + "\n\n" + string.Join('\n', shown) + (files.Count > shown.Count ? "\n…" : string.Empty);
                }
                else
                {
                    UpstreamConflictsDescription = string.Empty;
                    UpstreamConflictsTip = string.Empty;
                }
            });
        }

        /// <summary>
        ///     Git writes this file on every fetch. It's left empty when the fetch fails.
        /// </summary>
        public string LastFetchDescription
        {
            get
            {
                var file = new FileInfo(Path.Combine(GitDir, "FETCH_HEAD"));
                return file is { Exists: true, Length: > 0 } ? App.Text("StatusBar.LastFetch", Models.DateTimeFormat.Format(file.LastWriteTime)) : string.Empty;
            }
        }

        public List<BranchTreeNode> LocalBranchTrees
        {
            get => _localBranchTrees;
            private set => SetProperty(ref _localBranchTrees, value);
        }

        public List<BranchTreeNode> RemoteBranchTrees
        {
            get => _remoteBranchTrees;
            private set => SetProperty(ref _remoteBranchTrees, value);
        }

        public List<BranchTreeNode> PinnedBranchTrees
        {
            get => _pinnedBranchTrees;
            private set => SetProperty(ref _pinnedBranchTrees, value);
        }

        public bool HasPinnedBranches
        {
            get => _hasPinnedBranches;
            private set => SetProperty(ref _hasPinnedBranches, value);
        }

        public List<Worktree> Worktrees
        {
            get => _worktrees;
            private set => SetProperty(ref _worktrees, value);
        }

        public List<Models.Tag> Tags
        {
            get => _tags;
            private set => SetProperty(ref _tags, value);
        }

        public bool ShowTagsAsTree
        {
            get => _uiStates.ShowTagsAsTree;
            set
            {
                if (value != _uiStates.ShowTagsAsTree)
                {
                    _uiStates.ShowTagsAsTree = value;
                    VisibleTags = BuildVisibleTags();
                    OnPropertyChanged();
                }
            }
        }

        public object VisibleTags
        {
            get => _visibleTags;
            private set => SetProperty(ref _visibleTags, value);
        }

        public List<Models.Submodule> Submodules
        {
            get => _submodules;
            private set => SetProperty(ref _submodules, value);
        }

        public bool ShowSubmodulesAsTree
        {
            get => _uiStates.ShowSubmodulesAsTree;
            set
            {
                if (value != _uiStates.ShowSubmodulesAsTree)
                {
                    _uiStates.ShowSubmodulesAsTree = value;
                    VisibleSubmodules = BuildVisibleSubmodules();
                    OnPropertyChanged();
                }
            }
        }

        public object VisibleSubmodules
        {
            get => _visibleSubmodules;
            private set => SetProperty(ref _visibleSubmodules, value);
        }

        public int LocalChangesCount
        {
            get => _localChangesCount;
            private set => SetProperty(ref _localChangesCount, value);
        }

        /// <summary>
        ///     Zero changes only means that there is nothing to commit when the last read has worked.
        /// </summary>
        public bool IsClean
        {
            get => _isLocalChangesKnown && _localChangesCount == 0;
        }

        public bool IsLocalChangesUnreadable
        {
            get => _isLocalChangesUnreadable;
            private set => SetProperty(ref _isLocalChangesUnreadable, value);
        }

        public bool MayHaveLocalChanges
        {
            get => _localChangesCount > 0 || (!IsBare && !_isLocalChangesKnown);
        }

        public int StashesCount
        {
            get => _stashesCount;
            private set => SetProperty(ref _stashesCount, value);
        }

        public int LocalBranchesCount
        {
            get => _localBranchesCount;
            private set => SetProperty(ref _localBranchesCount, value);
        }

        public bool IncludeUntracked
        {
            get => _uiStates.IncludeUntrackedInLocalChanges;
            set
            {
                if (value != _uiStates.IncludeUntrackedInLocalChanges)
                {
                    _uiStates.IncludeUntrackedInLocalChanges = value;
                    OnPropertyChanged();
                    RefreshWorkingCopyChanges();
                }
            }
        }

        public bool IsPinnedBranchGroupExpanded
        {
            get => _uiStates.IsPinnedBranchesExpandedInSideBar;
            set
            {
                if (value != _uiStates.IsPinnedBranchesExpandedInSideBar)
                {
                    _uiStates.IsPinnedBranchesExpandedInSideBar = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsLocalBranchGroupExpanded
        {
            get => _uiStates.IsLocalBranchesExpandedInSideBar;
            set
            {
                if (value != _uiStates.IsLocalBranchesExpandedInSideBar)
                {
                    _uiStates.IsLocalBranchesExpandedInSideBar = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsRemoteGroupExpanded
        {
            get => _uiStates.IsRemotesExpandedInSideBar;
            set
            {
                if (value != _uiStates.IsRemotesExpandedInSideBar)
                {
                    _uiStates.IsRemotesExpandedInSideBar = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsTagGroupExpanded
        {
            get => _uiStates.IsTagsExpandedInSideBar;
            set
            {
                if (value != _uiStates.IsTagsExpandedInSideBar)
                {
                    _uiStates.IsTagsExpandedInSideBar = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsSubmoduleGroupExpanded
        {
            get => _uiStates.IsSubmodulesExpandedInSideBar;
            set
            {
                if (value != _uiStates.IsSubmodulesExpandedInSideBar)
                {
                    _uiStates.IsSubmodulesExpandedInSideBar = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsWorktreeGroupExpanded
        {
            get => _uiStates.IsWorktreeExpandedInSideBar;
            set
            {
                if (value != _uiStates.IsWorktreeExpandedInSideBar)
                {
                    _uiStates.IsWorktreeExpandedInSideBar = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsStashGroupExpanded
        {
            get => _uiStates.IsStashExpandedInSideBar;
            set
            {
                if (value != _uiStates.IsStashExpandedInSideBar)
                {
                    _uiStates.IsStashExpandedInSideBar = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsSortingLocalBranchByName
        {
            get => _uiStates.LocalBranchSortMode == Models.BranchSortMode.Name;
            set
            {
                _uiStates.LocalBranchSortMode = value ? Models.BranchSortMode.Name : Models.BranchSortMode.CommitterDate;
                OnPropertyChanged();

                var builder = BuildBranchTree(_branches, _remotes);
                LocalBranchTrees = builder.Locals;
                RemoteBranchTrees = builder.Remotes;
                RebuildPinnedBranchTrees();
            }
        }

        public bool IsSortingRemoteBranchByName
        {
            get => _uiStates.RemoteBranchSortMode == Models.BranchSortMode.Name;
            set
            {
                _uiStates.RemoteBranchSortMode = value ? Models.BranchSortMode.Name : Models.BranchSortMode.CommitterDate;
                OnPropertyChanged();

                var builder = BuildBranchTree(_branches, _remotes);
                LocalBranchTrees = builder.Locals;
                RemoteBranchTrees = builder.Remotes;
                RebuildPinnedBranchTrees();
            }
        }

        public bool IsBranchPinned(Models.Branch branch)
        {
            return _uiStates.PinnedBranches.Contains(branch.FullName);
        }

        public void TogglePinBranch(Models.Branch branch)
        {
            var pinned = _uiStates.PinnedBranches;
            if (!pinned.Remove(branch.FullName))
            {
                pinned.Add(branch.FullName);
                if (pinned.Count == 1)
                    IsPinnedBranchGroupExpanded = true;
            }

            _uiStates.Save();
            RebuildPinnedBranchTrees();
        }

        private void RebuildPinnedBranchTrees(bool removeStale = false)
        {
            var pinned = _uiStates.PinnedBranches;
            var nodes = new List<BranchTreeNode>();
            var stale = new List<string>();

            foreach (var fullName in pinned)
            {
                var branch = _branches.Find(x => x.IsLocal &&
                    x.FullName.Equals(fullName, StringComparison.Ordinal));
                if (branch == null)
                {
                    stale.Add(fullName);
                    continue;
                }

                if (!string.IsNullOrEmpty(_filter) &&
                    !branch.FullName.Contains(_filter, StringComparison.OrdinalIgnoreCase))
                    continue;

                nodes.Add(BranchTreeNode.Create(
                    branch.Name,
                    branch.FullName,
                    branch,
                    branch.CommitterDate));
            }

            if (removeStale && stale.Count > 0)
            {
                foreach (var s in stale)
                    pinned.Remove(s);
                _uiStates.Save();
            }

            HasPinnedBranches = nodes.Count > 0;
            PinnedBranchTrees = nodes;
        }

        public bool IsSortingTagsByName
        {
            get => _uiStates.TagSortMode == Models.TagSortMode.Name;
            set
            {
                _uiStates.TagSortMode = value ? Models.TagSortMode.Name : Models.TagSortMode.CreatorDate;
                OnPropertyChanged();
                VisibleTags = BuildVisibleTags();
            }
        }

        public InProgressContext InProgressContext
        {
            get => _workingCopy?.InProgressContext;
        }

        public bool IsSkippingOrAbortingMerge
        {
            get => _workingCopy is { InProgressContext: { }, IsCommitting: true };
        }

        public Models.BisectState BisectState
        {
            get => _bisectState;
            private set => SetProperty(ref _bisectState, value);
        }

        public bool IsBisectCommandRunning
        {
            get => _isBisectCommandRunning;
            private set => SetProperty(ref _isBisectCommandRunning, value);
        }

        public bool IsAutoFetching
        {
            get => _isAutoFetching;
            private set => SetProperty(ref _isAutoFetching, value);
        }

        public AvaloniaList<Models.IssueTracker> IssueTrackers
        {
            get;
        } = [];

        public AvaloniaList<CommandLog> Logs
        {
            get;
        } = [];

        public Models.OperationJournal Journal { get; }

        public Repository(bool isBare, string path, string gitDir)
        {
            IsBare = isBare;
            FullPath = path.Replace('\\', '/').TrimEnd('/');
            GitDir = gitDir.Replace('\\', '/').TrimEnd('/');

            var commonDirFile = Path.Combine(GitDir, "commondir");
            var isWorktree = GitDir.IndexOf("/worktrees/", StringComparison.Ordinal) > 0 &&
                          File.Exists(commonDirFile);

            if (isWorktree)
            {
                var commonDir = File.ReadAllText(commonDirFile).Trim();
                if (Path.IsPathRooted(commonDir))
                    commonDir = new DirectoryInfo(commonDir).FullName;
                else
                    commonDir = new DirectoryInfo(Path.Combine(GitDir, commonDir)).FullName;

                _gitCommonDir = commonDir.Replace('\\', '/').TrimEnd('/');
            }
            else
            {
                _gitCommonDir = GitDir;
            }

            _settings = Models.RepositorySettings.Get(_gitCommonDir);
            _uiStates = Models.RepositoryUIStates.Load(GitDir);
            Journal = new Models.OperationJournal(FullPath, GitDir, () => SendNotification(App.Text("Journal.Error"), true));
        }

        public void Open()
        {
            try
            {
                _watcher = new Models.Watcher(this, FullPath, _gitCommonDir);
            }
            catch (Exception ex)
            {
                SendNotification($"Failed to start watcher for repository: '{FullPath}'. You may need to press 'F5' to refresh repository manually!\n\nReason: {ex.Message}", true);
            }

            _historyFilterMode = _uiStates.GetHistoryFilterMode();
            _histories = new Histories(this);
            _workingCopy = new WorkingCopy(this) { CommitMessage = _uiStates.LastCommitMessage };
            _stashesPage = new StashesPage(this);
            _board = new Board(this);
            _selectedViewIndex = Preferences.Instance.ShowLocalChangesByDefault ? 1 : 0;
            _lastFetchTime = DateTime.Now;
            _autoFetchTimer = new Timer(AutoFetchByTimer, null, 5000, 5000);
            RefreshAll();
            Task.Run(() => Commands.AutoStash.NotifyInterruptedAsync(FullPath, GitDir));
        }

        public void Close()
        {
            var commitMessage = _workingCopy.CommitMessage;
            if (!string.IsNullOrEmpty(commitMessage) && _workingCopy.InProgressContext != null)
            {
                File.WriteAllText(Path.Combine(GitDir, "MERGE_MSG"), commitMessage);
                commitMessage = string.Empty; // Clears this from ui-state, since it is already saved in MERGE_MSG file.
            }

            _uiStates.LastCommitMessage = commitMessage;
            _uiStates.Save();
            _board?.Close();

            if (_cancellationRefreshBranches is { IsCancellationRequested: false })
                _cancellationRefreshBranches.Cancel();
            if (_cancellationRefreshTags is { IsCancellationRequested: false })
                _cancellationRefreshTags.Cancel();
            if (_cancellationRefreshWorkingCopyChanges is { IsCancellationRequested: false })
                _cancellationRefreshWorkingCopyChanges.Cancel();
            if (_cancellationRefreshCommits is { IsCancellationRequested: false })
                _cancellationRefreshCommits.Cancel();
            if (_cancellationRefreshStashes is { IsCancellationRequested: false })
                _cancellationRefreshStashes.Cancel();

            _watcher?.Dispose();
            _autoFetchTimer.Dispose();
        }

        public bool IsMergeOrRebaseInProgress()
        {
            return File.Exists(Path.Combine(GitDir, "MERGE_HEAD")) ||
                Directory.Exists(Path.Combine(GitDir, "rebase-merge")) ||
                Directory.Exists(Path.Combine(GitDir, "rebase-apply"));
        }

        public void SendNotification(string message, bool isError = false)
        {
            Models.Notification.Send(FullPath, message, isError);
        }

        public bool CanCreatePopup()
        {
            var page = GetOwnerPage();
            if (page == null)
                return false;

            return !_isAutoFetching && page.CanCreatePopup();
        }

        public void ShowPopup(Popup popup)
        {
            var page = GetOwnerPage();
            if (page == null)
                return;

            page.Popup = popup switch
            {
                CheckoutRemoteBranch => popup,
                CreateBranch branch => TabbedPopup.ForBranch(this, branch),
                CreateTag tag => TabbedPopup.ForTag(this, tag),
                _ => popup,
            };
        }

        public async Task ShowAndStartPopupAsync(Popup popup)
        {
            var page = GetOwnerPage();
            page.Popup = popup;

            if (popup.CanStartDirectly())
                await page.ProcessPopupAsync();
        }

        public bool IsGitFlowEnabled()
        {
            return GitFlow is { IsValid: true } &&
                _branches.Find(x => x.IsLocal && x.Name.Equals(GitFlow.ProductionBranch, StringComparison.Ordinal)) != null &&
                _branches.Find(x => x.IsLocal && x.Name.Equals(GitFlow.DevelopmentBranch, StringComparison.Ordinal)) != null;
        }

        public Models.GitFlowBranchType GetGitFlowType(Models.Branch b)
        {
            if (!IsGitFlowEnabled())
                return Models.GitFlowBranchType.None;

            var name = b.Name;
            if (name.StartsWith(GitFlow.FeaturePrefix, StringComparison.Ordinal))
                return Models.GitFlowBranchType.Feature;
            if (name.StartsWith(GitFlow.ReleasePrefix, StringComparison.Ordinal))
                return Models.GitFlowBranchType.Release;
            if (name.StartsWith(GitFlow.HotfixPrefix, StringComparison.Ordinal))
                return Models.GitFlowBranchType.Hotfix;
            return Models.GitFlowBranchType.None;
        }

        public bool IsLFSEnabled()
        {
            var path = Path.Combine(GitDir, "hooks", "pre-push");
            if (!File.Exists(path))
                return false;

            try
            {
                var content = File.ReadAllText(path);
                return content.Contains("git lfs pre-push");
            }
            catch
            {
                return false;
            }
        }

        public async Task InstallLFSAsync()
        {
            var log = CreateLog("Install LFS");
            var succ = await new Commands.LFS(FullPath).Use(log).InstallAsync();
            if (succ)
                SendNotification("LFS enabled successfully!");

            log.Complete();
        }

        public async Task<bool> TrackLFSFileAsync(string pattern, bool isFilenameMode)
        {
            var log = CreateLog("Track LFS");
            var succ = await new Commands.LFS(FullPath)
                .Use(log)
                .TrackAsync(pattern, isFilenameMode);

            if (succ)
                SendNotification($"Tracking successfully! Pattern: {pattern}");

            log.Complete();
            return succ;
        }

        public async Task<bool> LockLFSFileAsync(string remote, string path)
        {
            var log = CreateLog("Lock LFS File");
            var succ = await new Commands.LFS(FullPath)
                .Use(log)
                .LockAsync(remote, path);

            if (succ)
                SendNotification($"Lock file successfully! File: {path}");

            log.Complete();
            return succ;
        }

        public async Task<bool> UnlockLFSFileAsync(string remote, string path, bool force, bool notify)
        {
            var log = CreateLog("Unlock LFS File");
            var succ = await new Commands.LFS(FullPath)
                .Use(log)
                .UnlockAsync(remote, path, force);

            if (succ && notify)
                SendNotification($"Unlock file successfully! File: {path}");

            log.Complete();
            return succ;
        }

        public CommandLog CreateLog(string name)
        {
            var log = new CommandLog(name);
            Logs.Insert(0, log);
            return log;
        }

        public string GetRecommandedWorktreeDir()
        {
            var commonDirFile = Path.Combine(GitDir, "commondir");
            var isWorktree = GitDir.IndexOf("/worktrees/", StringComparison.Ordinal) > 0 && File.Exists(commonDirFile);
            var parentFolder = Path.GetFullPath(Path.Combine(FullPath, ".."));
            if (isWorktree)
                return parentFolder;

            var dirName = $"{Path.GetFileName(FullPath)}-worktrees";
            return Path.Combine(parentFolder, dirName);
        }

        public void RefreshAll()
        {
            RefreshCommits();
            RefreshBranches();
            RefreshTags();
            RefreshSubmodules();
            RefreshWorktrees();
            RefreshWorkingCopyChanges();
            RefreshStashes();

            Task.Run(async () =>
            {
                var issuetrackers = new List<Models.IssueTracker>();
                await new Commands.IssueTracker(FullPath, true).ReadAllAsync(issuetrackers, true).ConfigureAwait(false);
                await new Commands.IssueTracker(FullPath, false).ReadAllAsync(issuetrackers, false).ConfigureAwait(false);
                Dispatcher.UIThread.Post(() =>
                {
                    IssueTrackers.Clear();
                    IssueTrackers.AddRange(issuetrackers);
                });

                var config = await new Commands.Config(FullPath).ReadAllAsync().ConfigureAwait(false);
                _hasAllowedSignersFile = config.TryGetValue("gpg.ssh.allowedsignersfile", out var allowedSignersFile) && !string.IsNullOrEmpty(allowedSignersFile);
                GitFlow.Parse(config);
            });
        }

        public async Task RefreshFromRemotesAsync()
        {
            if (!CanCreatePopup())
            {
                if (!IsAutoFetching)
                    RefreshAll();
                return;
            }

            IsAutoFetching = true;
            CommandLog log = null;
            try
            {
                var remotes = await new Commands.QueryRemotes(FullPath).GetResultAsync();
                if (remotes.Count == 0)
                    return;

                log = CreateLog("Fetch");
                var failed = new List<string>();
                var anySucceeded = false;
                foreach (var remote in remotes)
                {
                    if (await new Commands.Fetch(FullPath, remote) { AllowPrompt = false }.Use(log).ExecAsync())
                        anySucceeded = true;
                    else
                        failed.Add(remote.Name);
                }

                if (anySucceeded)
                    MarkFetched();
                if (failed.Count > 0)
                    SendNotification(App.Text("Repository.RefreshFetchFailed", string.Join(", ", failed)), true);
            }
            finally
            {
                log?.Complete();
                IsAutoFetching = false;
                if (GetOwnerPage() != null)
                    RefreshAll();
            }
        }

        public async Task FetchAsync(bool autoStart)
        {
            if (!CanCreatePopup())
                return;

            if (_remotes.Count == 0)
            {
                SendNotification("No remotes added to this repository!!!", true);
                return;
            }

            if (autoStart)
                await ShowAndStartPopupAsync(new Fetch(this));
            else
                ShowPopup(new Fetch(this));
        }

        public async Task PullAsync(bool autoStart)
        {
            if (IsBare || !CanCreatePopup())
                return;

            if (_remotes.Count == 0)
            {
                SendNotification("No remotes added to this repository!!!", true);
                return;
            }

            if (_currentBranch == null)
            {
                SendNotification("Can NOT find current branch!!!", true);
                return;
            }

            var pull = new Pull(this, null);
            if (autoStart && pull.SelectedBranch != null)
                await ShowAndStartPopupAsync(pull);
            else
                ShowPopup(pull);
        }

        public async Task PushAsync(bool autoStart)
        {
            if (!CanCreatePopup())
                return;

            if (_remotes.Count == 0)
            {
                SendNotification("No remotes added to this repository!!!", true);
                return;
            }

            if (_currentBranch == null)
            {
                SendNotification("Can NOT find current branch!!!", true);
                return;
            }

            var push = new Push(this, null);
            if (autoStart)
                await ShowAndStartPopupAsync(push);
            else if (push.SelectedRemote is { } remote && _remotes.Contains(remote))
                ShowPopup(new PushBranches(this, remote, push.HasPreferredTarget ? push.SelectedRemoteBranch?.Name : null));
            else
                ShowPopup(push); // `branch.<name>.pushRemote` points to something that is not a configured remote.
        }

        /// <summary>
        ///     Takes back the last operation of the recovery history, after showing what will change.
        /// </summary>
        public async Task UndoLastOperationAsync()
        {
            if (!CanCreatePopup())
                return;

            var step = await Journal.FindUndoAsync();
            if (step == null)
            {
                SendNotification(App.Text("Undo.Nothing"), false);
                return;
            }

            if (!await App.AskConfirmAsync(DescribeUndo(step)))
                return;

            bool done;
            using (LockWatcher())
            {
                var log = CreateLog("Undo");
                done = await Journal.UndoAsync(step, log);
                log.Complete();
            }

            if (!done)
                SendNotification(App.Text("Undo.Failed"), true);
            RefreshAll();
        }

        public static string DescribeUndo(Models.UndoStep step)
        {
            var entry = step.Entry;
            var kind = App.Text(entry.Kind == Models.OperationKind.Undo && entry.Redo ? "Journal.Redo" : $"Journal.{entry.Kind}");
            var title = App.Text(step.IsRedo ? "Undo.TitleRedo" : "Undo.Title", kind, entry.Time.ToLocalTime().ToString("g"));
            var target = step.Target.Substring(0, 10);
            var detail = step.Action switch
            {
                Models.UndoAction.RestoreBranch => App.Text("Undo.Restore", step.Branch, target),
                Models.UndoAction.DeleteBranch => App.Text("Undo.Delete", step.Branch, target),
                _ => App.Text(entry.Soft ? "Undo.MoveSoft" : "Undo.MoveKeep", step.Branch, entry.After.Substring(0, 10), target),
            };
            return $"{title}\n\n{detail}";
        }

        public void ApplyPatch()
        {
            if (CanCreatePopup())
                ShowPopup(new Apply(this));
        }

        public async Task ExecCustomActionAsync(Models.CustomAction action, object scopeTarget)
        {
            if (!CanCreatePopup())
                return;

            var popup = new ExecuteCustomAction(this, action, scopeTarget);
            if (action.Controls.Count == 0)
                await ShowAndStartPopupAsync(popup);
            else
                ShowPopup(popup);
        }

        public async Task CleanupAsync()
        {
            if (CanCreatePopup())
                await ShowAndStartPopupAsync(new Cleanup(this));
        }

        public void ClearFilter()
        {
            Filter = string.Empty;
        }

        public IDisposable LockWatcher()
        {
            return _watcher?.Lock();
        }

        public void RefreshAfterCreateBranch(Models.Branch created, bool checkout)
        {
            _watcher?.MarkBranchUpdated();

            _branches.RemoveAll(b => b.IsLocal && b.Name.Equals(created.Name, StringComparison.Ordinal));
            _branches.Add(created);

            if (checkout)
            {
                if (_currentBranch.IsDetachedHead)
                {
                    _branches.Remove(_currentBranch);
                }
                else
                {
                    _currentBranch.IsCurrent = false;
                    _currentBranch.WorktreePath = null;
                }

                created.IsCurrent = true;
                created.WorktreePath = FullPath;

                var folderEndIdx = created.FullName.LastIndexOf('/');
                if (folderEndIdx > 10)
                    _uiStates.ExpandedBranchNodesInSideBar.Add(created.FullName.Substring(0, folderEndIdx));

                if (_historyFilterMode == Models.FilterMode.Included &&
                    !_uiStates.IsCoveredByFolderFilter(created.FullName, Models.FilterType.LocalBranchFolder))
                    SetBranchFilterMode(created, Models.FilterMode.Included, false, false);

                CurrentBranch = created;
            }

            var locals = new List<Models.Branch>();
            var count = 0;
            foreach (var b in _branches)
            {
                if (b.IsLocal)
                {
                    locals.Add(b);
                    if (!b.IsDetachedHead)
                        count++;
                }
            }

            var builder = BuildBranchTree(locals, [], false);
            LocalBranchTrees = builder.Locals;
            RebuildPinnedBranchTrees();
            LocalBranchesCount = count;

            RefreshCommits();
            RefreshWorkingCopyChanges();
            RefreshWorktrees();
        }

        public void RefreshAfterCheckoutBranch(Models.Branch checkouted)
        {
            _watcher?.MarkBranchUpdated();

            if (_currentBranch.IsDetachedHead)
            {
                _branches.Remove(_currentBranch);
            }
            else
            {
                _currentBranch.IsCurrent = false;
                _currentBranch.WorktreePath = null;
            }

            checkouted.IsCurrent = true;
            checkouted.WorktreePath = FullPath;
            if (_historyFilterMode == Models.FilterMode.Included &&
                !_uiStates.IsCoveredByFolderFilter(checkouted.FullName, Models.FilterType.LocalBranchFolder))
                SetBranchFilterMode(checkouted, Models.FilterMode.Included, false, false);

            List<Models.Branch> locals = [];
            foreach (var b in _branches)
            {
                if (b.IsLocal)
                    locals.Add(b);
            }

            var builder = BuildBranchTree(locals, [], false);
            LocalBranchTrees = builder.Locals;
            RebuildPinnedBranchTrees();
            CurrentBranch = checkouted;
            GetOwnerPage()?.ChangeDirtyState(Models.DirtyState.HasPendingPullOrPush, !checkouted.IsTrackStatusVisible);

            RefreshCommits();
            RefreshWorkingCopyChanges();
            RefreshWorktrees();
        }

        public void RefreshAfterRenameBranch(Models.Branch b, string newName)
        {
            _watcher?.MarkBranchUpdated();

            var newFullName = $"refs/heads/{newName}";
            _uiStates.RenameBranchFilter(b.FullName, newFullName);

            var pinnedIdx = _uiStates.PinnedBranches.IndexOf(b.FullName);
            if (pinnedIdx >= 0)
                _uiStates.PinnedBranches[pinnedIdx] = newFullName;

            var renamed = new Models.Branch
            {
                Name = newName,
                FullName = newFullName,
                CommitterDate = b.CommitterDate,
                Head = b.Head,
                IsLocal = b.IsLocal,
                IsCurrent = b.IsCurrent,
                IsDetachedHead = b.IsDetachedHead,
                Upstream = b.Upstream,
                Ahead = b.Ahead,
                Behind = b.Behind,
                Remote = b.Remote,
                IsUpstreamGone = b.IsUpstreamGone,
                WorktreePath = b.WorktreePath,
            };

            _branches.Remove(b);
            _branches.Add(renamed);

            if (b.IsCurrent)
                CurrentBranch = renamed;

            List<Models.Branch> locals = [];
            foreach (var branch in _branches)
            {
                if (branch.IsLocal)
                    locals.Add(branch);
            }

            var builder = BuildBranchTree(locals, [], false);
            LocalBranchTrees = builder.Locals;
            RebuildPinnedBranchTrees();

            RefreshCommits();
            RefreshWorktrees();
        }

        public void MarkBranchesDirtyManually()
        {
            _watcher?.MarkBranchUpdated();
            RefreshBranches();
            RefreshCommits();
            RefreshWorkingCopyChanges();
            RefreshWorktrees();
        }

        public void MarkTagsDirtyManually()
        {
            _watcher?.MarkTagUpdated();
            RefreshTags();
            RefreshCommits();
        }

        public void MarkWorkingCopyDirtyManually()
        {
            _watcher?.MarkWorkingCopyUpdated();
            RefreshWorkingCopyChanges();
        }

        public void MarkStashesDirtyManually()
        {
            _watcher?.MarkStashUpdated();
            RefreshStashes();
        }

        public void MarkSubmodulesDirtyManually()
        {
            _watcher?.MarkSubmodulesUpdated();
            RefreshSubmodules();
        }

        public void MarkFetched()
        {
            _lastFetchTime = DateTime.Now;
            OnPropertyChanged(nameof(LastFetchDescription));
        }

        public void NavigateToCommit(string sha, bool isDelayMode = false)
        {
            if (isDelayMode)
            {
                _navigateToCommitDelayed = sha;
                return;
            }

            // The search page covers the graph. It's kept when the link was clicked in the details of a found commit, which are
            // updated in place.
            if (_histories is { IsSearchingCommits: true })
                _histories.IsSearchingCommits = false;

            ShowCommitInHistory(sha);
        }

        public void ShowCommitInHistory(string sha)
        {
            SelectedViewIndex = 0;
            _histories?.NavigateTo(sha);
        }

        public void SetCommitMessage(string message)
        {
            if (_workingCopy is not null)
                _workingCopy.CommitMessage = message;
        }

        public void ClearCommitMessage()
        {
            if (_workingCopy is not null)
                _workingCopy.CommitMessage = string.Empty;
        }

        public Models.Commit GetSelectedCommitInHistory()
        {
            return (_histories?.DetailContext as CommitDetail)?.Commit;
        }

        public void ClearHistoryFilters()
        {
            _uiStates.HistoryFilters.Clear();
            HistoryFilterMode = Models.FilterMode.None;

            ResetBranchTreeFilterMode(LocalBranchTrees);
            ResetBranchTreeFilterMode(RemoteBranchTrees);
            ResetTagFilterMode();
            RefreshCommits();
        }

        public void RemoveHistoryFilter(Models.HistoryFilter filter)
        {
            if (_uiStates.HistoryFilters.Remove(filter))
            {
                HistoryFilterMode = _uiStates.GetHistoryFilterMode();
                RefreshHistoryFilters(true);
            }
        }

        public void UpdateBranchNodeIsExpanded(BranchTreeNode node)
        {
            if (_uiStates == null || !string.IsNullOrWhiteSpace(_filter))
                return;

            if (node.IsExpanded)
            {
                if (!_uiStates.ExpandedBranchNodesInSideBar.Contains(node.Path))
                    _uiStates.ExpandedBranchNodesInSideBar.Add(node.Path);
            }
            else
            {
                _uiStates.ExpandedBranchNodesInSideBar.Remove(node.Path);
            }
        }

        public void SetTagFilterMode(Models.Tag tag, Models.FilterMode mode)
        {
            // Auto turn off `FocusOnCurrentBranch` when user set a tag filter manually.
            if (_uiStates.FocusOnCurrentBranch)
            {
                _uiStates.FocusOnCurrentBranch = false;
                OnPropertyChanged(nameof(FocusOnCurrentBranch));
            }

            var changed = _uiStates.UpdateHistoryFilters(tag.Name, Models.FilterType.Tag, mode);
            if (changed)
                RefreshHistoryFilters(true);
        }

        public void SetBranchFilterMode(Models.Branch branch, Models.FilterMode mode, bool clearExists, bool refresh)
        {
            var node = FindBranchNode(branch.IsLocal ? _localBranchTrees : _remoteBranchTrees, branch.FullName);
            if (node != null)
                SetBranchFilterMode(node, mode, clearExists, refresh);
        }

        public void SetBranchFilterMode(BranchTreeNode node, Models.FilterMode mode, bool clearExists, bool refresh)
        {
            // Auto turn off `FocusOnCurrentBranch` when user set a branch filter manually.
            if (_uiStates.FocusOnCurrentBranch)
            {
                _uiStates.FocusOnCurrentBranch = false;
                OnPropertyChanged(nameof(FocusOnCurrentBranch));
            }

            var isLocal = node.Path.StartsWith("refs/heads/", StringComparison.Ordinal);
            var tree = isLocal ? _localBranchTrees : _remoteBranchTrees;

            if (clearExists)
            {
                _uiStates.HistoryFilters.Clear();
                HistoryFilterMode = Models.FilterMode.None;
            }

            if (node.Backend is Models.Branch branch)
            {
                var type = isLocal ? Models.FilterType.LocalBranch : Models.FilterType.RemoteBranch;
                var changed = _uiStates.UpdateHistoryFilters(node.Path, type, mode);
                if (!changed)
                    return;

                if (isLocal && !string.IsNullOrEmpty(branch.Upstream) && !branch.IsUpstreamGone)
                    _uiStates.UpdateHistoryFilters(branch.Upstream, Models.FilterType.RemoteBranch, mode);
            }
            else
            {
                var type = isLocal ? Models.FilterType.LocalBranchFolder : Models.FilterType.RemoteBranchFolder;
                var changed = _uiStates.UpdateHistoryFilters(node.Path, type, mode);
                if (!changed)
                    return;

                _uiStates.RemoveBranchFiltersByPrefix(node.Path);
            }

            var parentType = isLocal ? Models.FilterType.LocalBranchFolder : Models.FilterType.RemoteBranchFolder;
            var cur = node;
            do
            {
                var lastSepIdx = cur.Path.LastIndexOf('/');
                if (lastSepIdx <= 0)
                    break;

                var parentPath = cur.Path.Substring(0, lastSepIdx);
                var parent = FindBranchNode(tree, parentPath);
                if (parent == null)
                    break;

                _uiStates.UpdateHistoryFilters(parent.Path, parentType, Models.FilterMode.None);
                cur = parent;
            } while (true);

            RefreshHistoryFilters(refresh);
        }

        public async Task StashAllAsync(bool autoStart)
        {
            if (!CanCreatePopup())
                return;

            var popup = new StashChanges(this, null);
            if (autoStart)
                await ShowAndStartPopupAsync(popup);
            else
                ShowPopup(popup);
        }

        public void NotifyIsSkippingOrAbortingMergeChanged()
        {
            OnPropertyChanged(nameof(IsSkippingOrAbortingMerge));
        }

        public async Task SkipMergeAsync()
        {
            if (_workingCopy is not { IsCommitting: false } wc)
                return;

            await wc.SkipMergeAsync();
        }

        public async Task AbortMergeAsync()
        {
            if (_workingCopy is not { IsCommitting: false } wc)
                return;

            await wc.AbortMergeAsync();
        }

        public List<(Models.CustomAction, CustomActionContextMenuLabel)> GetCustomActions(Models.CustomActionScope scope)
        {
            var actions = new List<(Models.CustomAction, CustomActionContextMenuLabel)>();

            foreach (var act in Preferences.Instance.CustomActions)
            {
                if (act.Scope == scope)
                    actions.Add((act, new CustomActionContextMenuLabel(act.Name, true)));
            }

            foreach (var act in _settings.CustomActions)
            {
                if (act.Scope == scope)
                    actions.Add((act, new CustomActionContextMenuLabel(act.Name, false)));
            }

            return actions;
        }

        public async Task ExecBisectCommandAsync(string subcmd)
        {
            using var lockWatcher = _watcher?.Lock();
            IsBisectCommandRunning = true;

            var log = CreateLog($"Bisect({subcmd})");

            var succ = await new Commands.Bisect(FullPath, subcmd).Use(log).ExecAsync();
            log.Complete();

            var head = await new Commands.QueryRevisionByRefName(FullPath, "HEAD").GetResultAsync();
            if (!succ)
                SendNotification(log.Content.Substring(log.Content.IndexOf('\n')).Trim(), true);
            else if (log.Content.Contains("is the first bad commit"))
                SendNotification(log.Content.Substring(log.Content.IndexOf('\n')).Trim());

            MarkBranchesDirtyManually();
            NavigateToCommit(head, true);
            IsBisectCommandRunning = false;
        }

        public bool MayHaveSubmodules()
        {
            var modulesFile = Path.Combine(FullPath, ".gitmodules");
            var info = new FileInfo(modulesFile);
            return info.Exists && info.Length > 20;
        }

        public void RefreshBranches()
        {
            if (_cancellationRefreshBranches is { IsCancellationRequested: false })
                _cancellationRefreshBranches.Cancel();

            _cancellationRefreshBranches = new CancellationTokenSource();
            var token = _cancellationRefreshBranches.Token;

            Task.Run(async () =>
            {
                var branches = await new Commands.QueryBranches(FullPath).GetResultAsync().ConfigureAwait(false);
                var remotes = await new Commands.QueryRemotes(FullPath).GetResultAsync().ConfigureAwait(false);
                var builder = BuildBranchTree(branches, remotes);
                _ = CheckUpstreamConflictsAsync(branches, token);

                Dispatcher.UIThread.Post(() =>
                {
                    if (token.IsCancellationRequested)
                        return;

                    Remotes = remotes;
                    WarnAboutPasswordsInURL();
                    Branches = branches;
                    CurrentBranch = branches.Find(x => x.IsCurrent);
                    LocalBranchTrees = builder.Locals;
                    RemoteBranchTrees = builder.Remotes;

                    // `QueryBranches` returns an empty list when it fails, so pinned branches can not be considered deleted.
                    RebuildPinnedBranchTrees(branches.Count > 0);

                    ValidateHistoryFilters(true);

                    var localBranchesCount = 0;
                    foreach (var b in branches)
                    {
                        if (b.IsLocal && !b.IsDetachedHead)
                            localBranchesCount++;
                    }
                    LocalBranchesCount = localBranchesCount;

                    if (_workingCopy != null)
                        _workingCopy.HasRemotes = remotes.Count > 0;

                    var hasPendingPullOrPush = CurrentBranch?.IsTrackStatusVisible ?? false;
                    GetOwnerPage()?.ChangeDirtyState(Models.DirtyState.HasPendingPullOrPush, !hasPendingPullOrPush);
                });
            }, token);
        }

        private void WarnAboutPasswordsInURL()
        {
            if (_isPasswordInURLWarned)
                return;

            var names = _remotes
                .FindAll(x => Models.Remote.HasPassword(x.URL) || Models.Remote.HasPassword(x.PushURL))
                .ConvertAll(x => x.Name);
            if (names.Count == 0)
                return;

            _isPasswordInURLWarned = true;
            SendNotification(App.Text("Remote.PasswordInURL", string.Join(", ", names)));
        }

        public void RefreshWorktrees()
        {
            Task.Run(async () =>
            {
                var worktrees = await new Commands.Worktree(FullPath).ReadAllAsync().ConfigureAwait(false);
                var cleaned = Worktree.Build(FullPath, worktrees);
                Dispatcher.UIThread.Post(() => Worktrees = cleaned);
            });
        }

        public void RefreshTags()
        {
            if (_cancellationRefreshTags is { IsCancellationRequested: false })
                _cancellationRefreshTags.Cancel();

            _cancellationRefreshTags = new CancellationTokenSource();
            var token = _cancellationRefreshTags.Token;

            Task.Run(async () =>
            {
                var tags = await new Commands.QueryTags(FullPath).GetResultAsync().ConfigureAwait(false);
                Dispatcher.UIThread.Post(() =>
                {
                    if (token.IsCancellationRequested)
                        return;

                    Tags = tags;
                    VisibleTags = BuildVisibleTags();
                    ValidateHistoryFilters(false);
                });
            }, token);
        }

        public void RefreshCommits()
        {
            if (_cancellationRefreshCommits is { IsCancellationRequested: false })
                _cancellationRefreshCommits.Cancel();

            _cancellationRefreshCommits = new CancellationTokenSource();
            var token = _cancellationRefreshCommits.Token;

            Task.Run(async () =>
            {
                await Dispatcher.UIThread.InvokeAsync(() => _histories.IsLoading = true);

                var builder = new StringBuilder();
                builder
                    .Append('-')
                    .Append(Preferences.Instance.MaxHistoryCommits)
                    .Append(' ');

                if (_uiStates.FocusOnCurrentBranch)
                {
                    var upstream = await new Commands.QueryUpstreamOfCurrentBranch(FullPath)
                        .GetResultAsync()
                        .ConfigureAwait(false);
                    builder.Append(_uiStates.BuildHistoryParams_FocusOnCurrentBranchMode(upstream));
                }
                else
                {
                    builder.Append(_uiStates.BuildHistoryParams_NormalMode(GitDir));
                }

                var query = new Commands.QueryCommits(FullPath, builder.ToString()).WithCancellation(token);
                var commits = await query.GetResultAsync().ConfigureAwait(false);

                if (token.IsCancellationRequested)
                    return;

                Commands.QueryCommits.PropagateMerged(commits);

                Dispatcher.UIThread.Post(() =>
                {
                    if (token.IsCancellationRequested)
                        return;

                    if (_histories != null)
                    {
                        _histories.IsLoading = false;

                        // Keeps the last known history on failure, instead of an empty or incomplete one.
                        if (query.Error.Length == 0 || _histories.Commits.Count == 0)
                        {
                            _histories.Commits = commits;
                            BisectState = _histories.UpdateBisectInfo();
                        }

                        if (query.Error.Length > 0 && !_histories.IsUnreadable)
                            SendNotification(App.Text("Histories.NotUpdated", query.Error), true);
                        _histories.IsUnreadable = query.Error.Length > 0;

                        if (!string.IsNullOrEmpty(_navigateToCommitDelayed))
                            ShowCommitInHistory(_navigateToCommitDelayed);
                    }

                    _navigateToCommitDelayed = string.Empty;
                });
            }, token);
        }

        public void RefreshSubmodules()
        {
            if (!MayHaveSubmodules())
            {
                if (_submodules.Count > 0)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        Submodules = [];
                        VisibleSubmodules = BuildVisibleSubmodules();
                    });
                }

                return;
            }

            Task.Run(async () =>
            {
                var submodules = await new Commands.QuerySubmodules(FullPath).GetResultAsync().ConfigureAwait(false);

                Dispatcher.UIThread.Post(() =>
                {
                    bool hasChanged = _submodules.Count != submodules.Count;
                    if (!hasChanged)
                    {
                        var old = new Dictionary<string, Models.Submodule>();
                        foreach (var module in _submodules)
                            old.Add(module.Path, module);

                        foreach (var module in submodules)
                        {
                            if (!old.TryGetValue(module.Path, out var exist))
                            {
                                hasChanged = true;
                                break;
                            }

                            hasChanged = !exist.SHA.Equals(module.SHA, StringComparison.Ordinal) ||
                                         !exist.Branch.Equals(module.Branch, StringComparison.Ordinal) ||
                                         !exist.URL.Equals(module.URL, StringComparison.Ordinal) ||
                                         exist.Status != module.Status;

                            if (hasChanged)
                                break;
                        }
                    }

                    if (hasChanged)
                    {
                        Submodules = submodules;
                        VisibleSubmodules = BuildVisibleSubmodules();
                    }
                });
            });
        }

        private void SetLocalChangesState(bool isKnown)
        {
            _isLocalChangesKnown = isKnown;
            IsLocalChangesUnreadable = !isKnown;
            OnPropertyChanged(nameof(IsClean));
        }

        public void RefreshWorkingCopyChanges()
        {
            if (IsBare)
                return;

            // Coalesce: if a query is in-flight, mark pending and let it re-run once done.
            if (Interlocked.CompareExchange(ref _isRefreshingWorkingCopyChanges, 1, 0) != 0)
            {
                Interlocked.Exchange(ref _pendingRefreshWorkingCopyChanges, 1);
                return;
            }

            _cancellationRefreshWorkingCopyChanges = new CancellationTokenSource();
            var token = _cancellationRefreshWorkingCopyChanges.Token;
            var noOptionalLocks = Interlocked.Add(ref _queryLocalChangesTimes, 1) > 1;

            Task.Run(async () =>
            {
                List<Models.Change> changes = null;
                var error = string.Empty;
                try
                {
                    var query = new Commands.QueryLocalChanges(FullPath, _uiStates.IncludeUntrackedInLocalChanges, noOptionalLocks)
                        .WithCancellation(token);
                    var result = await query.GetResultAsync().ConfigureAwait(false);

                    // Keeps the last known state on failure, instead of showing that there is nothing to commit.
                    if (string.IsNullOrEmpty(query.Error))
                    {
                        result.Sort((l, r) => Models.NumericSort.Compare(l.Path, r.Path));
                        changes = result;
                    }
                    else
                    {
                        error = query.Error;
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref _isRefreshingWorkingCopyChanges, 0);

                    // Single dispatcher post: apply result AND consume pending on UI thread.
                    // FIFO ordering guarantees this runs before any re-run's post.
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (!token.IsCancellationRequested &&
                            changes != null &&
                            Interlocked.CompareExchange(ref _pendingRefreshWorkingCopyChanges, 0, 0) == 0)
                        {
                            _workingCopy.SetData(changes);
                            SetLocalChangesState(true);
                            LocalChangesCount = changes.Count;
                            OnPropertyChanged(nameof(IsClean));
                            OnPropertyChanged(nameof(InProgressContext));
                            GetOwnerPage()?.ChangeDirtyState(Models.DirtyState.HasLocalChanges, changes.Count == 0);
                        }
                        else if (!token.IsCancellationRequested && error.Length > 0)
                        {
                            if (!_isLocalChangesUnreadable)
                                SendNotification(App.Text("WorkingCopy.StateNotUpdated", error), true);
                            SetLocalChangesState(false);
                        }

                        if (Interlocked.Exchange(ref _pendingRefreshWorkingCopyChanges, 0) != 0)
                            RefreshWorkingCopyChanges();
                    });
                }
            }, token);
        }

        public void RefreshStashes()
        {
            if (IsBare)
                return;

            if (_cancellationRefreshStashes is { IsCancellationRequested: false })
                _cancellationRefreshStashes.Cancel();

            _cancellationRefreshStashes = new CancellationTokenSource();
            var token = _cancellationRefreshStashes.Token;

            Task.Run(async () =>
            {
                var query = new Commands.QueryStashes(FullPath);
                var stashes = await query.GetResultAsync().ConfigureAwait(false);
                if (query.Error.Length > 0)
                {
                    // An empty list would look like the stashes were lost.
                    SendNotification(query.Error, true);
                    return;
                }

                Dispatcher.UIThread.Post(() =>
                {
                    if (token.IsCancellationRequested)
                        return;

                    // Changing the list updates the layout of the sidebar, which uses this count.
                    StashesCount = stashes.Count;

                    if (_stashesPage != null)
                        _stashesPage.Stashes = stashes;
                });
            }, token);
        }

        public void CreateNewBranch()
        {
            if (_currentBranch == null)
            {
                SendNotification("Git cannot create a branch before your first commit.", true);
                return;
            }

            if (CanCreatePopup())
            {
                var dialog = new CreateBranch(this);
                dialog.Target.Suggest(IsDashboardVisible ? GetSelectedCommitInHistory() : null);
                ShowPopup(dialog);
            }
        }

        public async Task CheckoutBranchAsync(Models.Branch branch)
        {
            if (branch.IsLocal)
            {
                var worktree = _worktrees.Find(x => x.IsAttachedTo(branch));
                if (worktree != null)
                {
                    OpenWorktree(worktree);
                    return;
                }
            }

            if (IsBare)
                return;

            if (!CanCreatePopup())
                return;

            if (branch.IsLocal)
            {
                if (_workingCopy is { CanSwitchBranchDirectly: true })
                    await ShowAndStartPopupAsync(new Checkout(this, branch));
                else
                    ShowPopup(new Checkout(this, branch));
            }
            else
            {
                foreach (var b in _branches)
                {
                    if (b.IsLocal &&
                        !string.IsNullOrEmpty(b.Upstream) &&
                        b.Upstream.Equals(branch.FullName, StringComparison.Ordinal) &&
                        b.Ahead.Count == 0)
                    {
                        if (b.Behind.Count > 0)
                            ShowPopup(new CheckoutAndFastForward(this, b, branch));
                        else if (!b.IsCurrent)
                            await CheckoutBranchAsync(b);

                        return;
                    }
                }

                CheckoutRemote(branch);
            }
        }

        public void CheckoutRemote(Models.Branch branch)
        {
            // There's no working copy to switch in a bare repository.
            if (CanCreatePopup())
                ShowPopup(IsBare ? new CreateBranch(this, branch) : new CheckoutRemoteBranch(this, branch));
        }

        public async Task CheckoutTagAsync(Models.Tag tag)
        {
            var c = await new Commands.QuerySingleCommit(FullPath, tag.SHA).GetResultAsync();
            if (c != null && _histories != null)
                await _histories.CheckoutBranchByCommitAsync(c);
        }

        public void DeleteBranch(Models.Branch branch)
        {
            if (CanCreatePopup())
                ShowPopup(new DeleteBranch(this, branch));
        }

        public void DeleteMultipleBranches(List<Models.Branch> branches)
        {
            if (CanCreatePopup())
                ShowPopup(new DeleteMultipleBranches(this, branches));
        }

        public void MergeMultipleBranches(List<Models.Branch> branches)
        {
            if (CanCreatePopup())
                ShowPopup(new MergeMultiple(this, branches));
        }

        public void CreateNewTag()
        {
            if (_currentBranch == null)
            {
                SendNotification("Git cannot create a tag before your first commit.", true);
                return;
            }

            if (CanCreatePopup())
            {
                var dialog = new CreateTag(this);
                dialog.Target.Suggest(IsDashboardVisible ? GetSelectedCommitInHistory() : null);
                ShowPopup(dialog);
            }
        }

        public void DeleteTag(Models.Tag tag)
        {
            if (CanCreatePopup())
                ShowPopup(new DeleteTag(this, tag));
        }

        public void AddRemote()
        {
            if (CanCreatePopup())
                ShowPopup(new AddRemote(this));
        }

        public void DeleteRemote(Models.Remote remote)
        {
            if (CanCreatePopup())
                ShowPopup(new DeleteRemote(this, remote));
        }

        public async Task ToggleAutoFetchOnRemoteAsync(Models.Remote remote)
        {
            var val = remote.DisableAutoFetch ? "false" : "true";
            var succ = await new Commands.Config(FullPath).SetAsync($"remote.{remote.Name.Quoted()}.disableautofetch", val);
            if (succ)
                remote.DisableAutoFetch = !remote.DisableAutoFetch;
        }

        public void AddSubmodule()
        {
            if (CanCreatePopup())
                ShowPopup(new AddSubmodule(this));
        }

        public void UpdateSubmodules()
        {
            if (CanCreatePopup())
                ShowPopup(new UpdateSubmodules(this, null));
        }

        public async Task AutoUpdateSubmodulesAsync(Models.ICommandLog log)
        {
            if (!MayHaveSubmodules())
                return;

            var submodules = await new Commands.QueryUpdatableSubmodules(FullPath, false).GetResultAsync();
            if (submodules.Count == 0)
                return;

            do
            {
                if (_settings.AskBeforeAutoUpdatingSubmodules)
                {
                    var builder = new StringBuilder();
                    builder.Append("\n\n");
                    foreach (var s in submodules)
                        builder.Append("- ").Append(s).Append('\n');
                    builder.Append("\n");

                    var msg = App.Text("Checkout.WarnUpdatingSubmodules", builder.ToString());
                    var shouldContinue = await App.AskConfirmAsync(msg, Models.ConfirmButtonType.YesNo);
                    if (!shouldContinue)
                        break;
                }

                await new Commands.Submodule(FullPath)
                    .Use(log)
                    .UpdateAsync(submodules, false, _settings.EnableRecursiveWhenAutoUpdatingSubmodules, false);
            } while (false);
        }

        public void OpenSubmodule(string submodule)
        {
            var selfPage = GetOwnerPage();
            if (selfPage == null)
                return;

            var fullpath = Path.GetFullPath(Path.Combine(FullPath, submodule));
            App.GetLauncher().OpenSubRepository(selfPage, fullpath);
        }

        public void AddWorktree()
        {
            if (CanCreatePopup())
                ShowPopup(new AddWorktree(this));
        }

        public async Task PruneWorktreesAsync()
        {
            if (CanCreatePopup())
                await ShowAndStartPopupAsync(new PruneWorktrees(this));
        }

        public void OpenWorktree(Worktree worktree)
        {
            if (worktree.IsCurrent)
                return;

            var normalizedPath = worktree.FullPath.Replace('\\', '/').TrimEnd('/');
            App.GetLauncher().OpenRepositoryInTab(normalizedPath, null);
        }

        public async Task LockWorktreeAsync(Worktree worktree)
        {
            using var lockWatcher = _watcher?.Lock();
            var log = CreateLog("Lock Worktree");
            var succ = await new Commands.Worktree(FullPath).Use(log).LockAsync(worktree.FullPath);
            if (succ)
                worktree.IsLocked = true;
            log.Complete();
        }

        public async Task UnlockWorktreeAsync(Worktree worktree)
        {
            using var lockWatcher = _watcher?.Lock();
            var log = CreateLog("Unlock Worktree");
            var succ = await new Commands.Worktree(FullPath).Use(log).UnlockAsync(worktree.FullPath);
            if (succ)
                worktree.IsLocked = false;
            log.Complete();
        }

        public List<AI.Service> GetPreferredOpenAIServices()
        {
            var services = Preferences.Instance.OpenAIServices;
            if (services == null || services.Count == 0)
                return [];

            if (services.Count == 1)
                return [services[0]];

            var preferred = _settings.PreferredOpenAIService;
            var all = new List<AI.Service>();
            foreach (var service in services)
            {
                if (service.Name.Equals(preferred, StringComparison.Ordinal))
                    return [service];

                all.Add(service);
            }

            return all;
        }

        public async Task<bool> SaveCommitAsPatchAsync(Models.Commit commit, string folder, int index = 0)
        {
            var ignoredChars = new HashSet<char> { '/', '\\', ':', ',', '*', '?', '\"', '<', '>', '|', '`', '$', '^', '%', '[', ']', '+', '-' };
            var builder = new StringBuilder();
            builder.Append(index.ToString("D4"));
            builder.Append('-');

            var chars = commit.Subject.ToCharArray();
            var len = 0;
            foreach (var c in chars)
            {
                if (!ignoredChars.Contains(c))
                {
                    if (c == ' ' || c == '\t')
                        builder.Append('-');
                    else
                        builder.Append(c);

                    len++;

                    if (len >= 48)
                        break;
                }
            }
            builder.Append(".patch");

            var saveTo = Path.Combine(folder, builder.ToString());
            var log = CreateLog("Save Commit as Patch");
            var succ = await new Commands.FormatPatch(FullPath, commit.SHA, saveTo).Use(log).ExecAsync();
            log.Complete();
            return succ;
        }

        private LauncherPage GetOwnerPage()
        {
            var launcher = App.GetLauncher();
            if (launcher == null)
                return null;

            foreach (var page in launcher.Pages)
            {
                if (page.Node.Id.Equals(FullPath))
                    return page;
            }

            return null;
        }

        private BranchTreeNode.Builder BuildBranchTree(List<Models.Branch> branches, List<Models.Remote> remotes, bool validateExpandedNodes = true)
        {
            var builder = new BranchTreeNode.Builder(_uiStates.LocalBranchSortMode, _uiStates.RemoteBranchSortMode);
            if (string.IsNullOrEmpty(_filter))
            {
                builder.SetExpandedNodes(_uiStates.ExpandedBranchNodesInSideBar);
                builder.Run(branches, remotes, false);

                if (validateExpandedNodes)
                {
                    foreach (var invalid in builder.InvalidExpandedNodes)
                        _uiStates.ExpandedBranchNodesInSideBar.Remove(invalid);
                }
            }
            else
            {
                var visibles = new List<Models.Branch>();
                foreach (var b in branches)
                {
                    if (b.FullName.Contains(_filter, StringComparison.OrdinalIgnoreCase))
                        visibles.Add(b);
                }

                builder.Run(visibles, remotes, true);
            }

            var filterMap = _uiStates.GetHistoryFiltersMap();
            UpdateBranchTreeFilterMode(builder.Locals, filterMap);
            UpdateBranchTreeFilterMode(builder.Remotes, filterMap);
            return builder;
        }

        private object BuildVisibleTags()
        {
            switch (_uiStates.TagSortMode)
            {
                case Models.TagSortMode.CreatorDate:
                    _tags.Sort((l, r) => r.CreatorDate.CompareTo(l.CreatorDate));
                    break;
                default:
                    _tags.Sort((l, r) => Models.NumericSort.Compare(l.Name, r.Name));
                    break;
            }

            var visible = new List<Models.Tag>();
            if (string.IsNullOrEmpty(_filter))
            {
                visible.AddRange(_tags);
            }
            else
            {
                foreach (var t in _tags)
                {
                    if (t.Name.Contains(_filter, StringComparison.OrdinalIgnoreCase))
                        visible.Add(t);
                }
            }

            var filterMap = _uiStates.GetHistoryFiltersMap();
            UpdateTagFilterMode(filterMap);

            if (_uiStates.ShowTagsAsTree)
            {
                var tree = TagCollectionAsTree.Build(visible, _visibleTags as TagCollectionAsTree);
                foreach (var node in tree.Tree)
                    node.UpdateFilterMode(filterMap);
                return tree;
            }
            else
            {
                var list = new TagCollectionAsList(visible);
                foreach (var item in list.TagItems)
                    item.FilterMode = filterMap.GetValueOrDefault(item.Tag.Name, Models.FilterMode.None);
                return list;
            }
        }

        private object BuildVisibleSubmodules()
        {
            var visible = new List<Models.Submodule>();
            if (string.IsNullOrEmpty(_filter))
            {
                visible.AddRange(_submodules);
            }
            else
            {
                foreach (var s in _submodules)
                {
                    if (s.Path.Contains(_filter, StringComparison.OrdinalIgnoreCase))
                        visible.Add(s);
                }
            }

            if (_uiStates.ShowSubmodulesAsTree)
                return SubmoduleCollectionAsTree.Build(visible, _visibleSubmodules as SubmoduleCollectionAsTree);
            else
                return new SubmoduleCollectionAsList() { Submodules = visible };
        }

        private void RefreshHistoryFilters(bool refresh)
        {
            HistoryFilterMode = _uiStates.GetHistoryFilterMode();
            if (!refresh)
                return;

            var map = _uiStates.GetHistoryFiltersMap();
            UpdateBranchTreeFilterMode(LocalBranchTrees, map);
            UpdateBranchTreeFilterMode(RemoteBranchTrees, map);
            UpdateTagFilterMode(map);
            RefreshCommits();
        }

        private void UpdateBranchTreeFilterMode(List<BranchTreeNode> nodes, Dictionary<string, Models.FilterMode> map)
        {
            foreach (var node in nodes)
            {
                node.FilterMode = map.GetValueOrDefault(node.Path, Models.FilterMode.None);

                if (!node.IsBranch)
                    UpdateBranchTreeFilterMode(node.Children, map);
            }
        }

        private void UpdateTagFilterMode(Dictionary<string, Models.FilterMode> map)
        {
            if (VisibleTags is TagCollectionAsTree tree)
            {
                foreach (var node in tree.Tree)
                    node.UpdateFilterMode(map);
            }
            else if (VisibleTags is TagCollectionAsList list)
            {
                foreach (var item in list.TagItems)
                    item.FilterMode = map.GetValueOrDefault(item.Tag.Name, Models.FilterMode.None);
            }
        }

        private void ResetBranchTreeFilterMode(List<BranchTreeNode> nodes)
        {
            foreach (var node in nodes)
            {
                node.FilterMode = Models.FilterMode.None;
                if (!node.IsBranch)
                    ResetBranchTreeFilterMode(node.Children);
            }
        }

        private void ResetTagFilterMode()
        {
            if (VisibleTags is TagCollectionAsTree tree)
            {
                var filters = new Dictionary<string, Models.FilterMode>();
                foreach (var node in tree.Tree)
                    node.UpdateFilterMode(filters);
            }
            else if (VisibleTags is TagCollectionAsList list)
            {
                foreach (var item in list.TagItems)
                    item.FilterMode = Models.FilterMode.None;
            }
        }

        private void ValidateHistoryFilters(bool forBranch)
        {
            if (_historyFilterMode == Models.FilterMode.None)
                return;

            var set = new HashSet<string>();

            if (forBranch)
            {
                foreach (var b in _branches)
                    set.Add(b.FullName);

                foreach (var f in _uiStates.HistoryFilters)
                {
                    if (f.Type is Models.FilterType.LocalBranch or Models.FilterType.RemoteBranch)
                        f.IsValid = set.Contains(f.Pattern);
                }
            }
            else
            {
                foreach (var t in _tags)
                    set.Add(t.Name);

                foreach (var f in _uiStates.HistoryFilters)
                {
                    if (f.Type is Models.FilterType.Tag)
                        f.IsValid = set.Contains(f.Pattern);
                }
            }
        }

        private BranchTreeNode FindBranchNode(List<BranchTreeNode> nodes, string path)
        {
            if (string.IsNullOrEmpty(path))
                return null;

            foreach (var node in nodes)
            {
                if (node.Path.Equals(path, StringComparison.Ordinal))
                    return node;

                if (path.StartsWith(node.Path, StringComparison.Ordinal))
                {
                    var founded = FindBranchNode(node.Children, path);
                    if (founded != null)
                        return founded;
                }
            }

            return null;
        }

        private void AutoFetchByTimer(object sender)
        {
            try
            {
                Dispatcher.UIThread.Invoke(AutoFetchOnUIThread);
            }
            catch
            {
                // Ignore exception.
            }
        }

        private async Task AutoFetchOnUIThread()
        {
            if (IsAutoFetching)
                return;

            CommandLog log = null;

            try
            {
                if (!Preferences.Instance.EnableAutoFetch || !CanCreatePopup())
                {
                    _lastFetchTime = DateTime.Now;
                    return;
                }

                var lockFile = Path.Combine(GitDir, "index.lock");
                if (File.Exists(lockFile))
                    return;

                var now = DateTime.Now;
                var desire = _lastFetchTime.AddMinutes(Preferences.Instance.AutoFetchInterval);
                if (desire > now)
                    return;

                var remotes = new List<Models.Remote>();
                foreach (var r in _remotes)
                {
                    if (!r.DisableAutoFetch)
                        remotes.Add(r);
                }

                if (remotes.Count == 0)
                    return;

                IsAutoFetching = true;
                log = CreateLog("Auto-Fetch");

                foreach (var remote in remotes)
                    await new Commands.Fetch(FullPath, remote) { AllowPrompt = false }.Use(log).ExecAsync();

                _lastFetchTime = DateTime.Now;
            }
            catch
            {
                // Ignore all exceptions.
            }

            IsAutoFetching = false;
            OnPropertyChanged(nameof(LastFetchDescription));
            log?.Complete();
        }

        /// <summary>
        ///     The only place with the name of the branch while the repository has no commits.
        /// </summary>
        private string ReadHeadFile()
        {
            try
            {
                return File.ReadAllText(Path.Combine(GitDir, "HEAD")).Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        private readonly string _gitCommonDir = null;
        private Models.RepositorySettings _settings = null;
        private Models.RepositoryUIStates _uiStates = null;
        private Models.FilterMode _historyFilterMode = Models.FilterMode.None;
        private bool _hasAllowedSignersFile = false;
        private ulong _queryLocalChangesTimes = 0;

        private Models.Watcher _watcher = null;
        private Histories _histories = null;
        private WorkingCopy _workingCopy = null;
        private StashesPage _stashesPage = null;
        private Board _board = null;
        private int _selectedViewIndex = 0;

        private int _localBranchesCount = 0;
        private int _localChangesCount = 0;
        private bool _isLocalChangesKnown = false;
        private bool _isLocalChangesUnreadable = false;
        private int _stashesCount = 0;

        private string _filter = string.Empty;
        private List<Models.Remote> _remotes = [];
        private List<Models.Branch> _branches = [];
        private Models.Branch _currentBranch = null;
        private string _upstreamConflictsDescription = string.Empty;
        private string _upstreamConflictsTip = string.Empty;
        private string _upstreamConflictsKey = string.Empty;
        private List<BranchTreeNode> _localBranchTrees = [];
        private List<BranchTreeNode> _pinnedBranchTrees = [];
        private bool _hasPinnedBranches = false;
        private List<BranchTreeNode> _remoteBranchTrees = [];
        private List<Worktree> _worktrees = [];
        private List<Models.Tag> _tags = [];
        private object _visibleTags = null;
        private List<Models.Submodule> _submodules = [];
        private object _visibleSubmodules = null;
        private string _navigateToCommitDelayed = string.Empty;

        private bool _isAutoFetching = false;
        private Timer _autoFetchTimer = null;
        private DateTime _lastFetchTime = DateTime.MinValue;

        private Models.BisectState _bisectState = Models.BisectState.None;
        private bool _isBisectCommandRunning = false;

        private CancellationTokenSource _cancellationRefreshBranches = null;
        private CancellationTokenSource _cancellationRefreshTags = null;
        private CancellationTokenSource _cancellationRefreshWorkingCopyChanges = null;
        private int _isRefreshingWorkingCopyChanges = 0;
        private int _pendingRefreshWorkingCopyChanges = 0;
        private bool _isPasswordInURLWarned = false;
        private CancellationTokenSource _cancellationRefreshCommits = null;
        private CancellationTokenSource _cancellationRefreshStashes = null;
    }
}
