using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class GitFlowFinish : Popup
    {
        public Models.Branch Branch
        {
            get;
        }

        public Models.GitFlowBranchType Type
        {
            get;
            private set;
        }

        public bool RebaseBeforeMerging
        {
            get;
            set;
        } = false;

        public bool Squash
        {
            get;
            set;
        } = false;

        public bool KeepBranch
        {
            get;
            set;
        } = false;

        public bool HasTag
        {
            get => Type != Models.GitFlowBranchType.Feature;
        }

        public string TagMessage
        {
            get;
            set;
        }

        public GitFlowFinish(Repository repo, Models.Branch branch, Models.GitFlowBranchType type)
        {
            _repo = repo;
            Branch = branch;
            Type = type;
            TagMessage = GetName();
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = $"Git Flow - Finish {Branch.Name} ...";

            var log = _repo.CreateLog("GitFlow - Finish");
            Use(log);

            var name = GetName();
            var tagMessage = string.IsNullOrWhiteSpace(TagMessage) ? name : TagMessage.Trim();
            var succ = await new Commands.GitFlow(_repo.FullPath)
                .Use(log)
                .FinishAsync(Type, name, RebaseBeforeMerging, Squash, KeepBranch, tagMessage);

            log.Complete();
            return succ;
        }

        private string GetName()
        {
            var prefix = _repo.GitFlow.GetPrefix(Type);
            return Branch.Name.StartsWith(prefix) ? Branch.Name.Substring(prefix.Length) : Branch.Name;
        }

        private readonly Repository _repo;
    }
}
