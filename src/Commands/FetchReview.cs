using System;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public enum FetchReviewResult
    {
        Created,
        InvalidSelection,
        RemoteChanged,
        FetchFailed,
        RevisionChanged,
        BranchRejected,
        Canceled,
    }

    public sealed class FetchReview(string repository, Models.Remote remote, Models.ReviewProject project) : Command
    {
        public async Task<FetchReviewResult> CreateBranchAsync(int number, string expected, string branch, CancellationToken token)
        {
            if (number <= 0 || !Models.OperationJournal.IsCommitId(expected) || !Models.RefName.IsValidBranchName(branch) ||
                string.IsNullOrEmpty(remote.Name) || remote.Name.StartsWith('-'))
                return FetchReviewResult.InvalidSelection;

            WorkingDirectory = Context = repository;
            SSHKey = remote.PrivateSSHKey;
            CancellationToken = token;
            var temporary = $"refs/ramo/reviews/{Guid.NewGuid():N}";
            try
            {
                token.ThrowIfCancellationRequested();
                Args = $"remote get-url -- {remote.Name.Quoted()}";
                var resolved = await ReadToEndAsync().ConfigureAwait(false);
                var url = resolved.StdOut.TrimEnd('\n', '\r');
                if (!resolved.IsSuccess || url.Contains('\n') || Models.Remote.HasPassword(url) ||
                    Models.ReviewProject.Match(url, project.Host, project.Service) != project)
                    return FetchReviewResult.RemoteChanged;

                var source = project.IsGitLab ? $"refs/merge-requests/{number}/head" : $"refs/pull/{number}/head";
                Args = $"fetch --no-tags --no-prune --no-prune-tags --no-recurse-submodules --no-auto-maintenance --no-write-fetch-head --refmap= -- {url.Quoted()} {$"{source}:{temporary}".Quoted()}";
                if (!await ExecAsync().ConfigureAwait(false))
                    return token.IsCancellationRequested ? FetchReviewResult.Canceled : FetchReviewResult.FetchFailed;

                Args = $"rev-parse --verify {temporary}^{{commit}}";
                var review = await ReadToEndAsync().ConfigureAwait(false);
                if (!review.IsSuccess || !expected.Equals(review.StdOut.Trim(), StringComparison.OrdinalIgnoreCase))
                    return FetchReviewResult.RevisionChanged;

                token.ThrowIfCancellationRequested();
                var create = new Branch(repository, branch) { RaiseError = false };
                // Once publishing the new ref starts, let Git finish the atomic write.
                return await create.RecoverAsync(expected).ConfigureAwait(false) ? FetchReviewResult.Created : FetchReviewResult.BranchRejected;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return FetchReviewResult.Canceled;
            }
            finally
            {
                var clean = new Command
                {
                    WorkingDirectory = repository,
                    Args = $"update-ref -d {temporary}",
                    RaiseError = false,
                };
                await clean.ExecAsync().ConfigureAwait(false);
            }
        }
    }
}
