using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;

using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public class RemovableBranch(Models.Branch branch) : ObservableObject
    {
        public Models.Branch Branch { get; } = branch;
        public string Name => Branch.FriendlyName;
        public string Kind => App.Text(Branch.IsLocal ? "BranchDialog.Delete.Local" : "BranchDialog.Delete.Remote");

        public bool IsChecked
        {
            get => _isChecked;
            set => SetProperty(ref _isChecked, value);
        }

        private bool _isChecked = false;
    }

    /// <summary>
    ///     "Delete Branches" tab of the branch dialog.
    /// </summary>
    public class RemoveBranches : Popup
    {
        public override string SureLabel => App.Text("BranchDialog.Delete.Sure");

        public List<RemovableBranch> Branches
        {
            get;
        } = [];

        public bool Force
        {
            get;
            set;
        } = false;

        public bool HasCheckedRemote
        {
            get => _hasCheckedRemote;
            private set => SetProperty(ref _hasCheckedRemote, value);
        }

        public bool IsNothingChecked
        {
            get => _isNothingChecked;
            private set => SetProperty(ref _isNothingChecked, value);
        }

        public RemoveBranches(Repository repo)
        {
            _repo = repo;

            foreach (var b in repo.Branches)
            {
                // Git refuses to delete the branch in use.
                if (b.IsCurrent || b.IsDetachedHead)
                    continue;

                var item = new RemovableBranch(b);
                item.PropertyChanged += OnItemChanged;
                Branches.Add(item);
            }

            Branches.Sort((l, r) =>
            {
                if (l.Branch.IsLocal != r.Branch.IsLocal)
                    return l.Branch.IsLocal ? -1 : 1;
                return Models.NumericSort.Compare(l.Name, r.Name);
            });
        }

        public override bool Check()
        {
            IsNothingChecked = Branches.Find(x => x.IsChecked) == null;
            return !IsNothingChecked && base.Check();
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = App.Text("BranchDialog.Delete.Running");

            var log = _repo.CreateLog("Delete Branches");
            Use(log);

            foreach (var item in Branches)
            {
                if (!item.IsChecked)
                    continue;

                var branch = item.Branch;
                var succ = branch.IsLocal ?
                    await new Commands.Branch(_repo.FullPath, branch.Name).Use(log).DeleteLocalAsync(Force) :
                    await DeleteMultipleBranches.DeleteRemoteBranchAsync(_repo, branch, Force, log);

                if (succ)
                    _repo.UIStates.RemoveHistoryFilter(branch.FullName, branch.IsLocal ? Models.FilterType.LocalBranch : Models.FilterType.RemoteBranch);
            }

            log.Complete();
            _repo.MarkBranchesDirtyManually();
            return true;
        }

        private void OnItemChanged(object sender, PropertyChangedEventArgs e)
        {
            HasCheckedRemote = Branches.Find(x => x.IsChecked && !x.Branch.IsLocal) != null;
            IsNothingChecked = false;
        }

        private readonly Repository _repo = null;
        private bool _hasCheckedRemote = false;
        private bool _isNothingChecked = false;
    }
}
