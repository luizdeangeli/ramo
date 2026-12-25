using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    /// <summary>
    ///     Finds out what has happened with a push that was canceled or has lost the connection: the remote may have accepted it
    ///     before that.
    /// </summary>
    public static partial class PushConfirmation
    {
        /// <param name="targets">The name of each remote branch and the revision sent to it</param>
        /// <returns>True when everything is in the remote</returns>
        public static async Task<bool> CheckAsync(Repository repo, Models.Remote remote, Dictionary<string, string> targets, bool withTags, Commands.Push push, CommandLog log)
        {
            // The remote changes nothing before it has received everything, and this is the last line written by git before that.
            var output = log.Content;
            if (!REG_ALL_SENT().IsMatch(output))
            {
                if (push.IsCanceled)
                    repo.SendNotification(App.Text("Push.NotSent", remote.Name));
                return false;
            }

            // The remote has answered, and the error of git already has the result of each branch.
            var isAnswered = output.Contains("[rejected]", StringComparison.Ordinal) || output.Contains("[remote rejected]", StringComparison.Ordinal);
            if (!push.IsCanceled && isAnswered && !output.Contains("[remote failure]", StringComparison.Ordinal))
                return false;

            var revisions = new Dictionary<string, string>();
            foreach (var (name, revision) in targets)
                revisions[name] = await new Commands.QueryRevisionByRefName(repo.FullPath, revision.Quoted()).GetResultAsync();

            var sent = new List<string>();
            var unknown = new List<string>();
            for (var attempt = 0; attempt < 2; attempt++)
            {
                // The remote may still be working on it.
                if (attempt > 0)
                    await Task.Delay(2000);

                sent.Clear();
                unknown.Clear();

                var heads = targets.Count > 0 ? await new Commands.QueryRemoteHeads(repo.FullPath, remote, targets.Keys).GetResultAsync() : null;
                foreach (var (name, sha) in revisions)
                {
                    var isSent = heads != null && sha != null && sha.Equals(heads.GetValueOrDefault(name), StringComparison.Ordinal);
                    (isSent ? sent : unknown).Add(name);
                }

                if (heads == null || unknown.Count == 0)
                    break;
            }

            if (withTags)
                unknown.Add("tags");

            if (sent.Count > 0)
                repo.SendNotification(App.Text("Push.Sent", remote.Name, string.Join(", ", sent)));
            if (unknown.Count > 0)
                repo.SendNotification(App.Text("Push.Unconfirmed", remote.Name, string.Join(", ", unknown)), true);

            return unknown.Count == 0;
        }

        [GeneratedRegex(@"^Total \d", RegexOptions.Multiline)]
        private static partial Regex REG_ALL_SENT();
    }
}
