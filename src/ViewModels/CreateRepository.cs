using System;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class CreateRepository : Popup
    {
        [Required(ErrorMessage = "Repository folder is required")]
        [CustomValidation(typeof(CreateRepository), nameof(ValidateRepoPath))]
        public string RepoPath
        {
            get => _repoPath;
            set => SetProperty(ref _repoPath, value, true);
        }

        public string GroupName => _group?.Name;

        public CreateRepository(string pageId, RepositoryNode group)
        {
            _pageId = pageId;
            _group = group;
        }

        public static ValidationResult ValidateRepoPath(string path, ValidationContext _)
        {
            if (!Path.IsPathFullyQualified(path))
                return new ValidationResult(App.Text("CreateRepository.AbsolutePathRequired"));
            if (File.Exists(path))
                return new ValidationResult(App.Text("CreateRepository.NotAFolder"));
            return ValidationResult.Success;
        }

        public override async Task<bool> Sure()
        {
            var path = Path.GetFullPath(_repoPath);
            ProgressDescription = $"Initialize git repository at: '{path}'";

            try
            {
                Directory.CreateDirectory(path);
            }
            catch (Exception e)
            {
                Models.Notification.Send(_pageId, e.Message, true);
                return false;
            }

            var dotGit = Path.Combine(path, ".git");
            var exists = Directory.Exists(dotGit) || File.Exists(dotGit) || await new Commands.IsBareRepository(path).GetResultAsync();
            if (exists)
            {
                Models.Notification.Send(_pageId, App.Text("CreateRepository.AlreadyExists"), true);
                return false;
            }

            var log = new CommandLog("Initialize");
            Use(log);

            var succ = await new Commands.Init(_pageId, path)
                .Use(log)
                .ExecAsync();

            log.Complete();

            if (!succ)
                return false;

            var node = Preferences.Instance.FindOrAddNodeByRepositoryPath(path, _group, true);
            await node.UpdateStatusAsync(true, null);
            Welcome.Instance.Refresh();
            node.Open();
            return true;
        }

        private readonly string _pageId = null;
        private readonly RepositoryNode _group = null;
        private string _repoPath = string.Empty;
    }
}
