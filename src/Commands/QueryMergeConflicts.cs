using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     Tells, without touching the working tree nor any branch, which files would conflict in a merge of two commits.
    /// </summary>
    public class QueryMergeConflicts : Command
    {
        public QueryMergeConflicts(string repo, string ours, string theirs)
        {
            WorkingDirectory = repo;
            Context = repo;
            RaiseError = false;
            _valid = Models.OperationJournal.IsCommitId(ours) && Models.OperationJournal.IsCommitId(theirs);
            Args = $"merge-tree --write-tree --name-only --no-messages {ours} {theirs}";
        }

        /// <returns>The files in conflict, empty when there is none. Null when it's not possible to know.</returns>
        public async Task<List<string>> GetResultAsync()
        {
            // A git that is too old for this fails, and the answer is the same: not known.
            if (!_valid)
                return null;

            try
            {
                var rs = await ReadToEndAsync().ConfigureAwait(false);
                if (rs.IsSuccess)
                    return [];

                // With conflicts, it ends with 1 and writes the tree and then the files. Any other failure writes nothing here.
                var lines = rs.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length < 2 || !Models.OperationJournal.IsCommitId(lines[0].Trim()))
                    return null;

                var files = new List<string>();
                for (var i = 1; i < lines.Length; i++)
                {
                    if (!files.Contains(lines[i]))
                        files.Add(lines[i]);
                }

                return files;
            }
            catch
            {
                return null;
            }
        }

        private readonly bool _valid;
    }
}
