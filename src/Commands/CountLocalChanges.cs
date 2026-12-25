using System;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class CountLocalChanges : Command
    {
        public CountLocalChanges(string repo, bool includeUntracked)
        {
            var option = includeUntracked ? "-uall" : "-uno";
            WorkingDirectory = repo;
            Context = repo;
            Args = $"--no-optional-locks status {option} --ignore-submodules=all --porcelain";
        }

        /// <returns>The state of each changed file, or null when it's not known</returns>
        public async Task<string> GetStatusAsync()
        {
            var rs = await ReadToEndAsync().ConfigureAwait(false);
            return rs.IsSuccess ? rs.StdOut : null;
        }

        public async Task<int> GetResultAsync()
        {
            var rs = await ReadToEndAsync().ConfigureAwait(false);
            if (rs.IsSuccess)
            {
                var lines = rs.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
                return lines.Length;
            }

            return 0;
        }
    }
}
