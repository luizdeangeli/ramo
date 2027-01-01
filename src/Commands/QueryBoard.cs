using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     Reads the branches for the board, with the author of the last commit and the distance to the base branch.
    ///     Only reads: no reference, file nor configuration is changed.
    /// </summary>
    public class QueryBoard : Command
    {
        /// <summary>More branches than this are left out, the ones without recent commits first.</summary>
        public const int MaxRefs = 500;

        public record Result(string Base, List<Models.BoardRef> Refs, string MyEmail, string MyName, bool IsTruncated);

        public QueryBoard(string repo)
        {
            WorkingDirectory = repo;
            Context = repo;
            RaiseError = false;
        }

        /// <returns>Null when there is no branch to compare with, or when this git can't tell the distances (before 2.41).</returns>
        public async Task<Result> GetResultAsync()
        {
            Args = "for-each-ref --format=\"%(refname)%00%(symref)%00%(HEAD)\" refs/heads refs/remotes";
            var first = await ReadToEndAsync().ConfigureAwait(false);
            if (!first.IsSuccess)
                return null;

            var names = new List<(string, string)>();
            string current = null;
            foreach (var line in first.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split('\0');
                if (parts.Length < 3)
                    continue;

                names.Add((parts[0], parts[1]));
                if (parts[2] == "*")
                    current = parts[0];
            }

            var baseRef = Models.Board.PickBase(names, current);
            if (baseRef == null)
                return null;

            Args = $"for-each-ref --sort=-committerdate --count={MaxRefs + 1} --format=\"%(refname)%00%(objectname)%00%(authorname)%00%(authoremail)%00%(committerdate:unix)%00%(upstream)%00%(ahead-behind:{baseRef})%00%(HEAD)%00%(symref)%00%(subject)\" refs/heads refs/remotes";
            var second = await ReadToEndAsync().ConfigureAwait(false);
            if (!second.IsSuccess)
                return null;

            var refs = new List<Models.BoardRef>();
            foreach (var line in second.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split('\0', 10);
                if (parts.Length < 10)
                    continue;

                var distance = parts[6].Split(' ');
                if (distance.Length != 2 || !int.TryParse(distance[0], out var ahead) || !int.TryParse(distance[1], out var behind))
                    continue;

                ulong.TryParse(parts[4], out var time);
                refs.Add(new Models.BoardRef(parts[0], parts[1], parts[2], parts[3].Trim('<', '>'), time, parts[9], parts[5], ahead, behind, parts[7] == "*", parts[8].Length > 0));
            }

            var truncated = refs.Count > MaxRefs;
            if (truncated)
                refs.RemoveRange(MaxRefs, refs.Count - MaxRefs);

            Args = "config user.email";
            var email = await ReadToEndAsync().ConfigureAwait(false);
            Args = "config user.name";
            var name = await ReadToEndAsync().ConfigureAwait(false);
            return new Result(baseRef, refs, email.IsSuccess ? email.StdOut.Trim() : string.Empty, name.IsSuccess ? name.StdOut.Trim() : string.Empty, truncated);
        }
    }
}
