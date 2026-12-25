using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class ApplyStash : Popup
    {
        public Models.Stash Stash
        {
            get;
            private set;
        }

        public bool RestoreIndex
        {
            get;
            set;
        } = true;

        public bool DropAfterApply
        {
            get;
            set;
        } = false;

        public ApplyStash(Repository repo, Models.Stash stash)
        {
            _repo = repo;
            Stash = stash;
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = $"Applying stash: {Stash.Name}";

            var log = _repo.CreateLog("Apply Stash");
            Use(log);

            var succ = await new Commands.Stash(_repo.FullPath)
                .Use(log)
                .ApplyAsync(Stash.SHA, RestoreIndex);

            // With conflicts, the files were changed too.
            _repo.MarkWorkingCopyDirtyManually();

            if (succ && DropAfterApply)
            {
                await new Commands.Stash(_repo.FullPath)
                    .Use(log)
                    .DropCommitAsync(Stash.SHA);

                _repo.MarkStashesDirtyManually();
            }

            log.Complete();
            return true;
        }

        private readonly Repository _repo;
    }
}
