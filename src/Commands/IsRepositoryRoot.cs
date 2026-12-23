using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     Tests whether the folder is the root of a repository, not just a folder inside of one.
    /// </summary>
    public class IsRepositoryRoot : Command
    {
        public IsRepositoryRoot(string path)
        {
            WorkingDirectory = path;
            Args = "rev-parse --show-prefix";
        }

        public async Task<bool> GetResultAsync()
        {
            if (await new IsBareRepository(WorkingDirectory).GetResultAsync().ConfigureAwait(false))
                return true;

            var rs = await ReadToEndAsync().ConfigureAwait(false);

            // An untrusted repository is reported as an error. Let the caller handle it as usual.
            if (!rs.IsSuccess)
                return Models.SafeDirectories.IsUntrustedRepository(rs.StdErr);

            return string.IsNullOrWhiteSpace(rs.StdOut);
        }
    }
}
