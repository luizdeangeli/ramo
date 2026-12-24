using System;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     Resolves a text typed by the user (hash, branch, tag, `HEAD~2`...) to the hash of a commit.
    /// </summary>
    public class VerifyRevision : Command
    {
        public VerifyRevision(string repo, string revision)
        {
            WorkingDirectory = repo;
            Context = repo;

            _isValid = !string.IsNullOrWhiteSpace(revision) &&
                !revision.StartsWith('-') &&
                !revision.Contains('"') &&
                !revision.Contains('\\');

            Args = $"rev-parse --verify --quiet {(revision + "^{commit}").Quoted()}";
        }

        public async Task<string> GetResultAsync()
        {
            if (!_isValid)
                return null;

            var rs = await ReadToEndAsync().ConfigureAwait(false);
            var sha = rs.StdOut?.Trim();
            return rs.IsSuccess && !string.IsNullOrEmpty(sha) && !sha.Contains('\n', StringComparison.Ordinal) ? sha : null;
        }

        private readonly bool _isValid;
    }
}
