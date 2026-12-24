using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class CreateTag : Popup
    {
        public override string SureLabel => App.Text("TagDialog.Add.Sure");

        public RevisionSelector Target
        {
            get;
        }

        /// <summary>Names of the remotes, preceded by the option to push to all of them.</summary>
        public List<string> PushTargets
        {
            get;
        } = [];

        public int SelectedPushTarget
        {
            get;
            set;
        } = 0;

        public bool HasRemotes => _repo.Remotes.Count > 0;

        public bool MoveExisting
        {
            get => _moveExisting;
            set
            {
                if (SetProperty(ref _moveExisting, value) && !string.IsNullOrEmpty(_tagName))
                    ValidateProperty(_tagName, nameof(TagName));
            }
        }

        [Required(ErrorMessage = "Tag name is required!")]
        [CustomValidation(typeof(CreateTag), nameof(ValidateTagName))]
        public string TagName
        {
            get => _tagName;
            set => SetProperty(ref _tagName, value, true);
        }

        public string Message
        {
            get;
            set;
        }

        public bool Annotated
        {
            get => _repo.UIStates.CreateAnnotatedTag;
            set
            {
                if (_repo.UIStates.CreateAnnotatedTag != value)
                {
                    _repo.UIStates.CreateAnnotatedTag = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool SignTag
        {
            get;
            set;
        } = false;

        public bool PushToRemotes
        {
            get => _repo.UIStates.PushToRemoteWhenCreateTag;
            set => _repo.UIStates.PushToRemoteWhenCreateTag = value;
        }

        public CreateTag(Repository repo)
            : this(repo, new RevisionSelector(repo))
        {
        }

        public CreateTag(Repository repo, Models.Branch branch)
            : this(repo, branch.IsCurrent ? new RevisionSelector(repo) : new RevisionSelector(repo, branch.FriendlyName, branch.Head))
        {
        }

        public CreateTag(Repository repo, Models.Commit commit)
            : this(repo, commit.IsCurrentHead ? new RevisionSelector(repo) : new RevisionSelector(repo, commit.SHA, commit.SHA))
        {
        }

        private CreateTag(Repository repo, RevisionSelector target)
        {
            _repo = repo;
            Target = target;
            SignTag = new Commands.Config(repo.FullPath).Get("tag.gpgsign").Equals("true", StringComparison.OrdinalIgnoreCase);

            if (repo.Remotes.Count > 1)
                PushTargets.Add(App.Text("TagDialog.AllRemotes"));

            foreach (var remote in repo.Remotes)
            {
                if (remote.Name.Equals(repo.Settings.DefaultRemote, StringComparison.Ordinal))
                    SelectedPushTarget = PushTargets.Count;
                PushTargets.Add(remote.Name);
            }
        }

        public static ValidationResult ValidateTagName(string name, ValidationContext ctx)
        {
            if (ctx.ObjectInstance is CreateTag creator)
            {
                if (!Models.RefName.IsValidTagName(name))
                    return new ValidationResult("Bad tag name format!");

                if (!creator._moveExisting && creator._repo.Tags.Find(x => x.Name == name) != null)
                    return new ValidationResult("A tag with same name already exists!");
            }
            return ValidationResult.Success;
        }

        public override async Task<bool> Sure()
        {
            var target = await Target.ResolveAsync();
            if (target == null)
                return false;

            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = App.Text("TagDialog.Add.Running");

            var remotes = PushToRemotes ? GetPushRemotes() : [];
            var log = _repo.CreateLog("Create Tag");
            Use(log);

            var cmd = new Commands.Tag(_repo.FullPath, _tagName)
                .Use(log);

            bool succ;
            if (_repo.UIStates.CreateAnnotatedTag)
                succ = await cmd.AddAsync(target.SHA, Message, SignTag, _moveExisting);
            else
                succ = await cmd.AddAsync(target.SHA, _moveExisting);

            if (succ)
            {
                // The leading `+` lets the remote move the tag too.
                var fullname = _moveExisting ? $"+refs/tags/{_tagName}:refs/tags/{_tagName}" : $"refs/tags/{_tagName}";
                foreach (var remote in remotes)
                    await new Commands.Push(_repo.FullPath, remote, fullname, false)
                        .Use(log)
                        .ExecAsync();
            }

            log.Complete();
            return succ;
        }

        private List<Models.Remote> GetPushRemotes()
        {
            if (SelectedPushTarget < 0 || SelectedPushTarget >= PushTargets.Count)
                return [];

            if (_repo.Remotes.Count > 1 && SelectedPushTarget == 0)
                return _repo.Remotes;

            var name = PushTargets[SelectedPushTarget];
            return _repo.Remotes.FindAll(x => x.Name.Equals(name, StringComparison.Ordinal));
        }

        private readonly Repository _repo = null;
        private string _tagName = string.Empty;
        private bool _moveExisting = false;
    }
}
