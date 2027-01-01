using System.IO;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace SourceGit.ViewModels
{
    public enum MergeTestingState
    {
        Disabled = 0,
        Testing,
        WillCauseConflicts,
        UnknownError,
        NoConflicts,
    }

    public class Merge : Popup
    {
        public object Source
        {
            get;
        }

        public string Into
        {
            get;
        }

        public Models.MergeOptions Options
        {
            get;
        }

        public string Question
        {
            get;
        }

        public override string SureLabel => App.Text("Shell.Merge");

        public MergeTestingState TestingState
        {
            get => _testingState;
            private set => SetProperty(ref _testingState, value);
        }

        public Merge(Repository repo, Models.Branch source, string into, bool forceFastForward, bool switchToTarget = false)
        {
            _repo = repo;
            _sourceName = source.FriendlyName;

            Source = source;
            Into = into;
            Options = forceFastForward ? new Models.MergeOptions() { FastForwardOnly = true } : GetDefaultOptions(repo, into);
            _switchToTarget = switchToTarget;
            Question = App.Text(switchToTarget && repo.CurrentBranch?.Name != into ? "Merge.SwitchQuestion" : "Merge.Question", _sourceName, into);

            if (!forceFastForward)
                Test();
        }

        public Merge(Repository repo, Models.Commit source, string into)
        {
            _repo = repo;
            _sourceName = source.SHA;

            Source = source;
            Into = into;
            Options = GetDefaultOptions(repo, into);
            Question = App.Text("Merge.Question", source.SHA.Substring(0, 10), into);

            Test();
        }

        public Merge(Repository repo, Models.Tag source, string into)
        {
            _repo = repo;
            _sourceName = source.Name;

            Source = source;
            Into = into;
            Options = GetDefaultOptions(repo, into);
            Question = App.Text("Merge.Question", _sourceName, into);

            Test();
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = $"Merging '{_sourceName}' into '{Into}' ...";

            var log = _repo.CreateLog($"Merging '{_sourceName}' into '{Into}'");
            Use(log);

            if (_switchToTarget)
            {
                var checkout = new Commands.Checkout(_repo.FullPath);
                checkout.Use(log);
                if (!await checkout.SwitchExistingBranchAsync(Into))
                {
                    log.Complete();
                    return true;
                }
            }

            _repo.ClearCommitMessage();
            var source = _switchToTarget && Source is Models.Branch branch ? branch.FullName.Quoted() : _sourceName;
            await RunAsync(_repo, source, Options, log);
            log.Complete();
            return true;
        }

        public static async Task RunAsync(Repository repo, string source, Models.MergeOptions options, CommandLog log)
        {
            var succ = await new Commands.Merge(repo.FullPath, source, options.ToMergeArgs(), options.EditMessage && options.CanCreateMergeCommit)
                .Use(log)
                .ExecAsync();

            if (!succ)
                return;

            var squashMsgFile = Path.Combine(repo.GitDir, "SQUASH_MSG");
            if (options.Squash && File.Exists(squashMsgFile))
            {
                var msg = await File.ReadAllTextAsync(squashMsgFile);
                repo.SetCommitMessage(msg);
            }

            await repo.AutoUpdateSubmodulesAsync(log);

            if (repo.SelectedViewIndex == 0)
            {
                var head = await new Commands.QueryRevisionByRefName(repo.FullPath, "HEAD").GetResultAsync();
                repo.NavigateToCommit(head, true);
            }
        }

        /// <summary>
        ///     The configuration of the branch comes first, then the one of the repository in this app and, at last, `merge.ff`.
        /// </summary>
        public static Models.MergeOptions GetDefaultOptions(Repository repo, string into)
        {
            var config = new Commands.Config(repo.FullPath);
            var mode = config.Get($"branch.{into}.mergeoptions") switch
            {
                "--ff-only" => Models.MergeMode.FastForward,
                "--no-ff" => Models.MergeMode.NoFastForward,
                "--squash" => Models.MergeMode.Squash,
                "--no-commit" or "--no-ff --no-commit" => Models.MergeMode.DontCommit,
                _ => null,
            };

            var preferred = repo.Settings.PreferredMergeMode;
            if (mode == null && preferred > 0 && preferred < Models.MergeMode.Supported.Length)
                mode = Models.MergeMode.Supported[preferred];

            if (mode != null)
                return Models.MergeOptions.From(mode);

            return new Models.MergeOptions().WithFastForwardConfig(config.Get("merge.ff"));
        }

        private void Test()
        {
            if (Native.OS.GitVersion < Models.GitVersions.TESTING_MERGE)
                return;

            TestingState = MergeTestingState.Testing;

            Task.Run(async () =>
            {
                var source = _switchToTarget && Source is Models.Branch branch ? branch.FullName.Quoted() : _sourceName;
                var target = _switchToTarget ? $"refs/heads/{Into}".Quoted() : Into;
                var exitCode = await new Commands.MergeTree(_repo.FullPath, source, target)
                    .GetExitCodeAsync()
                    .ConfigureAwait(false);

                Dispatcher.UIThread.Post(() => TestingState = exitCode switch
                {
                    0 => MergeTestingState.NoConflicts,
                    1 => MergeTestingState.WillCauseConflicts,
                    _ => MergeTestingState.UnknownError,
                });
            });
        }

        private readonly Repository _repo = null;
        private readonly string _sourceName;
        private readonly bool _switchToTarget;
        private MergeTestingState _testingState = MergeTestingState.Disabled;
    }
}
