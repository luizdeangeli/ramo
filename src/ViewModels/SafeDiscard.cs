using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    /// <summary>
    ///     The "Discard" option of the dialogs that change the working tree, such as pull and checkout. The options of git that discard
    ///     and continue also delete the new files that are in the way.
    /// </summary>
    public class SafeDiscard
    {
        public SafeDiscard(Repository repo)
        {
            _repo = repo;
            _preview = Commands.DiscardPreview.CaptureAsync(repo.FullPath);
        }

        /// <returns>When false, the user was told why, and the operation must not continue.</returns>
        public async Task<bool> RunAsync(CommandLog log)
        {
            var rs = await Commands.Discard.AllAsync(_repo.FullPath, await _preview, true, false, false, log);
            if (rs.Describe() is { Length: > 0 } message)
                _repo.SendNotification(message, !rs.IsSuccess);

            // The dialog stays open. Confirming again accepts the files as they are now.
            if (rs.Status == Models.DiscardStatus.Outdated)
                _preview = Commands.DiscardPreview.CaptureAsync(_repo.FullPath);

            return rs.IsSuccess;
        }

        private readonly Repository _repo = null;
        private Task<Commands.DiscardPreview> _preview = null;
    }
}
