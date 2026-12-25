using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class QueryCommits : Command
    {
        public QueryCommits(string repo, string limits, bool markMerged = true)
        {
            WorkingDirectory = repo;
            Context = repo;
            Args = $"log --no-show-signature --decorate=full --format=%H%x00%P%x00%D%x00%aN±%aE%x00%at%x00%cN±%cE%x00%ct%x00%s {limits}";
            _markMerged = markMerged;
        }

        /// <summary>
        ///     The commits that have changed a file or a folder, whose name is not a pattern.
        /// </summary>
        public static QueryCommits OfPath(string repo, string revision, string path, int limit)
        {
            var query = new QueryCommits(repo, $"--date-order -n {limit} {revision} -- {path.Quoted()}", false);
            query.Args = $"--literal-pathspecs {query.Args}";
            return query;
        }

        public QueryCommits(string repo, string filter, Models.CommitSearchMethod method, bool onlyCurrentBranch)
        {
            var builder = new StringBuilder();
            builder.Append("log -1000 --date-order --no-show-signature --decorate=full --format=%H%x00%P%x00%D%x00%aN±%aE%x00%at%x00%cN±%cE%x00%ct%x00%s ");

            if (!onlyCurrentBranch)
                builder.Append("--branches --remotes ");

            if (method == Models.CommitSearchMethod.ByAuthor)
            {
                builder.Append("-i --author=").Append(filter.Quoted());
            }
            else if (method == Models.CommitSearchMethod.ByMessage)
            {
                var words = filter.Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);
                foreach (var word in words)
                    builder.Append("--grep=").Append(word.Trim().Quoted()).Append(' ');
                builder.Append("--all-match -i");
            }
            else if (method == Models.CommitSearchMethod.ByPath)
            {
                builder.Append("-- ").Append(filter.Quoted());
            }
            else
            {
                builder.Append("-G").Append(filter.Quoted());
            }

            WorkingDirectory = repo;
            Context = repo;
            Args = builder.ToString();
            _markMerged = false;
        }

        public async Task<List<Models.Commit>> GetResultAsync()
        {
            var commits = new List<Models.Commit>();
            Error = string.Empty;

            try
            {
                using var proc = new Process();
                proc.StartInfo = CreateGitStartInfo(true);
                proc.Start();

                // The process ends when it's canceled, and so does the output.
                await using var stop = CancellationToken.Register(() => _ = Native.OS.StopProcessAsync(proc));

                var stderr = proc.StandardError.ReadToEndAsync();
                var findHead = false;
                while (await proc.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line)
                {
                    var parts = line.Split('\0');
                    if (parts.Length != 8)
                        continue;

                    var commit = new Models.Commit() { SHA = parts[0] };
                    commit.ParseParents(parts[1]);
                    commit.ParseDecorators(parts[2]);
                    commit.Author = Models.User.FindOrAdd(parts[3]);
                    commit.AuthorTime = ulong.Parse(parts[4]);
                    commit.Committer = Models.User.FindOrAdd(parts[5]);
                    commit.CommitterTime = ulong.Parse(parts[6]);
                    commit.Subject = parts[7];
                    commits.Add(commit);

                    if (!findHead && commit.IsMerged)
                        findHead = true;
                }

                await proc.WaitForExitAsync().ConfigureAwait(false);
                if (CancellationToken.IsCancellationRequested)
                    return [];

                var err = await stderr.ConfigureAwait(false);
                if (proc.ExitCode != 0 && !await new QueryIsUnborn(WorkingDirectory).GetResultAsync().ConfigureAwait(false))
                    Error = string.IsNullOrWhiteSpace(err) ? $"git log: {proc.ExitCode}" : err.Trim();

                if (_markMerged && !findHead && commits.Count > 0)
                {
                    var set = await new QueryCurrentBranchCommitHashes(WorkingDirectory, commits[^1].CommitterTime)
                        .GetResultAsync()
                        .ConfigureAwait(false);

                    foreach (var c in commits)
                    {
                        if (set.Contains(c.SHA))
                        {
                            c.IsMerged = true;
                            break;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Error = e.Message;
            }

            return commits;
        }

        /// <summary>
        ///     Marks the ancestors of the commits that are already known to be in the current branch.
        /// </summary>
        public static void PropagateMerged(List<Models.Commit> commits)
        {
            var merged = new HashSet<string>();
            foreach (var c in commits)
            {
                if (merged.Remove(c.SHA))
                    c.IsMerged = true;

                if (c.IsMerged)
                {
                    foreach (var p in c.Parents)
                        merged.Add(p);
                }
            }
        }

        /// <summary>
        ///     Before the first commit, `HEAD` can't be read, and this is not a failure.
        /// </summary>
        private class QueryIsUnborn : Command
        {
            public QueryIsUnborn(string repo)
            {
                WorkingDirectory = repo;
                Context = repo;
                Args = "show-ref --quiet --verify HEAD";
            }

            public async Task<bool> GetResultAsync()
            {
                // `HEAD` names a branch that doesn't exist yet.
                if ((await ReadToEndAsync().ConfigureAwait(false)).IsSuccess)
                    return false;

                Args = "symbolic-ref --quiet HEAD";
                return (await ReadToEndAsync().ConfigureAwait(false)).IsSuccess;
            }
        }

        private bool _markMerged = false;
    }
}
