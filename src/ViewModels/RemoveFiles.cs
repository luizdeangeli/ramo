using System.Collections.Generic;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    /// <summary>
    ///     Deletes files of the working tree. The ones tracked by git are also removed from the index.
    /// </summary>
    public class RemoveFiles : Popup
    {
        public override string SureLabel => App.Text("RemoveFiles.Sure");

        public List<Models.Change> Files
        {
            get;
        }

        public RemoveFiles(Repository repo, List<Models.Change> files)
        {
            _repo = repo;
            Files = [.. files];
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = App.Text("RemoveFiles.Running");

            var log = _repo.CreateLog("Remove Files");
            Use(log);

            var rs = await Commands.Discard.RemoveAsync(_repo.FullPath, Files, log);
            log.Complete();

            if (rs.Describe() is { Length: > 0 } message)
                _repo.SendNotification(message, !rs.IsSuccess);

            _repo.WorkingCopy.SelectedUnstaged = new ChangeSelection(null);
            _repo.MarkWorkingCopyDirtyManually();
            return rs.IsSuccess;
        }

        private readonly Repository _repo = null;
    }
}
