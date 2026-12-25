using System;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class DoesBranchExistOnRemote : Command
    {
        public DoesBranchExistOnRemote(string repo, Models.Remote remote, Models.Branch branch)
        {
            WorkingDirectory = repo;
            SSHKey = remote.PrivateSSHKey;
            RaiseError = false;
            _ref = $"refs/heads/{branch.Name}";
            Args = $"ls-remote {remote.Name} {_ref.Quoted()}";
        }

        /// <returns>Null when the remote could not be asked, which doesn't mean that the branch is not there</returns>
        public async Task<bool?> GetResultAsync()
        {
            var rs = await ReadToEndAsync().ConfigureAwait(false);
            if (!rs.IsSuccess)
            {
                Error = Models.Remote.HidePassword(rs.StdErr.Trim());
                return null;
            }

            // The pattern also matches names that end with it.
            return Array.Exists(rs.StdOut.Split('\n'), x => x.TrimEnd().EndsWith($"\t{_ref}", StringComparison.Ordinal));
        }

        private readonly string _ref;
    }
}
