using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     Asks the place that receives the pushes where these branches are. It never asks the user for a password.
    /// </summary>
    public class QueryRemoteHeads : Command
    {
        public QueryRemoteHeads(string repo, Models.Remote remote, IEnumerable<string> branches)
        {
            WorkingDirectory = repo;
            SSHKey = remote.PrivateSSHKey;
            RaiseError = false;
            AllowPrompt = false;

            // A password can't be used as an argument of a process.
            var url = string.IsNullOrEmpty(remote.PushURL) || remote.PushURL.Equals(remote.URL, StringComparison.Ordinal) ? remote.Name : remote.PushURL;
            _canAsk = !Models.Remote.HasPassword(url);
            Args = $"ls-remote {url.Quoted()}";
            foreach (var branch in branches)
                Args += $" {$"{PREFIX}{branch}".Quoted()}";
        }

        /// <returns>Null when the remote did not answer. A branch that doesn't exist is not in the result.</returns>
        public async Task<Dictionary<string, string>> GetResultAsync()
        {
            if (!_canAsk)
                return null;

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            CancellationToken = timeout.Token;

            try
            {
                var rs = await ReadToEndAsync().ConfigureAwait(false);
                if (!rs.IsSuccess)
                    return null;

                var heads = new Dictionary<string, string>();
                foreach (var line in rs.StdOut.Split('\n'))
                {
                    var parts = line.TrimEnd().Split('\t', 2);
                    if (parts.Length == 2 && parts[1].StartsWith(PREFIX, StringComparison.Ordinal))
                        heads[parts[1].Substring(PREFIX.Length)] = parts[0];
                }

                return heads;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }

        private const string PREFIX = "refs/heads/";
        private readonly bool _canAsk;
    }
}
