using System.Text.RegularExpressions;

namespace SourceGit.Models
{
    /// <summary>
    ///     A local branch to be pushed and the name it has in the remote.
    /// </summary>
    public partial class PushTarget
    {
        public string Local { get; }
        public string Remote { get; }
        public string SourceCommit { get; init; }

        /// <summary>
        ///     Overwrites the remote branch, but only while it's still at `ExpectedHead`. When there is none, the
        ///     branch was not known when the user has decided, so it must still not exist.
        /// </summary>
        public bool Force { get; init; } = false;
        public string ExpectedHead { get; init; } = null;

        public PushTarget(string local, string remote)
        {
            Local = local;
            Remote = remote;
        }

        /// <summary>
        ///     It must never start with `+`, which would force the update even if the lease is refused.
        /// </summary>
        public string ToRefSpec()
        {
            if (SourceCommit != null && !OperationJournal.IsCommitId(SourceCommit))
                throw new System.ArgumentException(nameof(SourceCommit));
            var source = SourceCommit ?? $"refs/heads/{Local}";
            return $"{source}:refs/heads/{Remote}";
        }

        /// <summary>
        ///     Gives the permission to overwrite this remote branch only. The other ones still have to be fast-forwarded.
        /// </summary>
        public string ToLease()
        {
            if (!Force)
                return string.Empty;

            var lease = $"--force-with-lease=refs/heads/{Remote}";
            return ExpectedHead != null && REG_SHA().IsMatch(ExpectedHead) ? $"{lease}:{ExpectedHead}" : $"{lease}:";
        }

        [GeneratedRegex(@"^[0-9a-f]{40,64}$")]
        private static partial Regex REG_SHA();
    }
}
