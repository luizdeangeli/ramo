using System.Collections.Generic;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class DiscardAllMode
    {
        public bool IncludeModified
        {
            get;
            set;
        } = true;

        public bool IncludeUntracked
        {
            get;
            set;
        } = false;

        public bool IncludeIgnored
        {
            get;
            set;
        } = false;
    }

    public class DiscardSingleFile
    {
        public string Path
        {
            get;
            set;
        } = string.Empty;
    }

    public class DiscardMultipleFiles
    {
        public int Count
        {
            get;
            set;
        } = 0;
    }

    public class Discard : Popup
    {
        public override string SureLabel => App.Text(Mode is DiscardAllMode ? "DiscardDialog.All.Sure" : "Shell.Discard");

        public object Mode
        {
            get;
        }

        public Discard(Repository repo)
        {
            _repo = repo;
            _preview = Commands.DiscardPreview.CaptureAsync(repo.FullPath);
            Mode = new DiscardAllMode();
        }

        public Discard(Repository repo, List<Models.Change> changes, Models.Change next)
        {
            _repo = repo;
            _changes = changes;
            _next = next;
            _preview = Commands.DiscardPreview.CaptureAsync(repo.FullPath, changes);

            if (_changes == null)
                Mode = new DiscardAllMode();
            else if (_changes.Count == 1)
                Mode = new DiscardSingleFile() { Path = _changes[0].Path };
            else
                Mode = new DiscardMultipleFiles() { Count = _changes.Count };
        }

        public override bool Check()
        {
            if (Mode is DiscardAllMode { IncludeModified: false, IncludeUntracked: false, IncludeIgnored: false })
            {
                _repo.SendNotification(App.Text("Discard.Nothing"), true);
                return false;
            }

            return base.Check();
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = _changes == null ? "Discard all local changes ..." : $"Discard total {_changes.Count} changes ...";

            var log = _repo.CreateLog("Discard Changes");
            Use(log);

            Models.DiscardResult rs;
            if (Mode is DiscardAllMode all)
            {
                rs = await Commands.Discard.AllAsync(_repo.FullPath, await _preview, all.IncludeModified, all.IncludeUntracked, all.IncludeIgnored, log);
                if (rs.IsSuccess && all.IncludeModified)
                    _repo.ClearCommitMessage();
            }
            else
            {
                rs = await Commands.Discard.ChangesAsync(_repo.FullPath, _changes, await _preview, log);
            }

            // The dialog stays open. Confirming again accepts the files as they are now.
            if (rs.Status == Models.DiscardStatus.Outdated)
                _preview = Commands.DiscardPreview.CaptureAsync(_repo.FullPath, _changes);

            log.Complete();

            if (rs.Describe() is { Length: > 0 } message)
                _repo.SendNotification(message, !rs.IsSuccess);

            var selection = new ChangeSelection(null);
            if (_next != null)
                selection.Changes.Add(_next);
            _repo.WorkingCopy.SelectedUnstaged = selection;
            _repo.MarkWorkingCopyDirtyManually();
            return rs.IsSuccess;
        }

        private readonly Repository _repo = null;
        private readonly List<Models.Change> _changes = null;
        private readonly Models.Change _next = null;
        private Task<Commands.DiscardPreview> _preview = null;
    }
}
