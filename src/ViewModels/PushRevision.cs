using System;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class PushRevision : Popup
    {
        public Models.Commit Revision
        {
            get;
        }

        public Models.Branch RemoteBranch
        {
            get;
        }

        /// <summary>
        ///     Where the remote branch was when the user has decided. If it has moved since then, a forced push is refused.
        /// </summary>
        public string ExpectedHead
        {
            get;
        }

        public bool Force
        {
            get;
            set;
        }

        public PushRevision(Repository repo, Models.Commit revision, Models.Branch remoteBranch)
        {
            _repo = repo;
            Revision = revision;
            RemoteBranch = remoteBranch;
            ExpectedHead = remoteBranch.Head;
            Force = false;
            CanTerminate = true;
        }

        public override async Task<bool> Sure()
        {
            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = $"Push {Revision.SHA.AsSpan(0, 10)} -> {RemoteBranch.FriendlyName} ...";

            var log = _repo.CreateLog("Push Revision");
            Use(log);

            _cancellation = new CancellationTokenSource();
            var token = _cancellation.Token;

            var remote = _repo.Remotes.Find(x => x.Name.Equals(RemoteBranch.Remote, StringComparison.Ordinal));
            var push = new Commands.Push(
                _repo.FullPath,
                Revision,
                remote,
                RemoteBranch,
                Force ? ExpectedHead : null);
            var succ = await push.WithCancellation(token).Use(log).ExecAsync();

            // The error of git doesn't say that nothing was overwritten nor what to do.
            if (!succ && log.Content.Contains("(stale info)", StringComparison.Ordinal))
                _repo.SendNotification(App.Text("PushBranches.RemoteChanged"), true);

            if (!succ)
                succ = await PushConfirmation.CheckAsync(_repo, remote, new() { [RemoteBranch.Name] = Revision.SHA }, false, push, log);

            log.Complete();

            _cancellation = null;
            return succ;
        }

        public override void Terminate()
        {
            // Just fire cancel event and UI will auto wait the `Sure` complete
            var _ = _cancellation?.CancelAsync();
        }

        private readonly Repository _repo;
        private CancellationTokenSource _cancellation = null;
    }
}
