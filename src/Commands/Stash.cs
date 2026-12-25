using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class Stash : Command
    {
        public Stash(string repo)
        {
            WorkingDirectory = repo;
            Context = repo;
        }

        public async Task<bool> PushAsync(string message, bool includeUntracked = true, bool keepIndex = false)
        {
            var builder = new StringBuilder();
            builder.Append("stash push ");
            if (includeUntracked)
                builder.Append("--include-untracked ");
            if (keepIndex)
                builder.Append("--keep-index ");
            if (!string.IsNullOrEmpty(message))
                builder.Append("-m ").Append(message.Quoted());

            Args = builder.ToString();
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> PushAsync(string message, List<Models.Change> changes, bool keepIndex)
        {
            var builder = new StringBuilder();
            builder.Append("--literal-pathspecs stash push --include-untracked ");
            if (keepIndex)
                builder.Append("--keep-index ");
            if (!string.IsNullOrEmpty(message))
                builder.Append("-m ").Append(message.Quoted()).Append(' ');

            builder.Append("-- ");
            foreach (var c in changes)
                builder.Append(c.Path.Quoted()).Append(' ');

            Args = builder.ToString();
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> PushAsync(string message, string pathspecFromFile, bool keepIndex)
        {
            var builder = new StringBuilder();
            builder.Append("--literal-pathspecs stash push --include-untracked --pathspec-file-nul --pathspec-from-file=").Append(pathspecFromFile.Quoted()).Append(" ");
            if (keepIndex)
                builder.Append("--keep-index ");
            if (!string.IsNullOrEmpty(message))
                builder.Append("-m ").Append(message.Quoted());

            Args = builder.ToString();
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> PushOnlyStagedAsync(string message, bool keepIndex)
        {
            var builder = new StringBuilder();
            builder.Append("stash push --staged ");
            if (keepIndex)
                builder.Append("--keep-index ");
            if (!string.IsNullOrEmpty(message))
                builder.Append("-m ").Append(message.Quoted());
            Args = builder.ToString();
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> ApplyAsync(string name, bool restoreIndex)
        {
            var opts = restoreIndex ? "--index" : string.Empty;
            Args = $"stash apply -q {opts} {name.Quoted()}";
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> CheckoutBranchAsync(string name, string branch)
        {
            Args = $"stash branch {branch.Quoted()} {name.Quoted()}";
            return await ExecAsync().ConfigureAwait(false);
        }

        /// <summary>
        ///     The position of a stash (`stash@{0}`) changes when another one is created or dropped, but its commit doesn't.
        /// </summary>
        public async Task<bool> DropCommitAsync(string sha)
        {
            var query = new QueryStashes(WorkingDirectory);
            var all = await query.GetResultAsync().ConfigureAwait(false);
            if (query.Error.Length > 0)
            {
                RaiseException(query.Error);
                return false;
            }

            // It may have been dropped by another program.
            var name = all.Find(x => x.SHA.Equals(sha, StringComparison.Ordinal))?.Name;
            return name == null || await DropAsync(name).ConfigureAwait(false);
        }

        /// <returns>Null when it does not exist anymore</returns>
        public async Task<string> FindNameAsync(string sha)
        {
            var all = await new QueryStashes(WorkingDirectory).GetResultAsync().ConfigureAwait(false);
            return all.Find(x => x.SHA.Equals(sha, StringComparison.Ordinal))?.Name;
        }

        public async Task<bool> DropAsync(string name)
        {
            Args = $"stash drop -q {name.Quoted()}";
            return await ExecAsync().ConfigureAwait(false);
        }

        public async Task<bool> ClearAsync()
        {
            Args = "stash clear";
            return await ExecAsync().ConfigureAwait(false);
        }
    }
}
