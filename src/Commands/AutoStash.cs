using System;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     Puts the local changes aside while something else runs, and brings back only what was put aside: another stash may be
    ///     created in the meantime.
    /// </summary>
    public class AutoStash
    {
        /// <summary>
        ///     Returns null when the changes could not be stashed. Nothing should run in this case.
        /// </summary>
        public static async Task<AutoStash> CreateAsync(string repo, string name, Models.ICommandLog log)
        {
            // The message identifies the stash, both here and for the user who has to find it later.
            var stash = new AutoStash()
            {
                _repo = repo,
                _log = log,
                _message = $"{name} {DateTime.Now:yyyy-MM-dd HH:mm:ss} {Guid.NewGuid().ToString("N").AsSpan(0, 8)}",
                _head = await ReadHeadAsync(repo).ConfigureAwait(false),
            };

            if (!await new Stash(repo).Use(log).PushAsync(stash._message, false).ConfigureAwait(false))
                return null;

            // Nothing is stashed when the only changes are inside submodules.
            var query = new QueryStashes(repo);
            var all = await query.GetResultAsync().ConfigureAwait(false);
            if (query.Error.Length > 0)
            {
                Models.Notification.Send(repo, App.Text("AutoStash.Unknown", stash._message, query.Error), true);
                return null;
            }

            stash._sha = all.Find(x => x.Message.Contains(stash._message, StringComparison.Ordinal))?.SHA;
            stash._remaining = await ReadStatusAsync(repo).ConfigureAwait(false);
            return stash;
        }

        /// <summary>
        ///     When the operation has failed, the changes are only brought back if it left everything as it was. Otherwise, they
        ///     stay in the stash and the user is told how to get them.
        /// </summary>
        public async Task<bool> RestoreAsync(bool isOperationDone)
        {
            if (string.IsNullOrEmpty(_sha))
                return true;

            if (isOperationDone || await IsUntouchedAsync().ConfigureAwait(false))
            {
                var before = await ReadStatusAsync(_repo).ConfigureAwait(false);
                if (await new Stash(_repo).Use(_log).ApplyAsync(_sha, true).ConfigureAwait(false))
                {
                    if (!await new Stash(_repo).Use(_log).DropCommitAsync(_sha).ConfigureAwait(false))
                        Models.Notification.Send(_repo, App.Text("AutoStash.NotDropped", _message), true);
                    return true;
                }

                // With conflicts, git brings the changes back and keeps the stash. Applying it again would duplicate them.
                var after = await ReadStatusAsync(_repo).ConfigureAwait(false);
                if (after == null || !after.Equals(before, StringComparison.Ordinal))
                {
                    Models.Notification.Send(_repo, App.Text("AutoStash.Conflicts", _message), true);
                    return false;
                }
            }

            Models.Notification.Send(_repo, App.Text("AutoStash.Kept", _message), true);
            return false;
        }

        private async Task<bool> IsUntouchedAsync()
        {
            var head = await ReadHeadAsync(_repo).ConfigureAwait(false);
            if (string.IsNullOrEmpty(head) || !head.Equals(_head, StringComparison.Ordinal))
                return false;

            var status = await ReadStatusAsync(_repo).ConfigureAwait(false);
            return status != null && status.Equals(_remaining, StringComparison.Ordinal);
        }

        private static Task<string> ReadStatusAsync(string repo)
        {
            return new CountLocalChanges(repo, false).GetStatusAsync();
        }

        /// <summary>
        ///     Both the commit and the branch.
        /// </summary>
        private static Task<string> ReadHeadAsync(string repo)
        {
            return new QueryRevisionByRefName(repo, "HEAD --symbolic-full-name HEAD").GetResultAsync();
        }

        private string _repo = string.Empty;
        private Models.ICommandLog _log = null;
        private string _message = string.Empty;
        private string _head = string.Empty;
        private string _sha = string.Empty;
        private string _remaining = null;
    }
}
