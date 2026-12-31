using System;
using System.ComponentModel;
using System.Threading.Tasks;

using Avalonia.Threading;

namespace SourceGit.ViewModels
{
    /// <summary>
    ///     Dialog of the merge button: the commit to merge is chosen in the log.
    /// </summary>
    public class MergeFromLog : Popup
    {
        public override double PreferredWidth => 980;

        public CommitPicker Picker
        {
            get;
        }

        public Models.MergeOptions Options
        {
            get;
        }

        public MergeTestingState TestingState
        {
            get => _testingState;
            private set => SetProperty(ref _testingState, value);
        }

        /// <summary>Why the selected commit can't be merged.</summary>
        public string Problem
        {
            get => _problem;
            private set => SetProperty(ref _problem, value);
        }

        public MergeFromLog(Repository repo)
        {
            _repo = repo;
            _into = repo.CurrentBranch.Name;
            Options = Merge.GetDefaultOptions(repo, _into);
            Picker = new CommitPicker(repo);
            Picker.PropertyChanged += OnPickerChanged;
        }

        public override bool Check()
        {
            if (Picker.Selected == null)
                Problem = App.Text("MergeFromLog.NoCommit");
            else if (Picker.Selected.IsMerged)
                Problem = App.Text("MergeFromLog.AlreadyMerged");
            else
                Problem = string.Empty;

            return string.IsNullOrEmpty(Problem) && base.Check();
        }

        public override bool CanStartDirectly()
        {
            return false;
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            _repo.ClearCommitMessage();

            var source = GetSourceName(Picker.Selected, IsAmbiguous);
            ProgressDescription = App.Text(Options.Rebase ? "MergeFromLog.Rebasing" : "MergeFromLog.Merging");

            var log = _repo.CreateLog(Options.Rebase ? "Rebase" : $"Merging '{source}' into '{_into}'");
            Use(log);

            if (Options.Rebase)
            {
                var operation = new Commands.Rebase(_repo.FullPath, Picker.Selected.SHA, false, false).Use(log);
                await _repo.Journal.RunAsync(Models.OperationKind.Rebase, operation, operation.ExecAsync);
            }
            else
                await Merge.RunAsync(_repo, source, Options, log);

            log.Complete();
            return true;
        }

        public override void Cleanup()
        {
            Picker.PropertyChanged -= OnPickerChanged;
            base.Cleanup();
        }

        /// <summary>
        ///     Uses the name of the branch when there is one, so that it goes to the message of the merge commit.
        ///     The full name of the ref is only used when git would take the short one for something else.
        /// </summary>
        public static string GetSourceName(Models.Commit commit, Predicate<string> isAmbiguous)
        {
            foreach (var d in commit.Decorators)
            {
                if (d.Type == Models.DecoratorType.LocalBranchHead)
                    return isAmbiguous(d.Name) ? $"refs/heads/{d.Name}" : d.Name;
            }

            foreach (var d in commit.Decorators)
            {
                if (d.Type == Models.DecoratorType.RemoteBranchHead)
                    return isAmbiguous(d.Name) ? $"refs/remotes/{d.Name}" : d.Name;
            }

            return commit.SHA;
        }

        private bool IsAmbiguous(string name)
        {
            if (_repo.Tags.Exists(x => x.Name.Equals(name, StringComparison.Ordinal)))
                return true;

            return _repo.Branches.FindAll(x => x.FriendlyName.Equals(name, StringComparison.Ordinal)).Count > 1;
        }

        private void OnPickerChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(CommitPicker.Selected))
                return;

            Problem = string.Empty;
            TestingState = MergeTestingState.Disabled;

            var commit = Picker.Selected;
            if (commit == null)
                return;

            if (commit.IsMerged)
            {
                Problem = App.Text("MergeFromLog.AlreadyMerged");
                return;
            }

            if (Native.OS.GitVersion < Models.GitVersions.TESTING_MERGE)
                return;

            TestingState = MergeTestingState.Testing;
            Task.Run(async () =>
            {
                var exitCode = await new Commands.MergeTree(_repo.FullPath, commit.SHA, "HEAD").GetExitCodeAsync().ConfigureAwait(false);
                Dispatcher.UIThread.Post(() =>
                {
                    if (Picker.Selected is not { } current || !current.SHA.Equals(commit.SHA, StringComparison.Ordinal))
                        return;

                    TestingState = exitCode switch
                    {
                        0 => MergeTestingState.NoConflicts,
                        1 => MergeTestingState.WillCauseConflicts,
                        _ => MergeTestingState.UnknownError,
                    };
                });
            });
        }

        private readonly Repository _repo = null;
        private readonly string _into = null;
        private MergeTestingState _testingState = MergeTestingState.Disabled;
        private string _problem = string.Empty;
    }
}
