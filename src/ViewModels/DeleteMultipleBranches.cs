using System.Collections.Generic;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class DeleteMultipleBranches : Popup
    {
        public List<Models.Branch> Targets
        {
            get;
        }

        public bool Force
        {
            get;
            set;
        } = false;

        public DeleteMultipleBranches(Repository repo, List<Models.Branch> branches)
        {
            _repo = repo;
            Targets = branches;
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = "Deleting multiple branches...";

            var log = _repo.CreateLog("Delete Multiple Branches");
            Use(log);

            var removal = new BranchRemoval(_repo, Force, log);
            foreach (var target in Targets)
                await removal.DeleteAsync(target);

            removal.Report();
            log.Complete();
            _repo.MarkBranchesDirtyManually();
            return true;
        }

        private Repository _repo = null;
    }
}
