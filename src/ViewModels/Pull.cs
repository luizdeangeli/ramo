using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class Pull : Popup
    {
        public List<Models.Remote> Remotes => _repo.Remotes;
        public Models.Branch Current { get; }
        public Models.MergeOptions Options { get; }

        public override string SureLabel => App.Text("Sync.Preview");

        public string RemoteURL => Models.Remote.HidePassword(_selectedRemote?.URL) ?? string.Empty;

        public bool IsRefreshing
        {
            get => _isRefreshing;
            private set => SetProperty(ref _isRefreshing, value);
        }

        public bool HasSpecifiedRemoteBranch
        {
            get;
            private set;
        }

        public Models.Remote SelectedRemote
        {
            get => _selectedRemote;
            set
            {
                if (value != null && SetProperty(ref _selectedRemote, value))
                    PostRemoteSelected(_repo.Branches);
            }
        }

        public List<Models.Branch> RemoteBranches
        {
            get => _remoteBranches;
            private set => SetProperty(ref _remoteBranches, value);
        }

        [Required(ErrorMessage = "Remote branch to pull is required!!!")]
        public Models.Branch SelectedBranch
        {
            get => _selectedBranch;
            set => SetProperty(ref _selectedBranch, value, true);
        }

        public bool HasLocalChanges
        {
            get => _repo.MayHaveLocalChanges;
        }

        public Models.DealWithLocalChanges DealWithLocalChanges
        {
            get;
            set;
        }

        public Pull(Repository repo, Models.Branch specifiedRemoteBranch)
        {
            _repo = repo;
            Current = repo.CurrentBranch;
            CanTerminate = true;

            var config = new Commands.Config(repo.FullPath);
            var fastForward = config.Get("pull.ff");
            if (string.IsNullOrEmpty(fastForward))
                fastForward = config.Get("merge.ff");
            Options = new Models.MergeOptions() { Rebase = repo.UIStates.PreferRebaseInsteadOfMerge }.WithFastForwardConfig(fastForward);

            _discard = new SafeDiscard(repo);
            DealWithLocalChanges = Preferences.Instance.UseStashAndReapplyByDefault ?
                Models.DealWithLocalChanges.StashAndReapply :
                Models.DealWithLocalChanges.DoNothing;

            if (specifiedRemoteBranch != null)
            {
                _selectedRemote = repo.Remotes.Find(x => x.Name == specifiedRemoteBranch.Remote);
                _selectedBranch = specifiedRemoteBranch;

                var branches = new List<Models.Branch>();
                foreach (var branch in _repo.Branches)
                {
                    if (branch.Remote == specifiedRemoteBranch.Remote)
                        branches.Add(branch);
                }

                _remoteBranches = branches;
                HasSpecifiedRemoteBranch = true;
            }
            else
            {
                Models.Remote autoSelectedRemote = null;
                if (!string.IsNullOrEmpty(Current.Upstream))
                {
                    var remoteNameEndIdx = Current.Upstream.IndexOf('/', 13);
                    if (remoteNameEndIdx > 0)
                    {
                        var remoteName = Current.Upstream.Substring(13, remoteNameEndIdx - 13);
                        autoSelectedRemote = _repo.Remotes.Find(x => x.Name == remoteName);
                    }
                }

                if (autoSelectedRemote == null)
                {
                    Models.Remote remote = null;
                    if (!string.IsNullOrEmpty(_repo.Settings.DefaultRemote))
                        remote = _repo.Remotes.Find(x => x.Name == _repo.Settings.DefaultRemote);
                    _selectedRemote = remote ?? _repo.Remotes[0];
                }
                else
                {
                    _selectedRemote = autoSelectedRemote;
                }

                PostRemoteSelected(_repo.Branches);
                HasSpecifiedRemoteBranch = false;
            }
        }

        /// <summary>Asks the remote for its branches, so that the new ones can be selected.</summary>
        public async Task RefreshRemoteBranchesAsync()
        {
            if (_isRefreshing || _selectedRemote == null)
                return;

            IsRefreshing = true;

            var remote = _selectedRemote;
            var log = _repo.CreateLog("Fetch");
            await new Commands.Fetch(_repo.FullPath, remote, new Models.FetchOptions()).Use(log).ExecAsync();
            log.Complete();

            var branches = await new Commands.QueryBranches(_repo.FullPath).GetResultAsync();
            if (remote == _selectedRemote)
                PostRemoteSelected(branches);

            _repo.MarkFetched();
            _repo.MarkBranchesDirtyManually();
            IsRefreshing = false;
        }

        public Func<Commands.SyncPreview, Task<bool>> ConfirmPreview { get; init; }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            _repo.UIStates.PreferRebaseInsteadOfMerge = Options.Rebase;

            var log = _repo.CreateLog("Pull");
            Use(log);

            _cancellation = new CancellationTokenSource();
            var token = _cancellation.Token;

            var preview = new Commands.SyncPreview(_repo.FullPath, _selectedRemote, Current.Name, _selectedBranch.Name, Options, token);
            if (!await Views.SyncReview.AskAsync(_repo, preview, _selectedRemote, options: Options, changes: DealWithLocalChanges, confirm: ConfirmPreview) ||
                token.IsCancellationRequested)
            {
                log.Complete();
                _cancellation = null;
                return false;
            }

            if (preview.Behind == 0)
            {
                log.Complete();
                _cancellation = null;
                return true;
            }

            var status = await new Commands.CountLocalChanges(_repo.FullPath, false).GetStatusAsync();
            if (status == null || token.IsCancellationRequested)
            {
                if (status == null)
                    _repo.SendNotification(App.Text("Sync.Error"), true);
                log.Complete();
                _cancellation = null;
                return false;
            }

            Commands.AutoStash stash = null;
            if (status.Length > 0)
            {
                if (DealWithLocalChanges == Models.DealWithLocalChanges.DoNothing)
                {
                    // Do nothing, just let the pull command fail and show the error to user
                }
                else if (DealWithLocalChanges == Models.DealWithLocalChanges.StashAndReapply)
                {
                    stash = await Commands.AutoStash.CreateAsync(_repo.FullPath, "PULL_AUTO_STASH", log);
                    if (stash == null)
                    {
                        log.Complete();
                        _repo.MarkWorkingCopyDirtyManually();
                        _cancellation = null;
                        return false;
                    }
                }
                else
                {
                    if (!await _discard.RunAsync(log))
                    {
                        log.Complete();
                        _repo.MarkWorkingCopyDirtyManually();
                        _cancellation = null;
                        return false;
                    }
                }
            }

            bool rs = false;
            var leftovers = await Commands.PullLeftovers.CaptureAsync(_repo.FullPath);
            if (!token.IsCancellationRequested)
            {
                if (await preview.IsCurrentAsync())
                {
                    var command = preview.Integration().WithCancellation(token).Use(log);
                    rs = Options.Rebase ?
                        await _repo.Journal.RunAsync(Models.OperationKind.Rebase, command, command.ExecAsync) :
                        await command.ExecAsync();
                }
                else if (!token.IsCancellationRequested)
                {
                    _repo.SendNotification(App.Text("Sync.Changed"), true);
                }

                if (rs)
                    await _repo.AutoUpdateSubmodulesAsync(log);
            }

            // An unfinished merge or rebase has its own buttons to abort it, which clean up the files.
            if (!rs && token.IsCancellationRequested && !_repo.IsMergeOrRebaseInProgress())
            {
                var files = await leftovers.FindAsync();
                if (files.Count > 0)
                    _repo.SendNotification(App.Text("Pull.Leftovers", files.Count, SummarizeFiles(files)), true);
            }

            if (stash != null && !await stash.RestoreAsync(rs))
                _repo.MarkStashesDirtyManually();

            log.Complete();

            if (_repo.SelectedViewIndex == 0)
            {
                var head = await new Commands.QueryRevisionByRefName(_repo.FullPath, "HEAD").GetResultAsync();
                _repo.NavigateToCommit(head, true);
            }

            _cancellation = null;
            return rs;
        }

        public override void Terminate()
        {
            // Just fire cancel event and UI will auto wait the `Sure` complete
            var _ = _cancellation?.CancelAsync();
        }

        private static string SummarizeFiles(List<string> files)
        {
            var shown = files.Count > MAX_FILES ? files.GetRange(0, MAX_FILES) : files;
            var text = string.Join('\n', shown);
            return files.Count > MAX_FILES ? $"{text}\n…" : text;
        }

        private void PostRemoteSelected(List<Models.Branch> all)
        {
            OnPropertyChanged(nameof(RemoteURL));

            var remoteName = _selectedRemote.Name;
            var branches = new List<Models.Branch>();
            foreach (var branch in all)
            {
                if (!branch.IsLocal && branch.Remote.Equals(remoteName, StringComparison.Ordinal))
                    branches.Add(branch);
            }

            // Keep the selected branch when the list is refreshed.
            var last = _selectedBranch;
            Models.Branch selected = null;
            if (last != null)
                selected = branches.Find(x => x.FullName.Equals(last.FullName, StringComparison.Ordinal));

            if (selected == null && !string.IsNullOrEmpty(Current.Upstream))
                selected = branches.Find(x => x.FullName.Equals(Current.Upstream, StringComparison.Ordinal));

            if (selected == null)
                selected = branches.Find(x => x.Name.Equals(Current.Name, StringComparison.Ordinal));

            RemoteBranches = branches;
            SelectedBranch = selected;
        }

        private const int MAX_FILES = 10;

        private readonly Repository _repo = null;
        private readonly SafeDiscard _discard = null;
        private Models.Remote _selectedRemote = null;
        private List<Models.Branch> _remoteBranches = null;
        private Models.Branch _selectedBranch = null;
        private CancellationTokenSource _cancellation = null;
        private bool _isRefreshing = false;
    }
}
