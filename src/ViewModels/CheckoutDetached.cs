using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class CheckoutDetached : Popup
    {
        public object Target
        {
            get;
        }

        public bool HasLocalChanges
        {
            get => _repo.LocalChangesCount > 0;
        }

        public Models.DealWithLocalChanges DealWithLocalChanges
        {
            get;
            set;
        }

        public CheckoutDetached(Repository repo, Models.Commit commit)
        {
            _repo = repo;
            _revision = commit.SHA;

            Target = commit;
            _discard = new SafeDiscard(repo);
            DealWithLocalChanges = Preferences.Instance.UseStashAndReapplyByDefault ?
                Models.DealWithLocalChanges.StashAndReapply :
                Models.DealWithLocalChanges.DoNothing;
        }

        public CheckoutDetached(Repository repo, Models.Tag tag)
        {
            _repo = repo;
            _revision = tag.SHA;

            Target = tag;
            _discard = new SafeDiscard(repo);
            DealWithLocalChanges = Preferences.Instance.UseStashAndReapplyByDefault ?
                Models.DealWithLocalChanges.StashAndReapply :
                Models.DealWithLocalChanges.DoNothing;
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = $"Checkout Commit '{_revision}' ...";

            var log = _repo.CreateLog("Checkout Commit");
            Use(log);

            if (_repo.CurrentBranch is { IsDetachedHead: true })
            {
                var refs = await new Commands.QueryRefsContainsCommit(_repo.FullPath, _repo.CurrentBranch.Head).GetResultAsync();
                if (refs.Count == 0)
                {
                    var msg = App.Text("Checkout.WarnLostCommits");
                    var shouldContinue = await App.AskConfirmAsync(msg);
                    if (!shouldContinue)
                        return true;
                }
            }

            var succ = false;
            Commands.AutoStash stash = null;

            if (DealWithLocalChanges == Models.DealWithLocalChanges.DoNothing)
            {
                succ = await new Commands.Checkout(_repo.FullPath)
                    .Use(log)
                    .CommitAsync(_revision);
            }
            else if (DealWithLocalChanges == Models.DealWithLocalChanges.StashAndReapply)
            {
                var changes = await new Commands.CountLocalChanges(_repo.FullPath, false).GetResultAsync();
                if (changes > 0)
                {
                    stash = await Commands.AutoStash.CreateAsync(_repo.FullPath, "CHECKOUT_AUTO_STASH", log);
                    if (stash == null)
                    {
                        log.Complete();
                        _repo.MarkWorkingCopyDirtyManually();
                        return false;
                    }
                }

                succ = await new Commands.Checkout(_repo.FullPath)
                    .Use(log)
                    .CommitAsync(_revision);
            }
            else
            {
                if (!await _discard.RunAsync(log))
                {
                    log.Complete();
                    _repo.MarkWorkingCopyDirtyManually();
                    return false;
                }

                succ = await new Commands.Checkout(_repo.FullPath)
                    .Use(log)
                    .CommitAsync(_revision);
            }

            if (succ)
                await _repo.AutoUpdateSubmodulesAsync(log);

            if (stash != null && !await stash.RestoreAsync(succ))
                _repo.MarkStashesDirtyManually();

            log.Complete();
            return succ;
        }

        private readonly Repository _repo = null;
        private readonly SafeDiscard _discard = null;
        private readonly string _revision = string.Empty;
    }
}
