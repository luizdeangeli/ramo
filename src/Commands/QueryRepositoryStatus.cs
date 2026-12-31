using System;
using System.IO;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class QueryRepositoryStatus : Command
    {
        public QueryRepositoryStatus(string repo)
        {
            WorkingDirectory = repo;
            RaiseError = false;
            AllowPrompt = false;
            LocalOnly = true;
        }

        public async Task<Models.RepositoryStatus> GetResultAsync()
        {
            // A removed .git must not silently turn this row into its parent's repository.
            if (!Path.Exists(Path.Combine(WorkingDirectory, ".git")))
            {
                if (!File.Exists(Path.Combine(WorkingDirectory, "HEAD")))
                    return null;

                Args = "--git-dir=. rev-parse --is-bare-repository";
                var bare = await ReadToEndAsync().ConfigureAwait(false);
                return bare.IsSuccess && bare.StdOut.Trim() == "true" ? new Models.RepositoryStatus { IsBare = true } : null;
            }

            Args = "--no-optional-locks status --porcelain=v2 -b --ahead-behind -uall --ignore-submodules=dirty";
            var result = await ReadToEndAsync().ConfigureAwait(false);
            if (!result.IsSuccess)
                return null;

            var status = new Models.RepositoryStatus();
            string oid = null;
            foreach (var line in result.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith("# branch.oid ", StringComparison.Ordinal))
                    oid = line[13..];
                else if (line.StartsWith("# branch.head ", StringComparison.Ordinal))
                    status.CurrentBranch = line[14..];
                else if (line.StartsWith("# branch.upstream ", StringComparison.Ordinal))
                    status.Upstream = line[18..];
                else if (line.StartsWith("# branch.ab ", StringComparison.Ordinal))
                {
                    var counts = line[12..].Split(' ');
                    if (counts.Length != 2 || !counts[0].StartsWith('+') || !counts[1].StartsWith('-') ||
                        !int.TryParse(counts[0].AsSpan(1), out var ahead) || !int.TryParse(counts[1].AsSpan(1), out var behind))
                        return null;

                    status.HasTrackingCounts = true;
                    status.Ahead = ahead;
                    status.Behind = behind;
                }
                else if (!line.StartsWith("# ", StringComparison.Ordinal))
                {
                    status.LocalChanges++;
                    if (line.StartsWith("u ", StringComparison.Ordinal))
                        status.Conflicts++;
                }
            }

            if (string.IsNullOrEmpty(oid) || string.IsNullOrEmpty(status.CurrentBranch))
                return null;

            if (status.CurrentBranch == "(detached)")
            {
                status.IsDetached = true;
                status.CurrentBranch = oid[..Math.Min(10, oid.Length)];
            }

            var gitDir = Path.Combine(WorkingDirectory, ".git");
            if (File.Exists(gitDir))
            {
                Args = "rev-parse --absolute-git-dir";
                var dir = await ReadToEndAsync().ConfigureAwait(false);
                if (!dir.IsSuccess)
                    return null;
                gitDir = dir.StdOut.TrimEnd('\r', '\n');
            }
            status.Operation = Models.PanelDiagnosis.PendingOperation(gitDir);
            return status;
        }
    }
}
