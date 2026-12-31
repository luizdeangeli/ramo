using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class QueryRecoveryLog : Command
    {
        public QueryRecoveryLog(string repo)
        {
            WorkingDirectory = repo;
            Context = repo;
            AllowPrompt = false;
            Args = "reflog show --no-show-signature --no-color --date=unix --format=%H%x09%gD -n 200 HEAD";
        }

        public async Task<List<Models.OperationEntry>> GetResultAsync()
        {
            var result = await ReadToEndAsync().ConfigureAwait(false);
            if (!result.IsSuccess)
                return null;

            var entries = new List<Models.OperationEntry>();
            foreach (var line in result.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.TrimEnd('\r').Split('\t');
                if (parts.Length != 2 || !Models.OperationJournal.IsCommitId(parts[0]) ||
                    !parts[1].StartsWith("HEAD@{", StringComparison.Ordinal) || !parts[1].EndsWith('}') ||
                    !long.TryParse(parts[1].AsSpan(6, parts[1].Length - 7), out var seconds) ||
                    seconds < 0 || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
                    return null;

                entries.Add(new Models.OperationEntry
                {
                    Kind = Models.OperationKind.Reflog,
                    Before = parts[0],
                    Reference = $"HEAD@{{{entries.Count}}}",
                    Time = DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime,
                });
            }
            return entries;
        }
    }
}
