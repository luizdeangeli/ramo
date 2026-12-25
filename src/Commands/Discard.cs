using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     Untracked files go to the trash, because git has no copy of them. Every operation stops at the first failure.
    /// </summary>
    public static class Discard
    {
        /// <summary>
        ///     Discard all local changes (unstaged & staged)
        /// </summary>
        public static async Task<Models.DiscardResult> AllAsync(string repo, bool includeModified, bool includeUntracked, bool includeIgnored, Models.ICommandLog log)
        {
            var query = new QueryLocalChanges(repo);
            var changes = await query.GetResultAsync().ConfigureAwait(false);
            if (!string.IsNullOrEmpty(query.Error))
                return new() { Status = Models.DiscardStatus.StateUnknown, Error = query.Error };

            // Before the other steps, because they can remove or change the `.gitignore` that tells which files are ignored.
            if (includeIgnored && !await new Clean(repo, Models.CleanMode.OnlyIgnoredFiles).Use(log).ExecAsync().ConfigureAwait(false))
                return new() { Status = Models.DiscardStatus.GitFailed };

            var toTrash = new List<string>();
            var kept = new List<string>();
            foreach (var c in changes)
            {
                // `git reset --hard` deletes the files that were added, but not committed.
                var isUntracked = c.WorkTree == Models.ChangeState.Untracked;
                var isAdded = c.Index == Models.ChangeState.Added || c.WorkTree == Models.ChangeState.Added;
                if (isUntracked ? !includeUntracked : !(isAdded && includeModified))
                    continue;

                if (IsRealDirectory(repo, c.Path))
                    kept.Add(c.Path);
                else
                    toTrash.Add(c.Path);
            }

            var rs = MoveToTrash(repo, toTrash, log);
            if (!rs.IsSuccess)
                return rs;

            if (includeModified && !await new Reset(repo, "", "--hard").Use(log).ExecAsync().ConfigureAwait(false))
                return new() { Status = Models.DiscardStatus.GitFailed, Trashed = rs.Trashed };

            return new() { Trashed = rs.Trashed, Kept = kept };
        }

        /// <summary>
        ///     Discard selected changes (only unstaged).
        /// </summary>
        public static async Task<Models.DiscardResult> ChangesAsync(string repo, List<Models.Change> changes, Models.ICommandLog log)
        {
            var query = new QueryLocalChanges(repo);
            var latest = new Dictionary<string, Models.ChangeState>();
            foreach (var c in await query.GetResultAsync().ConfigureAwait(false))
                latest[c.Path] = c.WorkTree;

            if (!string.IsNullOrEmpty(query.Error))
                return new() { Status = Models.DiscardStatus.StateUnknown, Error = query.Error };

            // Checks everything before the first change.
            var toTrash = new List<string>();
            var restores = new List<string>();
            foreach (var c in changes)
            {
                if (!latest.TryGetValue(c.Path, out var state) || state != c.WorkTree)
                    return new() { Status = Models.DiscardStatus.Outdated, Path = c.Path };

                if (c.WorkTree is not (Models.ChangeState.Untracked or Models.ChangeState.Added))
                    restores.Add(c.Path);
                else if (IsRealDirectory(repo, c.Path))
                    return new() { Status = Models.DiscardStatus.NestedRepository, Path = c.Path };
                else
                    toTrash.Add(c.Path);
            }

            var rs = MoveToTrash(repo, toTrash, log);
            if (!rs.IsSuccess)
                return rs;

            var succ = await PathspecFile.UseAsync(restores, file => new Restore(repo, file).Use(log).ExecAsync()).ConfigureAwait(false);
            return succ ? rs : new() { Status = Models.DiscardStatus.GitFailed, Trashed = rs.Trashed };
        }

        /// <summary>
        ///     Deletes files of the working tree. The ones tracked by git are also removed from the index.
        /// </summary>
        public static async Task<Models.DiscardResult> RemoveAsync(string repo, List<Models.Change> files, Models.ICommandLog log)
        {
            var toTrash = new List<string>();
            var tracked = new List<string>();
            foreach (var c in files)
            {
                var isUntracked = c.WorkTree == Models.ChangeState.Untracked;
                if (!isUntracked)
                    tracked.Add(c.Path);

                if (!IsRealDirectory(repo, c.Path))
                    toTrash.Add(c.Path);
                else if (isUntracked)
                    return new() { Status = Models.DiscardStatus.NestedRepository, Path = c.Path };
            }

            var rs = MoveToTrash(repo, toTrash, log);
            if (!rs.IsSuccess || tracked.Count == 0)
                return rs;

            var succ = await new Remove(repo, tracked).Use(log).ExecAsync().ConfigureAwait(false);
            return succ ? rs : new() { Status = Models.DiscardStatus.GitFailed, Trashed = rs.Trashed };
        }

        /// <summary>
        ///     Git lists each untracked file. A directory is in the list only when it is another repository.
        /// </summary>
        private static bool IsRealDirectory(string repo, string path)
        {
            var info = new DirectoryInfo(Native.OS.GetAbsPath(repo, path.TrimEnd('/')));
            return info.Exists && info.LinkTarget == null;
        }

        private static Models.DiscardResult MoveToTrash(string repo, List<string> paths, Models.ICommandLog log)
        {
            var count = 0;
            foreach (var path in paths)
            {
                var file = new FileInfo(Native.OS.GetAbsPath(repo, path));
                if (!file.Exists && file.LinkTarget == null)
                    continue;

                try
                {
                    Native.Trash.MoveFile(file.FullName);
                    count++;
                    log?.AppendLine($"Trash: {path}");
                }
                catch (Exception e)
                {
                    return new() { Status = Models.DiscardStatus.TrashFailed, Path = path, Error = e.Message, Trashed = count };
                }

                RemoveEmptyParents(repo, path);
            }

            return new() { Trashed = count };
        }

        /// <summary>
        ///     Git does not track directories, so the empty ones would be left behind without being shown anywhere.
        /// </summary>
        private static void RemoveEmptyParents(string repo, string path)
        {
            try
            {
                for (var dir = Path.GetDirectoryName(path); !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
                {
                    var fullPath = Native.OS.GetAbsPath(repo, dir);
                    if (Directory.GetFileSystemEntries(fullPath).Length > 0)
                        break;

                    Directory.Delete(fullPath);
                }
            }
            catch (Exception)
            {
                // An empty directory does no harm.
            }
        }
    }
}
