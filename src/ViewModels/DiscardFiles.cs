using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;

using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public class DiscardableFile(Models.Change change, bool isChecked) : ObservableObject
    {
        public Models.Change Change { get; } = change;

        public bool IsChecked
        {
            get => _isChecked;
            set => SetProperty(ref _isChecked, value);
        }

        private bool _isChecked = isChecked;
    }

    /// <summary>
    ///     Tab of the discard dialog where the files are chosen. Staged changes are kept, as in the file status page.
    /// </summary>
    public class DiscardFiles : Popup
    {
        public override string SureLabel => App.Text("DiscardDialog.Files.Sure");

        public List<DiscardableFile> Files
        {
            get;
        } = [];

        public bool IsEmpty => Files.Count == 0;

        public bool IsAllChecked
        {
            get => _isAllChecked;
            set
            {
                if (SetProperty(ref _isAllChecked, value))
                {
                    _isUpdatingAll = true;
                    foreach (var file in Files)
                        file.IsChecked = value;
                    _isUpdatingAll = false;
                    IsNothingChecked = false;
                }
            }
        }

        public bool IsNothingChecked
        {
            get => _isNothingChecked;
            private set => SetProperty(ref _isNothingChecked, value);
        }

        public DiscardFiles(Repository repo)
        {
            _repo = repo;

            var selected = new HashSet<string>();
            if (repo.WorkingCopy.SelectedUnstaged is { } selection)
            {
                foreach (var c in selection.Changes)
                    selected.Add(c.Path);
            }

            foreach (var c in repo.WorkingCopy.Unstaged)
            {
                if (c.IsConflicted)
                    continue;

                var file = new DiscardableFile(c, selected.Contains(c.Path));
                file.PropertyChanged += OnFileChanged;
                Files.Add(file);
            }

            _preview = Commands.DiscardPreview.CaptureAsync(repo.FullPath, Files.ConvertAll(x => x.Change));
            _isAllChecked = Files.Count > 0 && Files.TrueForAll(x => x.IsChecked);
        }

        public override bool Check()
        {
            IsNothingChecked = Files.Find(x => x.IsChecked) == null;
            return !IsNothingChecked && base.Check();
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = App.Text("DiscardDialog.Running");

            var log = _repo.CreateLog("Discard Changes");
            Use(log);

            var changes = new List<Models.Change>();
            foreach (var file in Files)
            {
                if (file.IsChecked)
                    changes.Add(file.Change);
            }

            var rs = await Commands.Discard.ChangesAsync(_repo.FullPath, changes, await _preview, log);

            // The dialog stays open. Confirming again accepts the files as they are now.
            if (rs.Status == Models.DiscardStatus.Outdated)
                _preview = Commands.DiscardPreview.CaptureAsync(_repo.FullPath, Files.ConvertAll(x => x.Change));

            log.Complete();

            if (rs.Describe() is { Length: > 0 } message)
                _repo.SendNotification(message, !rs.IsSuccess);

            _repo.WorkingCopy.SelectedUnstaged = new ChangeSelection(null);
            _repo.MarkWorkingCopyDirtyManually();
            return rs.IsSuccess;
        }

        private void OnFileChanged(object sender, PropertyChangedEventArgs e)
        {
            if (_isUpdatingAll)
                return;

            SetProperty(ref _isAllChecked, Files.TrueForAll(x => x.IsChecked), nameof(IsAllChecked));
            IsNothingChecked = false;
        }

        private readonly Repository _repo = null;
        private Task<Commands.DiscardPreview> _preview = null;
        private bool _isAllChecked = false;
        private bool _isUpdatingAll = false;
        private bool _isNothingChecked = false;
    }
}
