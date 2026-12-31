using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class StashChanges : Popup
    {
        public string Message
        {
            get => _message;
            set => SetProperty(ref _message, value);
        }

        public Repository Repository => _repo;
        public List<Models.Change> SelectedChanges => _changes;

        public bool HasSelectedFiles
        {
            get => _changes != null;
        }

        public bool IncludeUntracked
        {
            get => _repo.UIStates.IncludeUntrackedWhenStash;
            set => _repo.UIStates.IncludeUntrackedWhenStash = value;
        }

        public bool OnlyStaged
        {
            get => _repo.UIStates.OnlyStagedWhenStash;
            set
            {
                if (_repo.UIStates.OnlyStagedWhenStash != value)
                {
                    _repo.UIStates.OnlyStagedWhenStash = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool KeepStaged
        {
            get => _repo.UIStates.ChangesAfterStashing == (int)DealWithChangesAfterStashing.KeepIndex;
            set => SetChangesAfterStashing(DealWithChangesAfterStashing.KeepIndex, value);
        }

        public bool KeepAll
        {
            get => _repo.UIStates.ChangesAfterStashing == (int)DealWithChangesAfterStashing.KeepAll;
            set => SetChangesAfterStashing(DealWithChangesAfterStashing.KeepAll, value);
        }

        public StashChanges(Repository repo, List<Models.Change> selectedChanges)
        {
            _repo = repo;
            _changes = selectedChanges;
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = "Stash changes ...";

            var log = _repo.CreateLog("Stash Local Changes");
            Use(log);

            var mode = (DealWithChangesAfterStashing)_repo.UIStates.ChangesAfterStashing;
            var keepIndex = mode == DealWithChangesAfterStashing.KeepIndex;
            List<Models.Stash> before = null;
            if (mode == DealWithChangesAfterStashing.KeepAll)
            {
                var stashes = new Commands.QueryStashes(_repo.FullPath);
                before = await stashes.GetResultAsync();
                if (stashes.Error.Length > 0)
                {
                    log.Complete();
                    _repo.SendNotification(stashes.Error, true);
                    return false;
                }
            }

            bool succ;

            if (_changes == null)
            {
                if (OnlyStaged)
                {
                    if (Native.OS.GitVersion >= Models.GitVersions.STASH_PUSH_ONLY_STAGED)
                    {
                        succ = await new Commands.Stash(_repo.FullPath)
                            .Use(log)
                            .PushOnlyStagedAsync(Message, keepIndex);
                    }
                    else
                    {
                        var query = new Commands.QueryLocalChanges(_repo.FullPath, false).Use(log);
                        var all = await query.GetResultAsync();
                        if (!string.IsNullOrEmpty(query.Error))
                        {
                            log.Complete();
                            _repo.SendNotification(query.Error, true);
                            return false;
                        }

                        var staged = new List<Models.Change>();
                        foreach (var c in all)
                        {
                            if (c.Index != Models.ChangeState.None && c.Index != Models.ChangeState.Untracked)
                                staged.Add(c);
                        }

                        succ = await StashWithChangesAsync(staged, keepIndex, log);
                    }
                }
                else
                {
                    succ = await new Commands.Stash(_repo.FullPath)
                        .Use(log)
                        .PushAsync(Message, IncludeUntracked, keepIndex);
                }
            }
            else
            {
                succ = await StashWithChangesAsync(_changes, keepIndex, log);
            }

            if (before != null && succ)
                succ = await ApplyNewAsync(before, log);

            log.Complete();
            _repo.MarkWorkingCopyDirtyManually();
            _repo.MarkStashesDirtyManually();
            return succ;
        }

        /// <summary>
        ///     Applies what has just been stashed. When another stash was created at the same time, it's not possible to know which
        ///     one is it.
        /// </summary>
        private async Task<bool> ApplyNewAsync(List<Models.Stash> before, CommandLog log)
        {
            var query = new Commands.QueryStashes(_repo.FullPath);
            var created = await query.GetResultAsync();
            if (query.Error.Length > 0)
            {
                _repo.SendNotification(App.Text("StashChanges.NotBroughtBack", query.Error), true);
                return true;
            }

            created.RemoveAll(x => before.Exists(y => y.SHA.Equals(x.SHA, StringComparison.Ordinal)));
            if (created.Count > _pushed)
            {
                _repo.SendNotification(App.Text("AutoStash.Kept", created[^1].Subject), true);
                return true;
            }

            for (var i = created.Count - 1; i >= 0; i--)
            {
                if (!await new Commands.Stash(_repo.FullPath).Use(log).ApplyAsync(created[i].SHA, true))
                    return false;
            }

            return true;
        }

        private void SetChangesAfterStashing(DealWithChangesAfterStashing mode, bool enabled)
        {
            var value = (int)(enabled ? mode : DealWithChangesAfterStashing.Discard);
            if (!enabled && _repo.UIStates.ChangesAfterStashing != (int)mode)
                return;

            _repo.UIStates.ChangesAfterStashing = value;
            OnPropertyChanged(nameof(KeepStaged));
            OnPropertyChanged(nameof(KeepAll));
        }

        private async Task<bool> StashWithChangesAsync(List<Models.Change> changes, bool keepIndex, CommandLog log)
        {
            if (changes.Count == 0)
                return true;

            var succ = false;
            if (Native.OS.GitVersion >= Models.GitVersions.STASH_PUSH_WITH_PATHSPECFILE)
            {
                succ = await Commands.PathspecFile.UseAsync(
                    changes.ConvertAll(x => x.Path),
                    file => new Commands.Stash(_repo.FullPath).Use(log).PushAsync(Message, file, keepIndex)).ConfigureAwait(false);
            }
            else
            {
                for (int i = 0; i < changes.Count; i += 32)
                {
                    var count = Math.Min(32, changes.Count - i);
                    var step = changes.GetRange(i, count);
                    succ = await new Commands.Stash(_repo.FullPath)
                        .Use(log)
                        .PushAsync(Message, step, keepIndex)
                        .ConfigureAwait(false);
                    if (!succ)
                        break;

                    _pushed = i / 32 + 1;
                }
            }

            return succ;
        }

        private enum DealWithChangesAfterStashing
        {
            Discard = 0,
            KeepIndex,
            KeepAll,
        }

        private readonly Repository _repo = null;
        private readonly List<Models.Change> _changes = null;
        private string _message = null;
        private int _pushed = 1;
    }
}
