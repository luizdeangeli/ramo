using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     A pull canceled while git writes the files leaves them behind, but the branch doesn't move. The new ones block the next
    ///     pull, and nothing tells where they came from.
    /// </summary>
    public class PullLeftovers
    {
        public static async Task<PullLeftovers> CaptureAsync(string repo)
        {
            return new PullLeftovers()
            {
                _repo = repo,
                _before = await new Query(repo, STATUS).GetEntriesAsync().ConfigureAwait(false),
            };
        }

        /// <returns>The files that have changed since the capture and that are part of what was being pulled</returns>
        public async Task<List<string>> FindAsync()
        {
            var after = await new Query(_repo, STATUS).GetEntriesAsync().ConfigureAwait(false);
            if (_before == null || after == null)
                return [];

            after.ExceptWith(_before);
            if (after.Count == 0)
                return [];

            // The user may have changed other files in the meantime.
            var pulled = await new Query(_repo, "diff --name-only -z --no-renames --no-ext-diff HEAD FETCH_HEAD --").GetEntriesAsync().ConfigureAwait(false);
            if (pulled == null)
                return [];

            var found = new List<string>();
            foreach (var entry in after)
            {
                // <XY> <path>
                if (entry.Length > 3 && pulled.Contains(entry.Substring(3)))
                    found.Add(entry.Substring(3));
            }

            found.Sort(StringComparer.Ordinal);
            return found;
        }

        private class Query : Command
        {
            public Query(string repo, string args)
            {
                WorkingDirectory = repo;
                Context = repo;
                Args = args;
            }

            /// <returns>Null when it has failed</returns>
            public async Task<HashSet<string>> GetEntriesAsync()
            {
                var rs = await ReadToEndAsync().ConfigureAwait(false);
                return rs.IsSuccess ? [.. rs.StdOut.Split('\0', StringSplitOptions.RemoveEmptyEntries)] : null;
            }
        }

        private const string STATUS = "--no-optional-locks status -uall --ignore-submodules=all --no-renames --porcelain -z";

        private string _repo = string.Empty;
        private HashSet<string> _before = null;
    }
}
