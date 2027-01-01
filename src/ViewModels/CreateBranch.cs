using System;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class CreateBranch : Popup
    {
        [Required(ErrorMessage = "Branch name is required!")]
        [CustomValidation(typeof(CreateBranch), nameof(ValidateBranchName))]
        public string Name
        {
            get => _name;
            set => SetProperty(ref _name, value, true);
        }

        public override string SureLabel => App.Text("BranchDialog.New.Sure");

        public Repository Repository => _repo;

        public string CurrentBranch => _repo.CurrentBranch?.FriendlyName ?? string.Empty;

        public RevisionSelector Target
        {
            get;
            protected set;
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

        public bool CheckoutAfterCreated
        {
            get => _repo.UIStates.CheckoutBranchOnCreateBranch;
            set
            {
                if (_repo.UIStates.CheckoutBranchOnCreateBranch != value)
                {
                    _repo.UIStates.CheckoutBranchOnCreateBranch = value;
                    OnPropertyChanged();
                    UpdateOverrideTip();
                }
            }
        }

        public bool IsBareRepository
        {
            get => _repo.IsBare;
        }

        public string OverrideTip
        {
            get => _overrideTip;
            private set => SetProperty(ref _overrideTip, value);
        }

        public bool AllowOverwrite
        {
            get => _allowOverwrite;
            set
            {
                if (SetProperty(ref _allowOverwrite, value))
                    ValidateProperty(_name, nameof(Name));
            }
        }

        public CreateBranch(Repository repo)
            : this(repo, new RevisionSelector(repo))
        {
        }

        public CreateBranch(Repository repo, Models.Branch branch)
            : this(repo, branch.IsCurrent ? new RevisionSelector(repo) : new RevisionSelector(repo, branch.FriendlyName, branch.Head))
        {
            if (!branch.IsLocal)
            {
                _remoteBranch = branch;
                Name = branch.Name;
            }
        }

        public CreateBranch(Repository repo, Models.Commit commit)
            : this(repo, commit.IsCurrentHead ? new RevisionSelector(repo) : new RevisionSelector(repo, commit.SHA, commit.SHA))
        {
        }

        public CreateBranch(Repository repo, Models.Tag tag)
            : this(repo, new RevisionSelector(repo, tag.Name, tag.SHA))
        {
        }

        private CreateBranch(Repository repo, RevisionSelector target)
        {
            _repo = repo;
            Target = target;
            _discard = new SafeDiscard(repo);
            DealWithLocalChanges = Preferences.Instance.UseStashAndReapplyByDefault ?
                Models.DealWithLocalChanges.StashAndReapply :
                Models.DealWithLocalChanges.DoNothing;
            UpdateOverrideTip();
        }

        public static ValidationResult ValidateBranchName(string name, ValidationContext ctx)
        {
            if (ctx.ObjectInstance is CreateBranch creator)
            {
                if (!Models.RefName.IsValidBranchName(name))
                    return new ValidationResult("Bad branch name format!");

                if (!creator._allowOverwrite)
                {
                    foreach (var b in creator._repo.Branches)
                    {
                        if (b.FriendlyName.Equals(name, StringComparison.Ordinal))
                            return new ValidationResult("A branch with same name already exists!");
                    }
                }

                return ValidationResult.Success;
            }

            return new ValidationResult("Missing runtime context to create branch!");
        }

        public override async Task<bool> Sure()
        {
            var target = await Target.ResolveAsync();
            if (target == null)
                return false;

            var baseOnRevision = target.SHA;
            var shouldCheckout = ShouldCheckout;
            var upstream = GetUpstream();
            using var lockWatcher = _repo.LockWatcher();

            var log = _repo.CreateLog($"Create Branch '{_name}'");
            Use(log);

            if (shouldCheckout)
            {
                if (_repo.CurrentBranch is { IsDetachedHead: true } && !_repo.CurrentBranch.Head.Equals(baseOnRevision, StringComparison.Ordinal))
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
            }

            Models.Branch created = new()
            {
                Name = _name,
                FullName = $"refs/heads/{_name}",
                CommitterDate = target.CommitterTime,
                Head = target.SHA,
                IsLocal = true,
            };

            bool succ;
            if (shouldCheckout && !_repo.IsBare)
            {
                Commands.AutoStash stash = null;
                if (DealWithLocalChanges == Models.DealWithLocalChanges.DoNothing)
                {
                    succ = await new Commands.Checkout(_repo.FullPath)
                        .Use(log)
                        .BranchAsync(_name, baseOnRevision, _allowOverwrite);
                }
                else if (DealWithLocalChanges == Models.DealWithLocalChanges.StashAndReapply)
                {
                    var changes = await new Commands.CountLocalChanges(_repo.FullPath, false).GetResultAsync();
                    if (changes > 0)
                    {
                        stash = await Commands.AutoStash.CreateAsync(_repo.FullPath, "CREATE_BRANCH_AUTO_STASH", log);
                        if (stash == null)
                        {
                            log.Complete();
                            _repo.MarkWorkingCopyDirtyManually();
                            return false;
                        }
                    }

                    succ = await new Commands.Checkout(_repo.FullPath)
                        .Use(log)
                        .BranchAsync(_name, baseOnRevision, _allowOverwrite);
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
                        .BranchAsync(_name, baseOnRevision, _allowOverwrite);
                }

                if (succ)
                    await _repo.AutoUpdateSubmodulesAsync(log);

                if (stash != null && !await stash.RestoreAsync(succ))
                    _repo.MarkStashesDirtyManually();
            }
            else
            {
                succ = await new Commands.Branch(_repo.FullPath, _name)
                    .Use(log)
                    .CreateAsync(baseOnRevision, _allowOverwrite);
            }

            if (succ)
            {
                if (upstream != null)
                {
                    await new Commands.Branch(_repo.FullPath, _name)
                        .Use(log)
                        .SetUpstreamAsync(upstream);

                    created.Upstream = upstream.FullName;
                }
                else
                {
                    created.Upstream = string.Empty;
                }

                _repo.RefreshAfterCreateBranch(created, shouldCheckout);
            }
            else
            {
                _repo.MarkWorkingCopyDirtyManually();
            }

            log.Complete();
            return true;
        }

        protected virtual bool ShouldCheckout => CheckoutAfterCreated;

        /// <returns>The remote branch that the new one follows, or null</returns>
        protected virtual Models.Branch GetUpstream()
        {
            return _remoteBranch != null && Target.IsPreset() && _name.Equals(_remoteBranch.Name, StringComparison.Ordinal) ? _remoteBranch : null;
        }

        private void UpdateOverrideTip()
        {
            OverrideTip = ShouldCheckout ? "-B in `git checkout`" : "-f in `git branch`";
        }

        private readonly Repository _repo = null;
        private readonly SafeDiscard _discard = null;
        private readonly Models.Branch _remoteBranch = null;
        private string _name = null;
        private string _overrideTip = "-B";
        private bool _allowOverwrite = false;
    }
}
