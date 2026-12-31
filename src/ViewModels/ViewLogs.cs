using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public class ViewLogs : ObservableObject
    {
        public AvaloniaList<CommandLog> Logs
        {
            get => _repo.Logs;
        }

        public CommandLog SelectedLog
        {
            get => _selectedLog;
            set => SetProperty(ref _selectedLog, value);
        }

        public ViewLogs(Repository repo)
        {
            _repo = repo;
            Reload();
        }

        public Models.OperationHistory History
        {
            get => _history;
            private set => SetProperty(ref _history, value);
        }

        public Models.OperationEntry SelectedEntry
        {
            get => _selectedEntry;
            set
            {
                if (SetProperty(ref _selectedEntry, value))
                {
                    OnPropertyChanged(nameof(CanRecover));
                    Message = string.Empty;
                }
            }
        }

        public bool CanRecover => Models.OperationJournal.IsCommitId(SelectedEntry?.Before);
        public Models.Commit RecoveryTarget { get; private set; }

        public string Message
        {
            get => _message;
            private set => SetProperty(ref _message, value);
        }

        public bool Recording
        {
            get => History?.Enabled == true;
            set
            {
                if (value != Recording && History != null)
                    Reload(_repo.Journal.SetEnabled(value));
            }
        }

        public void ClearHistory()
        {
            Reload(_repo.Journal.Clear());
        }

        public List<Models.OperationEntry> Entries
        {
            get => _entries;
            private set => SetProperty(ref _entries, value);
        }

        public async Task IncludeReflogAsync()
        {
            var history = History;
            var reflog = await new Commands.QueryRecoveryLog(_repo.FullPath).GetResultAsync();
            if (history != History)
                return;

            if (reflog == null || reflog.Count == 0)
            {
                Message = App.Text("Journal.NoReflog");
                return;
            }

            var entries = new List<Models.OperationEntry>(history?.Entries ?? []);
            entries.AddRange(reflog);
            entries.Sort((a, b) => b.Time.CompareTo(a.Time));
            SelectedEntry = null;
            Entries = entries;
            Message = string.Empty;
        }

        public async Task<object> SelectAsync(bool compare)
        {
            var entry = SelectedEntry;
            if (!Models.OperationJournal.IsCommitId(entry?.Before))
                return null;

            var commit = await new Commands.QuerySingleCommit(_repo.FullPath, entry.Before).GetResultAsync();
            var head = compare ? await new Commands.QuerySingleCommit(_repo.FullPath, "HEAD").GetResultAsync() : null;
            if (entry != SelectedEntry)
                return null;

            if (commit == null || (compare && head == null))
            {
                Message = App.Text("Journal.Missing");
                return null;
            }

            if (compare)
                return new Compare(_repo, head, commit);

            RecoveryTarget = commit;
            return commit;
        }

        private void Reload(bool saved = true)
        {
            SelectedEntry = null;
            History = _repo.Journal.Read();
            Entries = History?.Entries ?? [];
            Message = saved && History != null ? string.Empty : App.Text("Journal.Error");
            OnPropertyChanged(nameof(Recording));
        }

        public void ClearAll()
        {
            SelectedLog = null;
            Logs.Clear();
        }

        private List<Models.OperationEntry> _entries;
        private Models.OperationHistory _history;
        private Models.OperationEntry _selectedEntry;
        private string _message;
        private readonly Repository _repo;
        private CommandLog _selectedLog = null;
    }
}
