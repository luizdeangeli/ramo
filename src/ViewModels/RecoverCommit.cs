using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class RecoverCommit : Popup
    {
        public string SHA { get; }
        public string Subject { get; }
        public override string SureLabel => App.Text("BranchDialog.New.Sure");

        [Required]
        [CustomValidation(typeof(RecoverCommit), nameof(ValidateName))]
        public string Name
        {
            get => _name;
            set => SetProperty(ref _name, value, true);
        }

        public RecoverCommit(Repository repo, Models.Commit commit)
        {
            _repo = repo;
            SHA = commit.SHA;
            Subject = commit.Subject;
            Name = $"recover-{SHA[..8]}";
        }

        public static ValidationResult ValidateName(string name, ValidationContext context)
        {
            if (!Models.RefName.IsValidBranchName(name))
                return new ValidationResult("Bad branch name format!");

            var popup = (RecoverCommit)context.ObjectInstance;
            foreach (var branch in popup._repo.Branches)
            {
                if (branch.IsLocal && branch.Name == name)
                    return new ValidationResult("A branch with same name already exists!");
            }

            return ValidationResult.Success;
        }

        public override async Task<bool> Sure()
        {
            using var watcher = _repo.LockWatcher();
            var log = _repo.CreateLog($"Recover {SHA}");
            Use(log);
            var created = await new Commands.Branch(_repo.FullPath, Name).Use(log).RecoverAsync(SHA);
            log.Complete();
            _repo.MarkBranchesDirtyManually();
            return created;
        }

        private readonly Repository _repo;
        private string _name;
    }
}
