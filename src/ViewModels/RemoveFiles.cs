using System;
using System.Collections.Generic;
using System.IO;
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

            var tracked = new List<string>();
            var succ = true;
            try
            {
                foreach (var change in Files)
                {
                    if (change.WorkTree != Models.ChangeState.Untracked)
                    {
                        tracked.Add(change.Path);
                        continue;
                    }

                    var fullPath = Native.OS.GetAbsPath(_repo.FullPath, change.Path);
                    if (Directory.Exists(fullPath))
                        Directory.Delete(fullPath, true);
                    else
                        File.Delete(fullPath);
                }
            }
            catch (Exception e)
            {
                _repo.SendNotification(e.Message, true);
                succ = false;
            }

            if (succ && tracked.Count > 0)
                succ = await new Commands.Remove(_repo.FullPath, tracked).Use(log).ExecAsync();

            log.Complete();
            _repo.WorkingCopy.SelectedUnstaged = new ChangeSelection(null);
            _repo.MarkWorkingCopyDirtyManually();
            return succ;
        }

        private readonly Repository _repo = null;
    }
}
