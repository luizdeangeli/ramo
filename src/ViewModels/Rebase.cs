using System;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace SourceGit.ViewModels
{
    public enum RebaseTestingState
    {
        Disabled = 0,
        Testing,
        WillCauseConflicts,
        UnknownError,
        NoConflicts,
    }

    public class Rebase : Popup
    {
        public Models.Branch Current
        {
            get;
            private set;
        }

        public object On
        {
            get;
            private set;
        }

        public bool AutoStash
        {
            get;
            set;
        }

        public bool NoVerify
        {
            get;
            set;
        }

        /// <summary>
        ///     The branches below the current one in a stack, from the base up. Empty when there is none.
        /// </summary>
        public string StackDescription
        {
            get => _stackDescription;
            private set
            {
                if (SetProperty(ref _stackDescription, value))
                    OnPropertyChanged(nameof(HasStack));
            }
        }

        public bool HasStack => _stackDescription.Length > 0;

        /// <summary>
        ///     Moves the branches of the stack together with their commits, with `--update-refs`.
        /// </summary>
        public bool UpdateStack
        {
            get => _updateStack;
            set => SetProperty(ref _updateStack, value);
        }

        public RebaseTestingState TestingState
        {
            get => _testingState;
            private set => SetProperty(ref _testingState, value);
        }

        public Rebase(Repository repo, Models.Branch current, Models.Branch on)
        {
            _repo = repo;
            _revision = on.Head;
            Current = current;
            On = on;
            AutoStash = true;

            FindStack();
            Test();
        }

        public Rebase(Repository repo, Models.Branch current, Models.Commit on)
        {
            _repo = repo;
            _revision = on.SHA;
            Current = current;
            On = on;
            AutoStash = true;

            FindStack();
            Test();
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            _repo.ClearCommitMessage();
            ProgressDescription = "Rebasing ...";

            var log = _repo.CreateLog("Rebase");
            Use(log);

            var updateRefs = HasStack && UpdateStack;
            var operation = new Commands.Rebase(_repo.FullPath, _revision, AutoStash, NoVerify, updateRefs).Use(log);

            // The undo only knows how to take the current branch back. With other branches moved too, it's not offered.
            await _repo.Journal.RunAsync(Models.OperationKind.Rebase, operation, operation.ExecAsync, "HEAD", entry =>
            {
                if (updateRefs)
                    entry.Branch = null;
            });

            log.Complete();
            return true;
        }

        private void FindStack()
        {
            if (Native.OS.GitVersion < Models.GitVersions.TESTING_MERGE || Current == null || Current.IsDetachedHead)
                return;

            var head = Current.Head;
            var name = Current.Name;
            Task.Run(async () =>
            {
                var stack = await new Commands.QueryStack(_repo.FullPath, head, _revision).GetResultAsync(name).ConfigureAwait(false);
                if (stack.Count > 0)
                    Dispatcher.UIThread.Post(() => StackDescription = string.Join(" → ", stack));
            });
        }

        private void Test()
        {
            if (Native.OS.GitVersion < Models.GitVersions.REPLAY)
                return;

            var head = Current.Head;
            TestingState = RebaseTestingState.Testing;
            Task.Run(async () =>
            {
                var mergeBase = await new Commands.MergeBase(_repo.FullPath, head, _revision)
                    .GetResultAsync()
                    .ConfigureAwait(false);

                if (string.IsNullOrEmpty(mergeBase))
                {
                    Dispatcher.UIThread.Post(() => TestingState = RebaseTestingState.UnknownError);
                    return;
                }
                else if (head.Equals(mergeBase, StringComparison.Ordinal))
                {
                    Dispatcher.UIThread.Post(() => TestingState = RebaseTestingState.NoConflicts);
                    return;
                }

                var exitCode = await new Commands.Replay(_repo.FullPath, _revision, $"{mergeBase}..{head}")
                    .GetExitCodeAsync()
                    .ConfigureAwait(false);

                Dispatcher.UIThread.Post(() => TestingState = exitCode switch
                {
                    0 => RebaseTestingState.NoConflicts,
                    1 => RebaseTestingState.WillCauseConflicts,
                    _ => RebaseTestingState.UnknownError,
                });
            });
        }

        private readonly Repository _repo;
        private readonly string _revision;
        private RebaseTestingState _testingState = RebaseTestingState.Disabled;
        private string _stackDescription = string.Empty;
        private bool _updateStack = true;
    }
}
