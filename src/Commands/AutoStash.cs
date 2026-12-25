using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
        ///     True while there are changes that were not brought back yet, by an operation of this process.
        /// </summary>
        public static bool IsAnyPending => !_pending.IsEmpty;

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

            // From here on, closing the application would leave the changes in a stash that nobody has heard of.
            stash.MarkAsPending();

            if (!await new Stash(repo).Use(log).PushAsync(stash._message, false).ConfigureAwait(false))
            {
                stash.UnmarkAsPending();
                return null;
            }

            // Nothing is stashed when the only changes are inside submodules.
            var query = new QueryStashes(repo);
            var all = await query.GetResultAsync().ConfigureAwait(false);
            if (query.Error.Length > 0)
            {
                stash.UnmarkAsPending();
                Models.Notification.Send(repo, App.Text("AutoStash.Unknown", stash._message, query.Error), true);
                return null;
            }

            stash._sha = all.Find(x => x.Message.Contains(stash._message, StringComparison.Ordinal))?.SHA;
            stash._remaining = await ReadStatusAsync(repo).ConfigureAwait(false);
            stash._staged = await ReadStagedAsync(repo).ConfigureAwait(false);
            return stash;
        }

        /// <summary>
        ///     Tells about the changes that are still in a stash because the application was closed during an operation. Each one is
        ///     told only once.
        /// </summary>
        public static async Task NotifyInterruptedAsync(string repo, string gitDir)
        {
            var file = Path.Combine(gitDir, PENDING_FILE);
            var interrupted = new List<string>();
            foreach (var line in ReadPending(file))
            {
                if (!IsRunning(line))
                    interrupted.Add(line);
            }

            if (interrupted.Count == 0)
                return;

            var query = new QueryStashes(repo);
            var all = await query.GetResultAsync().ConfigureAwait(false);
            if (query.Error.Length > 0)
                return;

            foreach (var line in interrupted)
            {
                var message = line.Substring(line.IndexOf('\t') + 1);
                if (all.Exists(x => x.Message.Contains(message, StringComparison.Ordinal)))
                    Models.Notification.Send(repo, App.Text("AutoStash.Interrupted", message), true);

                RemovePending(file, line);
            }
        }

        /// <summary>
        ///     When the operation has failed, the changes are only brought back if it left everything as it was. Otherwise, they
        ///     stay in the stash and the user is told how to get them.
        /// </summary>
        public async Task<bool> RestoreAsync(bool isOperationDone)
        {
            var rs = await RestoreChangesAsync(isOperationDone).ConfigureAwait(false);
            UnmarkAsPending();
            return rs;
        }

        private async Task<bool> RestoreChangesAsync(bool isOperationDone)
        {
            if (string.IsNullOrEmpty(_sha))
                return true;

            // Applying a stash rebuilds the index, and what has just arrived would not be in the next commit (squash).
            if (isOperationDone)
            {
                var staged = await ReadStagedAsync(_repo).ConfigureAwait(false);
                if (staged == null || (staged.Length > 0 && !staged.Equals(_staged, StringComparison.Ordinal)))
                {
                    Models.Notification.Send(_repo, App.Text("AutoStash.KeptForCommit", _message), true);
                    return false;
                }
            }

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

        private static async Task<string> ReadStagedAsync(string repo)
        {
            return await new QueryStaged(repo).GetResultAsync().ConfigureAwait(false);
        }

        private void MarkAsPending()
        {
            _pending.TryAdd(_message, true);

            var gitDir = new QueryGitDir(_repo).GetResult();
            if (string.IsNullOrEmpty(gitDir))
                return;

            _pendingFile = Path.Combine(gitDir, PENDING_FILE);
            _pendingLine = $"{Environment.ProcessId}\t{_message}";

            try
            {
                lock (_pendingLock)
                    File.AppendAllText(_pendingFile, $"{_pendingLine}\n");
            }
            catch (Exception e)
            {
                // It's only needed if the application is closed in the meantime.
                Native.OS.LogException(e);
            }
        }

        private void UnmarkAsPending()
        {
            _pending.TryRemove(_message, out _);

            if (_pendingFile != null)
                RemovePending(_pendingFile, _pendingLine);
        }

        private static List<string> ReadPending(string file)
        {
            try
            {
                lock (_pendingLock)
                    return File.Exists(file) ? [.. File.ReadAllLines(file)] : [];
            }
            catch (Exception e)
            {
                Native.OS.LogException(e);
                return [];
            }
        }

        private static void RemovePending(string file, string line)
        {
            try
            {
                lock (_pendingLock)
                {
                    if (!File.Exists(file))
                        return;

                    var lines = new List<string>(File.ReadAllLines(file));
                    lines.Remove(line);
                    if (lines.Count > 0)
                        File.WriteAllLines(file, lines);
                    else
                        File.Delete(file);
                }
            }
            catch (Exception e)
            {
                Native.OS.LogException(e);
            }
        }

        /// <param name="line">[process id][tab][message of the stash]</param>
        private static bool IsRunning(string line)
        {
            var sep = line.IndexOf('\t');
            if (sep < 0 || !int.TryParse(line.AsSpan(0, sep), out var id))
                return false;

            if (id == Environment.ProcessId)
                return _pending.ContainsKey(line.Substring(sep + 1));

            try
            {
                using var self = Process.GetCurrentProcess();
                using var other = Process.GetProcessById(id);
                return other.ProcessName.Equals(self.ProcessName, StringComparison.Ordinal);
            }
            catch
            {
                return false;
            }
        }

        private class QueryStaged : Command
        {
            public QueryStaged(string repo)
            {
                WorkingDirectory = repo;
                Context = repo;
                Args = "diff --cached --raw --no-renames --no-ext-diff --ignore-submodules=none --abbrev=40 -z";
            }

            /// <returns>Null when it has failed</returns>
            public async Task<string> GetResultAsync()
            {
                var rs = await ReadToEndAsync().ConfigureAwait(false);
                return rs.IsSuccess ? rs.StdOut : null;
            }
        }

        /// <summary>
        ///     Both the commit and the branch.
        /// </summary>
        private static Task<string> ReadHeadAsync(string repo)
        {
            return new QueryRevisionByRefName(repo, "HEAD --symbolic-full-name HEAD").GetResultAsync();
        }

        private const string PENDING_FILE = "sourcegit.autostash";

        private static readonly ConcurrentDictionary<string, bool> _pending = new();
        private static readonly object _pendingLock = new();

        private string _repo = string.Empty;
        private Models.ICommandLog _log = null;
        private string _message = string.Empty;
        private string _head = string.Empty;
        private string _sha = string.Empty;
        private string _remaining = null;
        private string _staged = null;
        private string _pendingFile = null;
        private string _pendingLine = null;
    }
}
