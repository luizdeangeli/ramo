using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public class RepositoryNodeMinimalInfo
    {
        public string FriendlyName { get; set; } = string.Empty;
        public int Bookmark { get; set; } = 0;
    }

    public class RepositoryNode : ObservableObject
    {
        public string Id
        {
            get => _id;
            set
            {
                var normalized = value.Replace('\\', '/').TrimEnd('/');
                SetProperty(ref _id, normalized);
            }
        }

        public string Name
        {
            get => _name;
            set => SetProperty(ref _name, value);
        }

        public int Bookmark
        {
            get => _bookmark;
            set => SetProperty(ref _bookmark, value);
        }

        public bool IsRepository
        {
            get => _isRepository;
            set => SetProperty(ref _isRepository, value);
        }

        public bool IsExpanded
        {
            get => _isExpanded;
            set => SetProperty(ref _isExpanded, value);
        }

        [JsonIgnore]
        public bool IsVisible
        {
            get => _isVisible;
            set => SetProperty(ref _isVisible, value);
        }

        [JsonIgnore]
        public bool IsInvalid
        {
            get => _isRepository && !Directory.Exists(_id);
        }

        [JsonIgnore]
        public bool IsUnmanaged
        {
            get;
            set;
        } = false;

        [JsonIgnore]
        public bool HasSubGroups
        {
            get => _hasSubGroups;
            set => SetProperty(ref _hasSubGroups, value);
        }

        [JsonIgnore]
        public int Depth
        {
            get;
            set;
        } = 0;

        [JsonIgnore]
        public bool IsFavorite
        {
            get => _isFavorite;
            set => SetProperty(ref _isFavorite, value);
        }

        [JsonIgnore]
        public bool IsStale
        {
            get => _isStale;
            private set
            {
                if (SetProperty(ref _isStale, value))
                    NotifyStatus();
            }
        }

        [JsonIgnore]
        public bool FetchFailed
        {
            get => _fetchFailed;
            private set
            {
                if (SetProperty(ref _fetchFailed, value))
                    OnPropertyChanged(nameof(SyncLabel));
            }
        }

        [JsonIgnore]
        public double BranchOpacity => IsStale ? 0.5 : 1.0;

        [JsonIgnore]
        public string BranchLabel => Status == null ? "—" : Status.IsBare ? "bare" :
            Status.IsDetached ? App.Text("StatusBar.Detached", Status.CurrentBranch) : Status.CurrentBranch;

        [JsonIgnore]
        public string ChangesLabel => IsStale ? App.Text("Panel.Unreadable") :
            Status == null || Status.IsBare ? "—" :
            Status.Conflicts > 0 ? App.Text("Panel.Conflicts", Status.Conflicts) :
            Status.HasLocalChanges ? Status.LocalChanges.ToString() : App.Text("Panel.Clean");

        [JsonIgnore]
        public string SyncLabel => FetchFailed ? App.Text("Panel.FetchFailed") :
            Status == null || Status.IsDetached || Status.IsBare || IsStale ? "—" :
            string.IsNullOrEmpty(Status.Upstream) ? App.Text("Panel.NoUpstream") :
            !Status.HasTrackingCounts ? App.Text("Panel.Gone") : $"↑ {Status.Ahead}   ↓ {Status.Behind}";

        public Models.PanelDiagnosis Diagnose(bool gitConfigured) =>
            new(gitConfigured, Directory.Exists(Id), IsStale ? null : Status, FetchFailed, _authentication);

        public bool Matches(string search) =>
            Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            Id.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            Status?.CurrentBranch.Contains(search, StringComparison.OrdinalIgnoreCase) == true;

        private void NotifyStatus()
        {
            OnPropertyChanged(nameof(BranchOpacity));
            OnPropertyChanged(nameof(BranchLabel));
            OnPropertyChanged(nameof(ChangesLabel));
            OnPropertyChanged(nameof(SyncLabel));
            OnPropertyChanged(nameof(IsInvalid));
        }

        [JsonIgnore]
        public Models.RepositoryStatus Status
        {
            get => _status;
            set
            {
                if (SetProperty(ref _status, value))
                    NotifyStatus();
            }
        }

        public List<RepositoryNode> SubNodes
        {
            get;
            set;
        } = [];

        public void Open()
        {
            if (!_isRepository)
            {
                foreach (var subNode in SubNodes)
                    subNode.Open();
            }
            else if (Directory.Exists(_id))
            {
                App.GetLauncher().OpenRepositoryInTab(this, null);
            }
        }

        public void Edit()
        {
            var activePage = App.GetLauncher().ActivePage;
            if (activePage != null && activePage.CanCreatePopup())
                activePage.Popup = new EditRepositoryNode(this);
        }

        public void AddSubFolder()
        {
            var activePage = App.GetLauncher().ActivePage;
            if (activePage != null && activePage.CanCreatePopup())
                activePage.Popup = new CreateGroup(this);
        }

        public void Move()
        {
            var activePage = App.GetLauncher().ActivePage;
            if (activePage != null && activePage.CanCreatePopup())
                activePage.Popup = new MoveRepositoryNode(this);
        }

        public void OpenInFileManager()
        {
            if (_isRepository && Directory.Exists(_id))
                Native.OS.OpenInFileManager(_id);
        }

        public void OpenTerminal()
        {
            if (_isRepository && Directory.Exists(_id))
                Native.OS.OpenTerminal(_id);
        }

        public void Delete()
        {
            var activePage = App.GetLauncher().ActivePage;
            if (activePage != null && activePage.CanCreatePopup())
                activePage.Popup = new DeleteRepositoryNode(this);
        }

        public Task UpdateStatusAsync(bool force, CancellationToken? token)
        {
            return PanelRefresh.RunAsync([this], force, token ?? CancellationToken.None);
        }

        internal async Task RefreshAsync(bool force, CancellationToken token, bool fetch)
        {
            if (!force && (DateTime.UtcNow - _lastUpdateStatus).TotalSeconds < 10)
                return;

            var path = Id;
            if (!_active.TryAdd(path, 0))
                return;

            var acquired = false;
            try
            {
                await _slots.WaitAsync(token);
                acquired = true;
                if (fetch && Path.Exists(Path.Combine(path, ".git")))
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromSeconds(30));
                    try
                    {
                        var remotes = await new Commands.QueryRemotes(path).GetResultAsync(timeout.Token);
                        var failed = false;
                        var authentication = false;
                        foreach (var remote in remotes)
                        {
                            timeout.Token.ThrowIfCancellationRequested();
                            if (remote.DisableAutoFetch)
                                continue;

                            var refspec = $"+refs/heads/*:refs/remotes/{remote.Name}/*";
                            var command = new Commands.Fetch(path, remote)
                            {
                                AllowPrompt = false,
                                CancellationToken = timeout.Token,
                                Args = $"fetch --no-write-fetch-head --no-recurse-submodules --no-tags --refmap= -- {remote.Name.Quoted()} {refspec.Quoted()}",
                            };
                            if (!await command.ExecAsync())
                            {
                                failed = true;
                                authentication |= Models.PanelDiagnosis.NeedsAuthentication(command.Error);
                            }
                        }
                        if (!token.IsCancellationRequested)
                        {
                            _authentication = authentication;
                            FetchFailed = failed;
                        }
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested)
                    {
                        _authentication = false;
                        FetchFailed = true;
                    }
                }

                token.ThrowIfCancellationRequested();
                var result = await new Commands.QueryRepositoryStatus(path) { CancellationToken = token }.GetResultAsync();
                if (path != Id || token.IsCancellationRequested)
                    return;

                _lastUpdateStatus = DateTime.UtcNow;
                IsStale = result == null;
                if (result != null)
                    Status = result;
                OnPropertyChanged(nameof(IsInvalid));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Keep the last completed reading.
            }
            finally
            {
                if (acquired)
                    _slots.Release();
                _active.TryRemove(path, out _);
            }
        }

        private static readonly SemaphoreSlim _slots = new(3);
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _active = new();

        public void LoadMinimalInfo(string gitDir)
        {
            var savedTo = Path.Combine(gitDir, "sourcegit.node");
            if (!File.Exists(savedTo))
                return;

            try
            {
                var minimalInfo = JsonSerializer.Deserialize(File.ReadAllText(savedTo), JsonCodeGen.Default.RepositoryNodeMinimalInfo);
                if (!string.IsNullOrEmpty(minimalInfo.FriendlyName))
                    Name = minimalInfo.FriendlyName;
                Bookmark = minimalInfo.Bookmark;
            }
            catch
            {
                // Ignore any error and just use default values.
            }
        }

        public void SaveMinimalInfo(string gitDir)
        {
            if (!Directory.Exists(gitDir))
                return;

            var savedTo = Path.Combine(gitDir, "sourcegit.node");
            var minimalInfo = new RepositoryNodeMinimalInfo
            {
                FriendlyName = Name,
                Bookmark = Bookmark
            };

            try
            {
                File.WriteAllText(savedTo, JsonSerializer.Serialize(minimalInfo, JsonCodeGen.Default.RepositoryNodeMinimalInfo));
            }
            catch
            {
                // Ignore any error (e.g. the repository directory was removed while the tab was open).
            }
        }

        private bool _isFavorite;
        private bool _isStale;
        private bool _authentication;
        private bool _fetchFailed;
        private string _id = string.Empty;
        private string _name = string.Empty;
        private bool _isRepository = false;
        private int _bookmark = 0;
        private bool _isExpanded = false;
        private bool _isVisible = true;
        private bool _hasSubGroups = false;
        private Models.RepositoryStatus _status = null;
        private DateTime _lastUpdateStatus = DateTime.UnixEpoch.ToLocalTime();
    }
}
