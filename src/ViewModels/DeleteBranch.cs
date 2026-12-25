using System;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class DeleteBranch : Popup
    {
        public Models.Branch Target
        {
            get;
        }

        public Models.Branch Upstream
        {
            get;
        }

        public Worktree AttachedWorktree
        {
            get;
        }

        public string DeleteUpstreamTip
        {
            get;
        }

        public bool DeleteUpstream
        {
            get;
            set;
        }

        public bool Force
        {
            get;
            set;
        }

        public bool DeleteWorktree
        {
            get;
            set;
        }

        public DeleteBranch(Repository repo, Models.Branch branch)
        {
            _repo = repo;
            Target = branch;

            if (branch.IsLocal)
            {
                if (!string.IsNullOrEmpty(branch.Upstream))
                {
                    var upstream = _repo.Branches.Find(x => x.FullName.Equals(branch.Upstream, StringComparison.Ordinal));
                    if (upstream != null && upstream.Name.Equals(branch.Name, StringComparison.Ordinal))
                    {
                        Upstream = upstream;
                        DeleteUpstreamTip = App.Text("DeleteBranch.WithTrackingRemote", upstream.FriendlyName);
                    }
                }

                if (branch.HasWorktree)
                {
                    foreach (var wt in repo.Worktrees)
                    {
                        if (wt.IsAttachedTo(branch))
                        {
                            AttachedWorktree = wt;
                            break;
                        }
                    }
                }
            }
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = "Deleting branch...";

            var log = _repo.CreateLog("Delete Branch");
            Use(log);

            var removal = new BranchRemoval(_repo, Force, log);
            var succ = false;
            if (Target.IsLocal)
            {
                if (AttachedWorktree != null && DeleteWorktree)
                {
                    succ = await new Commands.Worktree(_repo.FullPath)
                        .Use(log)
                        .RemoveAsync(AttachedWorktree.FullPath, Force);

                    if (!succ)
                    {
                        log.Complete();
                        return false;
                    }
                }

                succ = await removal.DeleteAsync(Target);
                if (succ && DeleteUpstream && Upstream != null)
                    succ = await removal.DeleteAsync(Upstream);
            }
            else
            {
                succ = await removal.DeleteAsync(Target);
            }

            removal.Report();
            log.Complete();
            _repo.MarkBranchesDirtyManually();

            // The dialog is not useful anymore when only the remote branch is left.
            return succ || removal.HasDeleted;
        }

        private readonly Repository _repo = null;
    }
}
