using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     Files that git has no copy of go to the trash, and folders are never deleted. Everything is checked before the first change,
    ///     and every operation stops at the first failure.
    /// </summary>
    public static class Discard
    {
        /// <summary>
        ///     Discard all local changes (unstaged & staged)
        /// </summary>
        public static async Task<Models.DiscardResult> AllAsync(string repo, DiscardPreview preview, bool includeModified, bool includeUntracked, bool includeIgnored, Models.ICommandLog log)
        {
            var query = new QueryLocalChanges(repo);
            var changes = await query.GetResultAsync().ConfigureAwait(false);
            if (!string.IsNullOrEmpty(query.Error))
                return new() { Status = Models.DiscardStatus.StateUnknown, Error = query.Error };

            var toTrash = new HashSet<string>();
            var restores = new List<string>();
            var kept = new List<string>();
            foreach (var c in changes)
            {
                var isUntracked = c.WorkTree == Models.ChangeState.Untracked;
                if (isUntracked ? !includeUntracked : !includeModified)
                    continue;

                if (!IsNameSupported(c))
                    return new() { Status = Models.DiscardStatus.UnsupportedName, Path = c.Path };

                // `git reset --hard` deletes the files that are not in the last commit.
                if (isUntracked || IsNew(c))
                {
                    if (IsRealDirectory(repo, c.Path))
                        kept.Add(c.Path);
                    else
                        toTrash.Add(c.Path);

                    if (!IsRenamed(c))
                        continue;

                    // The renamed file goes back to its old place, where there can be another one now.
                    if (!IsRealDirectory(repo, c.OriginalPath))
                        toTrash.Add(c.OriginalPath);
                    restores.Add(c.OriginalPath);
                }
                else if (c.IsSubmoduleInHead)
                {
                    // Git keeps the folder of the submodule as it is.
                    continue;
                }
                else
                {
                    // It is not tracked anymore, but the file on the disk is still the one of the user.
                    if (c.Index == Models.ChangeState.Deleted)
                    {
                        if (!IsRealDirectory(repo, c.Path))
                            toTrash.Add(c.Path);
                    }
                    else if (!preview.IsSame(repo, c.Path))
                    {
                        return new() { Status = Models.DiscardStatus.Outdated, Path = c.Path };
                    }

                    restores.Add(c.Path);
                }
            }

            foreach (var path in restores)
            {
                if (FindParentObstacle(repo, path) is { } obstacle)
                    toTrash.Add(obstacle);
                else if (IsRealDirectory(repo, path) && !IsAllInTrash(repo, path, toTrash))
                    return new() { Status = Models.DiscardStatus.Blocked, Path = path };
            }

            // Before the other steps, because they can remove or change the `.gitignore` that tells which files are ignored.
            if (includeIgnored && !await new Clean(repo, Models.CleanMode.OnlyIgnoredFiles).Use(log).ExecAsync().ConfigureAwait(false))
                return new() { Status = Models.DiscardStatus.GitFailed };

            var rs = MoveToTrash(repo, toTrash, log);
            if (!rs.IsSuccess)
                return rs;

            // With `submodule.recurse`, git would also discard the changes inside the submodules, which are not in the list.
            if (includeModified && !await new Reset(repo, "", "--hard --no-recurse-submodules").Use(log).ExecAsync().ConfigureAwait(false))
                return new() { Status = Models.DiscardStatus.GitFailed, Trashed = rs.Trashed };

            return new() { Trashed = rs.Trashed, Kept = kept };
        }

        /// <summary>
        ///     Discard selected changes (only unstaged).
        /// </summary>
        public static async Task<Models.DiscardResult> ChangesAsync(string repo, List<Models.Change> changes, DiscardPreview preview, Models.ICommandLog log)
        {
            var query = new QueryLocalChanges(repo);
            var latest = new Dictionary<string, Models.Change>();
            foreach (var c in await query.GetResultAsync().ConfigureAwait(false))
                latest[c.Path] = c;

            if (!string.IsNullOrEmpty(query.Error))
                return new() { Status = Models.DiscardStatus.StateUnknown, Error = query.Error };

            var toTrash = new HashSet<string>();
            var restores = new List<string>();
            foreach (var selected in changes)
            {
                if (!IsNameSupported(selected))
                    return new() { Status = Models.DiscardStatus.UnsupportedName, Path = selected.Path };

                if (!latest.TryGetValue(selected.Path, out var c) || c.WorkTree != selected.WorkTree)
                    return new() { Status = Models.DiscardStatus.Outdated, Path = selected.Path };

                if (c.WorkTree is Models.ChangeState.Untracked or Models.ChangeState.Added or Models.ChangeState.Renamed or Models.ChangeState.Copied)
                {
                    if (IsRealDirectory(repo, c.Path))
                        return new() { Status = Models.DiscardStatus.NestedRepository, Path = c.Path };

                    toTrash.Add(c.Path);
                    if (c.WorkTree == Models.ChangeState.Renamed)
                        restores.Add(c.OriginalPath);
                }
                else if (!preview.IsSame(repo, c.Path))
                {
                    return new() { Status = Models.DiscardStatus.Outdated, Path = c.Path };
                }
                else
                {
                    restores.Add(c.Path);
                }
            }

            foreach (var path in restores)
            {
                if (FindParentObstacle(repo, path) is { } obstacle)
                {
                    if (!toTrash.Contains(obstacle))
                        return new() { Status = Models.DiscardStatus.Blocked, Path = obstacle };
                }
                else if (IsRealDirectory(repo, path))
                {
                    if (latest.TryGetValue(path, out var c) && c.IsSubmoduleInIndex && IsRepository(repo, path))
                    {
                        // Git discards the changes inside the submodule too, but they are not in the list.
                        if (!await new SubmoduleStatus(repo, path).IsCleanAsync().ConfigureAwait(false))
                            return new() { Status = Models.DiscardStatus.DirtySubmodule, Path = path };
                    }
                    else if (!IsAllInTrash(repo, path, toTrash))
                    {
                        return new() { Status = Models.DiscardStatus.Blocked, Path = path };
                    }
                }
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
            var tracked = new List<string>();
            foreach (var c in files)
            {
                if (!IsNameSupported(c))
                    return new() { Status = Models.DiscardStatus.UnsupportedName, Path = c.Path };

                // It can be a submodule, and `git rm` would delete the changes inside it.
                if (IsRealDirectory(repo, c.Path))
                    return new() { Status = Models.DiscardStatus.NestedRepository, Path = c.Path };

                if (c.WorkTree != Models.ChangeState.Untracked)
                    tracked.Add(c.Path);
            }

            var rs = MoveToTrash(repo, files.ConvertAll(x => x.Path), log);
            if (!rs.IsSuccess || tracked.Count == 0)
                return rs;

            var succ = await new Remove(repo, tracked).Use(log).ExecAsync().ConfigureAwait(false);
            return succ ? rs : new() { Status = Models.DiscardStatus.GitFailed, Trashed = rs.Trashed };
        }

        /// <summary>
        ///     The last commit does not have this file.
        /// </summary>
        private static bool IsNew(Models.Change c)
        {
            return c.Index is Models.ChangeState.Added or Models.ChangeState.Renamed or Models.ChangeState.Copied ||
                c.WorkTree is Models.ChangeState.Added or Models.ChangeState.Renamed or Models.ChangeState.Copied ||
                c.ConflictReason is Models.ConflictReason.AddedByThem or Models.ConflictReason.DeletedByUs;
        }

        private static bool IsRenamed(Models.Change c)
        {
            return c.Index == Models.ChangeState.Renamed || c.WorkTree == Models.ChangeState.Renamed;
        }

        /// <summary>
        ///     A name that is not valid UTF-8 is read with replacement characters, and does not lead to the file anymore.
        /// </summary>
        private static bool IsNameSupported(Models.Change c)
        {
            return !c.Path.Contains('\uFFFD') && !(c.OriginalPath ?? string.Empty).Contains('\uFFFD');
        }

        /// <summary>
        ///     A file or a link in the place of one of the parent folders. Git would delete it to restore the path, and through a link
        ///     the path leads to a file that can be outside the repository.
        /// </summary>
        private static string FindParentObstacle(string repo, string path)
        {
            for (var end = path.IndexOf('/'); end > 0 && end < path.Length - 1; end = path.IndexOf('/', end + 1))
            {
                var parent = path[..end];
                var info = new FileInfo(Native.OS.GetAbsPath(repo, parent));
                if (info.Exists || info.LinkTarget != null)
                    return parent;
            }

            return null;
        }

        private static bool IsAllInTrash(string repo, string dir, HashSet<string> toTrash)
        {
            foreach (var entry in new DirectoryInfo(Native.OS.GetAbsPath(repo, dir.TrimEnd('/'))).EnumerateFileSystemInfos())
            {
                var path = $"{dir.TrimEnd('/')}/{entry.Name}";
                var isInTrash = entry is DirectoryInfo { LinkTarget: null } ? IsAllInTrash(repo, path, toTrash) : toTrash.Contains(path);
                if (!isInTrash)
                    return false;
            }

            return true;
        }

        private static bool IsRepository(string repo, string path)
        {
            return Path.Exists(Path.Combine(Native.OS.GetAbsPath(repo, path), ".git"));
        }

        private class SubmoduleStatus : Command
        {
            public SubmoduleStatus(string repo, string submodule)
            {
                WorkingDirectory = Native.OS.GetAbsPath(repo, submodule);
                Context = repo;
                Args = "--no-optional-locks status --porcelain -uall --ignore-submodules=none";
            }

            public async Task<bool> IsCleanAsync()
            {
                var rs = await ReadToEndAsync().ConfigureAwait(false);
                return rs.IsSuccess && string.IsNullOrWhiteSpace(rs.StdOut);
            }
        }

        /// <summary>
        ///     Git lists files. A directory is in the list only when it is a submodule, another repository, or took the place of a file.
        /// </summary>
        private static bool IsRealDirectory(string repo, string path)
        {
            var info = new DirectoryInfo(Native.OS.GetAbsPath(repo, path.TrimEnd('/')));
            return info.Exists && info.LinkTarget == null;
        }

        private static Models.DiscardResult MoveToTrash(string repo, IEnumerable<string> paths, Models.ICommandLog log)
        {
            var count = 0;
            foreach (var path in paths)
            {
                // Through a link, it would be a file of another folder.
                if (FindParentObstacle(repo, path) != null)
                    continue;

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
