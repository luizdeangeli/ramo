using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    /// <summary>
    ///     Deletes branches one by one and keeps the result of each one, since some may fail.
    /// </summary>
    public class BranchRemoval
    {
        public bool HasDeleted => _deleted.Count > 0;

        public BranchRemoval(Repository repo, bool force, CommandLog log)
        {
            _repo = repo;
            _force = force;
            _log = log;
        }

        public async Task<bool> DeleteAsync(Models.Branch branch)
        {
            var error = branch.IsLocal ? await DeleteLocalAsync(branch) : await DeleteRemoteAsync(branch);
            if (error != null)
            {
                error = error.Trim();
                _failed.Add($"{branch.FriendlyName}: {(error.Length > 0 ? error : App.Text("BranchRemoval.NoReason"))}");
                return false;
            }

            _deleted.Add(branch.FriendlyName);
            _repo.UIStates.RemoveHistoryFilter(branch.FullName, branch.IsLocal ? Models.FilterType.LocalBranch : Models.FilterType.RemoteBranch);
            return true;
        }

        /// <summary>
        ///     Shows what was and what wasn't deleted. There is nothing to say when everything was.
        /// </summary>
        public void Report()
        {
            if (_failed.Count == 0)
                return;

            var builder = new StringBuilder();
            builder.Append(App.Text("BranchRemoval.Failed", _failed.Count)).Append('\n').AppendJoin('\n', _failed);
            if (_deleted.Count > 0)
                builder.Append("\n\n").Append(App.Text("BranchRemoval.Deleted", _deleted.Count)).Append('\n').AppendJoin('\n', _deleted);

            _repo.SendNotification(builder.ToString(), true);
        }

        /// <returns>Null when it was deleted, or the reason</returns>
        private async Task<string> DeleteLocalAsync(Models.Branch branch)
        {
            var cmd = new Commands.Branch(_repo.FullPath, branch.Name) { RaiseError = false }.Use(_log);
            var deleted = await _repo.Journal.RunAsync(Models.OperationKind.DeleteBranch, cmd,
                () => cmd.DeleteLocalAsync(_force), branch.FullName);
            return deleted ? null : cmd.Error;
        }

        private async Task<string> DeleteRemoteAsync(Models.Branch branch)
        {
            var remote = _repo.Remotes.Find(x => x.Name.Equals(branch.Remote, StringComparison.Ordinal));
            if (remote != null)
            {
                var query = new Commands.DoesBranchExistOnRemote(_repo.FullPath, remote, branch).Use(_log);
                var exists = await query.GetResultAsync();
                if (exists == null)
                    return App.Text("BranchRemoval.Unknown", query.Error);

                if (exists == true)
                {
                    var push = new Commands.Push(_repo.FullPath, remote, branch, branch.Head) { RaiseError = false }.Use(_log);
                    if (await push.ExecAsync())
                        return null;

                    // It has commits that were not here when the user has decided.
                    if (push.Error.Contains("(stale info)", StringComparison.Ordinal))
                        return App.Text("BranchRemoval.RemoteChanged");

                    // The connection may have been lost after the remote had deleted it.
                    exists = await query.GetResultAsync();
                    if (exists == null)
                        return App.Text("BranchRemoval.Uncertain", push.Error);
                    if (exists == true)
                        return push.Error;
                }
            }

            // It only exists here.
            var cmd = new Commands.Branch(_repo.FullPath, branch.Name) { RaiseError = false }.Use(_log);
            return await cmd.DeleteRemoteAsync(branch.Remote, _force) ? null : cmd.Error;
        }

        private readonly Repository _repo;
        private readonly bool _force;
        private readonly CommandLog _log;
        private readonly List<string> _deleted = [];
        private readonly List<string> _failed = [];
    }
}
