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
                if (SetProperty(ref _target, value))
                {
                    OnPropertyChanged(nameof(IsTracking));
                    OnPropertyChanged(nameof(Track));
                }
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

        public PushBranchItem(Models.Branch local, string remote, List<string> targets, string target)
        {
            Local = local;
            Targets = targets;
            _remote = remote;
            _target = target;
            _track = string.IsNullOrEmpty(local.Upstream);
        }

        private readonly string _remote;
        private bool _isSelected = false;
        private string _target;
        private bool _track;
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
                foreach (var item in _items)
                    item.IsSelected = value;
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
            get;
            set;
        }

        public bool NoVerify
        {
            get;
            set;
        }

        public PushBranches(Repository repo, Models.Remote remote, string currentTarget)
        {
            _repo = repo;
            _selectedRemote = remote;
            CanTerminate = true;
            RefreshItems(currentTarget);
        }

        public override bool CanStartDirectly()
        {
            return false;
        }

        public override async Task<bool> Sure()
        {
            var selected = _items.FindAll(x => x.IsSelected && !string.IsNullOrEmpty(x.Target));
            if (selected.Count == 0 && !PushAllTags)
            {
                _repo.SendNotification(App.Text("PushBranches.NoneSelected"), true);
                return false;
            }

            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = $"Push to {_selectedRemote.Name} ...";

            var log = _repo.CreateLog("Push");
            Use(log);

            _cancellation = new CancellationTokenSource();
            var token = _cancellation.Token;

            var refspecs = selected.ConvertAll(x => $"refs/heads/{x.Local.Name}:refs/heads/{x.Target}");
            var succ = await new Commands.Push(
                _repo.FullPath,
                _selectedRemote,
                refspecs,
                PushAllTags,
                IsCheckSubmodulesVisible && CheckSubmodules,
                ForcePush,
                NoVerify).WithCancellation(token).Use(log).ExecAsync();

            // `git push -u` applies to every refspec. Set the upstream of the chosen branches here instead of running a second push,
            // which would ask for the credentials again.
            if (!token.IsCancellationRequested)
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
            var remoteNames = new List<string>();
            foreach (var branch in _repo.Branches)
            {
                if (!branch.IsLocal && _selectedRemote.Name.Equals(branch.Remote, StringComparison.Ordinal))
                    remoteNames.Add(branch.Name);
            }

            var prefix = $"refs/remotes/{_selectedRemote.Name}/";
            var items = new List<PushBranchItem>();
            foreach (var branch in _repo.Branches)
            {
                if (!branch.IsLocal || branch.IsDetachedHead)
                    continue;

                var target = branch.Name;
                if (branch.IsCurrent && !string.IsNullOrEmpty(currentTarget))
                {
                    target = currentTarget;
                }
                else if (branch.Upstream is { } upstream && upstream.StartsWith(prefix, StringComparison.Ordinal))
                {
                    var name = upstream.Substring(prefix.Length);
                    if (remoteNames.Contains(name))
                        target = name;
                }

                var targets = new List<string>(remoteNames);
                if (!targets.Contains(branch.Name))
                    targets.Insert(0, branch.Name);
                if (!targets.Contains(target))
                    targets.Insert(0, target);

                var old = _items.Find(x => x.Local == branch);
                var item = new PushBranchItem(branch, _selectedRemote.Name, targets, target)
                {
                    IsSelected = old?.IsSelected ?? branch.IsCurrent
                };
                item.PropertyChanged += OnItemPropertyChanged;

                if (branch.IsCurrent)
                    items.Insert(0, item);
                else
                    items.Add(item);
            }

            Items = items;
            OnPropertyChanged(nameof(IsAllSelected));
        }

        private void OnItemPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(PushBranchItem.IsSelected))
                OnPropertyChanged(nameof(IsAllSelected));
        }

        private readonly Repository _repo = null;
        private Models.Remote _selectedRemote = null;
        private List<PushBranchItem> _items = [];
        private CancellationTokenSource _cancellation = null;
    }
}
