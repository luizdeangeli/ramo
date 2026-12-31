using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     The local branches that the current one was built on: they point to commits that it has and the base doesn't.
    ///     A rebase without `--update-refs` leaves them behind, pointing to the old commits.
    /// </summary>
    public class QueryStack : Command
    {
        public QueryStack(string repo, string head, string onto)
        {
            WorkingDirectory = repo;
            Context = repo;
            RaiseError = false;
            _valid = Models.OperationJournal.IsCommitId(head) && Models.OperationJournal.IsCommitId(onto);
            _onto = onto;
            Args = $"for-each-ref --format=%(refname:short) --merged {head} --no-merged {onto} refs/heads";
        }

        /// <param name="current">The branch being rebased, which is not part of the answer.</param>
        /// <returns>The names, from the closest to the base to the closest to the current branch.</returns>
        public async Task<List<string>> GetResultAsync(string current)
        {
            var stack = new List<(string Name, int Distance)>();
            if (!_valid)
                return [];

            var rs = await ReadToEndAsync().ConfigureAwait(false);
            if (!rs.IsSuccess)
                return [];

            foreach (var line in rs.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var name = line.Trim();
                if (name.Equals(current, StringComparison.Ordinal) || !Models.RefName.IsValidBranchName(name))
                    continue;

                Args = $"rev-list --count {_onto}..refs/heads/{name}";
                var count = await ReadToEndAsync().ConfigureAwait(false);
                stack.Add((name, count.IsSuccess && int.TryParse(count.StdOut.Trim(), out var distance) ? distance : int.MaxValue));
            }

            stack.Sort((l, r) => l.Distance != r.Distance ? l.Distance.CompareTo(r.Distance) : string.CompareOrdinal(l.Name, r.Name));
            return stack.ConvertAll(x => x.Name);
        }

        private readonly bool _valid;
        private readonly string _onto;
    }
}
