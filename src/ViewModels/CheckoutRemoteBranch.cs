using System;
using System.Collections.Generic;

namespace SourceGit.ViewModels
{
    /// <summary>
    ///     Creates the local branch that follows a remote one and switches to it.
    /// </summary>
    public class CheckoutRemoteBranch : CreateBranch
    {
        public override string SureLabel => App.Text("Sure");

        public List<Models.Branch> RemoteBranches
        {
            get;
        }

        public Models.Branch RemoteBranch
        {
            get => _remoteBranch;
            set
            {
                var isDefaultName = string.Equals(Name, _remoteBranch.Name, StringComparison.Ordinal);
                if (value == null || !SetProperty(ref _remoteBranch, value))
                    return;

                Target = new RevisionSelector(_repo, value.FriendlyName, value.Head);
                if (isDefaultName)
                    Name = value.Name;
            }
        }

        public bool Tracking
        {
            get;
            set;
        } = true;

        public CheckoutRemoteBranch(Repository repo, Models.Branch branch) : base(repo, branch)
        {
            _repo = repo;
            _remoteBranch = branch;
            RemoteBranches = repo.Branches.FindAll(x => !x.IsLocal);
        }

        protected override bool ShouldCheckout => true;

        protected override Models.Branch GetUpstream()
        {
            return Tracking ? _remoteBranch : null;
        }

        private readonly Repository _repo;
        private Models.Branch _remoteBranch;
    }
}
