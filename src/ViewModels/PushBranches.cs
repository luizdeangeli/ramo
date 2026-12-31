using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;

using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public class PushBranchItem : ObservableObject
    {
        public Models.Branch Local
        {
            get;
        }

        public List<string> Targets
        {
            get;
        }

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        public string Target
        {
            get => _target;
            set
            {
                var target = value?.Trim() ?? string.Empty;
                if (!target.Equals(_target, StringComparison.Ordinal))
                {
                    // Whoever listens to `Target` needs the right `Behind`.
                    _target = target;
                    Behind = GetKnownBehind();
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsTracking));
                    OnPropertyChanged(nameof(Track));
                    OnPropertyChanged(nameof(HasOtherName));
                    OnPropertyChanged(nameof(OtherNameTip));
                }
            }
        }

        /// <summary>
        ///     Commits of the remote branch that the local one doesn't have, as of the last fetch. Negative while it's not known.
        /// </summary>
        public int Behind
        {
            get => _behind;
            private set
            {
                if (SetProperty(ref _behind, value))
                    OnPropertyChanged(nameof(IsBehind));
            }
        }

        public bool IsBehind
        {
            get => _behind > 0;
        }

        /// <summary>
        ///     The remote branch or the tracked one doesn't have the name of the local branch.
        /// </summary>
        public bool HasOtherName
        {
            get => _target.Length > 0 && (!_target.Equals(Local.Name, StringComparison.Ordinal) || (_upstream != null && !IsTracking));
        }

        public string OtherNameTip
        {
            get
            {
                if (!HasOtherName)
                    return null;

                return _upstream != null && !IsTracking ?
                    App.Text("PushBranches.OtherUpstream", Local.Name, _upstream, _target) :
                    App.Text("PushBranches.OtherName", Local.Name, _target);
            }
        }

        /// <summary>
        ///     The local branch already tracks the selected remote branch, so there is nothing to change.
        /// </summary>
        public bool IsTracking
        {
            get => $"refs/remotes/{_remote}/{_target}".Equals(Local.Upstream, StringComparison.Ordinal);
        }

        public bool Track
        {
            get => _track || IsTracking;
            set => SetProperty(ref _track, value);
        }

        /// <param name="local">The local branch</param>
        /// <param name="remote">Name of the remote</param>
        /// <param name="remoteHeads">Name and head of the known branches of this remote</param>
        /// <param name="followUpstream">Use the tracked branch as default even if it has another name</param>
        public PushBranchItem(Models.Branch local, string remote, Dictionary<string, string> remoteHeads, bool followUpstream)
        {
            Local = local;
            _remote = remote;
            _remoteHeads = remoteHeads;

            var prefix = $"refs/remotes/{remote}/";
            if (local.Upstream != null && local.Upstream.StartsWith(prefix, StringComparison.Ordinal))
            {
                var upstream = local.Upstream.Substring(prefix.Length);
                if (remoteHeads.ContainsKey(upstream))
                    _upstream = upstream;
            }

            _target = followUpstream && _upstream != null ? _upstream : local.Name;
            _track = string.IsNullOrEmpty(local.Upstream);
            _behind = GetKnownBehind();

            // The most likely ones come first.
            Targets = [local.Name];
            if (_upstream != null && !Targets.Contains(_upstream))
                Targets.Add(_upstream);
            foreach (var name in remoteHeads.Keys)
            {
                if (!Targets.Contains(name))
                    Targets.Add(name);
            }
        }

        public async Task QueryBehindAsync(string repo)
        {
            if (_behind >= 0)
                return;

            var target = _target;
            var probe = new Models.Branch() { Head = Local.Head };
            await new Commands.QueryTrackStatus(repo).GetResultAsync(probe, new Models.Branch() { Head = _remoteHeads[target] });
            if (target.Equals(_target, StringComparison.Ordinal))
                Behind = probe.Behind.Count;
        }

        /// <param name="allowForce">
        ///     Overwrites the remote branch if it has other commits. Never applied to a branch that can be fast-forwarded.
        /// </param>
        public Models.PushTarget ToPushTarget(bool allowForce)
        {
            return new Models.PushTarget(Local.Name, _target)
            {
                Force = allowForce && IsBehind,
                ExpectedHead = _remoteHeads.GetValueOrDefault(_target),
            };
        }

        private int GetKnownBehind()
        {
            if (!_remoteHeads.TryGetValue(_target, out var head) || head.Equals(Local.Head, StringComparison.Ordinal))
                return 0;

            return IsTracking ? Local.Behind.Count : -1;
        }

        private readonly string _remote;
        private readonly Dictionary<string, string> _remoteHeads;
        private readonly string _upstream = null;
        private bool _isSelected = false;
        private string _target;
        private bool _track;
        private int _behind = 0;
    }

    public class PushBranches : Popup
    {
        public List<Models.Remote> Remotes
        {
            get => _repo.Remotes;
        }

        public Models.Remote SelectedRemote
        {
            get => _selectedRemote;
            set
            {
                if (value != null && SetProperty(ref _selectedRemote, value))
                {
                    OnPropertyChanged(nameof(RemoteURL));
                    RefreshItems(null);
                }
            }
        }

        public string RemoteURL
        {
            get => Models.Remote.HidePassword(string.IsNullOrEmpty(_selectedRemote.PushURL) ? _selectedRemote.URL : _selectedRemote.PushURL);
        }

        public List<PushBranchItem> Items
        {
            get => _items;
            private set => SetProperty(ref _items, value);
        }

        public bool IsAllSelected
        {
            get => _items.Count > 0 && _items.TrueForAll(x => x.IsSelected);
            set
            {
                _isSelectingAll = true;
                foreach (var item in _items)
                    item.IsSelected = value;
                _isSelectingAll = false;

                OnPropertyChanged();
                UpdateWarning();
            }
        }

        public bool IsCheckSubmodulesVisible
        {
            get => _repo.Submodules.Count > 0;
        }

        public bool CheckSubmodules
        {
            get;
            set;
        } = true;

        public bool PushAllTags
        {
            get => _repo.UIStates.PushAllTags;
            set => _repo.UIStates.PushAllTags = value;
        }

        public bool ForcePush
        {
            get => _forcePush;
            set
            {
                if (SetProperty(ref _forcePush, value))
                    UpdateWarning();
            }
        }

        public bool NoVerify
        {
            get;
            set;
        }

        /// <summary>What is going to happen with the selected branches that needs attention, one per line.</summary>
        public string Warning
        {
            get => _warning;
            private set => SetProperty(ref _warning, value);
        }

        /// <summary>The reason why nothing was pushed.</summary>
        public string Error
        {
            get => _error;
            private set => SetProperty(ref _error, value);
        }

        public PushBranches(Repository repo, Models.Remote remote, string currentTarget)
        {
            _repo = repo;
            _selectedRemote = remote;
            _followUpstream = new Commands.Config(repo.FullPath).Get("push.default") is "upstream" or "tracking";
            CanTerminate = true;
            RefreshItems(currentTarget);
        }

        /// <returns>The reason why these branches can't be pushed together, or null.</returns>
        public static string Validate(List<PushBranchItem> selected)
        {
            var used = new HashSet<string>();
            foreach (var item in selected)
            {
                if (item.Target.Length == 0)
                    return App.Text("PushBranches.NoTarget", item.Local.Name);

                if (!Models.RefName.IsValidBranchName(item.Target))
                    return App.Text("PushBranches.InvalidTarget", item.Target);

                if (!used.Add(item.Target))
                    return App.Text("PushBranches.DuplicatedTarget", item.Target);
            }

            return null;
        }

        public override bool Check()
        {
            var selected = _items.FindAll(x => x.IsSelected);
            Error = selected.Count == 0 && !PushAllTags ? App.Text("PushBranches.NoneSelected") : Validate(selected);
            return Error == null && base.Check();
        }

        public override bool CanStartDirectly()
        {
            return false;
        }

        public override string SureLabel => App.Text("Sync.Preview");

        public Func<Commands.SyncPreview, Task<bool>> ConfirmPreview { get; init; }

        public override async Task<bool> Sure()
        {
            var selected = _items.FindAll(x => x.IsSelected);
            var force = _forcePush;

            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = $"Push to {_selectedRemote.Name} ...";

            var log = _repo.CreateLog("Push");
            Use(log);

            _cancellation = new CancellationTokenSource();
            var token = _cancellation.Token;

            var previews = new List<Commands.SyncPreview>();
            var remote = _selectedRemote;
            var tags = PushAllTags;
            foreach (var item in selected)
            {
                var preview = new Commands.SyncPreview(_repo.FullPath, remote, item.Local.Name, item.Target, null, token);
                if (!await Views.SyncReview.AskAsync(_repo, preview, remote, force, tags, confirm: ConfirmPreview,
                    index: previews.Count + 1, total: selected.Count))
                {
                    log.Complete();
                    _cancellation = null;
                    return false;
                }
                previews.Add(preview);
            }

            // No branch is sent until the entire batch has been reviewed.
            foreach (var preview in previews)
            {
                if (previews.Count > 1 && !await preview.IsCurrentAsync())
                {
                    Error = App.Text("Sync.Changed");
                    log.Complete();
                    _cancellation = null;
                    return false;
                }
            }

            var push = new Commands.Push(
                _repo.FullPath,
                remote,
                previews.ConvertAll(x => x.Target(force && x.Behind > 0)),
                tags,
                IsCheckSubmodulesVisible && CheckSubmodules,
                false,
                NoVerify);
            var succ = await push.WithCancellation(token).Use(log).ExecAsync();

            // A lease was refused: there are new commits in the remote that the user didn't see when choosing to force the push.
            if (!succ && log.Content.Contains("(stale info)", StringComparison.Ordinal))
                Error = App.Text("PushBranches.RemoteChanged");

            if (!succ)
            {
                var targets = new Dictionary<string, string>();
                foreach (var preview in previews)
                    targets[preview.Destination] = preview.LocalTip;
                succ = await PushConfirmation.CheckAsync(_repo, remote, targets, tags, push, log);
            }

            // `git push -u` applies to every refspec. Set the upstream of the chosen branches here instead of running a second push,
            // which would ask for the credentials again.
            if (succ || !token.IsCancellationRequested)
            {
                foreach (var item in selected)
                {
                    if (item.Track && !item.IsTracking && (succ || await IsPushedAsync(item)))
                        await SetUpstreamAsync(item, log);
                }
            }

            log.Complete();

            _cancellation = null;
            return succ;
        }

        public override void Terminate()
        {
            // Just fire cancel event and UI will auto wait the `Sure` complete
            var _ = _cancellation?.CancelAsync();
        }

        /// <summary>
        ///     When some branches were rejected, git still updates the remote-tracking branches of the accepted ones.
        /// </summary>
        private async Task<bool> IsPushedAsync(PushBranchItem item)
        {
            var remote = await new Commands.QueryRevisionByRefName(_repo.FullPath, $"refs/remotes/{_selectedRemote.Name}/{item.Target}").GetResultAsync();
            var local = await new Commands.QueryRevisionByRefName(_repo.FullPath, $"refs/heads/{item.Local.Name}").GetResultAsync();
            return !string.IsNullOrEmpty(local) && local.Equals(remote, StringComparison.Ordinal);
        }

        private async Task SetUpstreamAsync(PushBranchItem item, CommandLog log)
        {
            var config = new Commands.Config(_repo.FullPath);
            config.Use(log);
            await config.SetAsync($"branch.{item.Local.Name}.remote", _selectedRemote.Name);
            await config.SetAsync($"branch.{item.Local.Name}.merge", $"refs/heads/{item.Target}");
        }

        private void RefreshItems(string currentTarget)
        {
            var remoteHeads = new Dictionary<string, string>();
            foreach (var branch in _repo.Branches)
            {
                if (!branch.IsLocal && _selectedRemote.Name.Equals(branch.Remote, StringComparison.Ordinal))
                    remoteHeads[branch.Name] = branch.Head;
            }

            var items = new List<PushBranchItem>();
            foreach (var branch in _repo.Branches)
            {
                if (!branch.IsLocal || branch.IsDetachedHead)
                    continue;

                var old = _items.Find(x => x.Local == branch);
                var item = new PushBranchItem(branch, _selectedRemote.Name, remoteHeads, _followUpstream)
                {
                    IsSelected = old?.IsSelected ?? branch.IsCurrent
                };

                if (branch.IsCurrent && !string.IsNullOrEmpty(currentTarget))
                    item.Target = currentTarget;

                item.PropertyChanged += OnItemPropertyChanged;

                if (branch.IsCurrent)
                    items.Insert(0, item);
                else
                    items.Add(item);
            }

            Items = items;
            OnPropertyChanged(nameof(IsAllSelected));
            UpdateWarning();
        }

        private void OnItemPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (_isSelectingAll)
                return;

            if (e.PropertyName == nameof(PushBranchItem.IsSelected))
                OnPropertyChanged(nameof(IsAllSelected));

            if (e.PropertyName is nameof(PushBranchItem.IsSelected) or nameof(PushBranchItem.Target))
                UpdateWarning();
        }

        private async void UpdateWarning()
        {
            var version = ++_warningVersion;
            Error = null;

            foreach (var item in _items)
            {
                if (item.IsSelected)
                    await item.QueryBehindAsync(_repo.FullPath);

                if (version != _warningVersion)
                    return;
            }

            var lines = new List<string>();
            foreach (var item in _items)
            {
                if (!item.IsSelected)
                    continue;

                if (item.IsBehind)
                    lines.Add(App.Text(_forcePush ? "PushBranches.Overwrite" : "PushBranches.Behind", item.Local.Name, item.Behind));
                if (item.HasOtherName)
                    lines.Add(item.OtherNameTip);
            }

            Warning = string.Join('\n', lines);
        }

        private readonly Repository _repo = null;
        private Models.Remote _selectedRemote = null;
        private readonly bool _followUpstream = false;
        private List<PushBranchItem> _items = [];
        private bool _isSelectingAll = false;
        private bool _forcePush = false;
        private string _warning = string.Empty;
        private string _error = null;
        private int _warningVersion = 0;
        private CancellationTokenSource _cancellation = null;
    }
}
