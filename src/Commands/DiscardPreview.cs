using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     Files as they were when the discard dialog was opened. What was written after that was never shown to the user.
    /// </summary>
    public class DiscardPreview
    {
        /// <summary>
        ///     With no list, all the local changes are read.
        /// </summary>
        public static Task<DiscardPreview> CaptureAsync(string repo, IEnumerable<Models.Change> changes = null)
        {
            return Task.Run(async () =>
            {
                // When the reading fails, the preview is empty and everything counts as changed.
                var preview = new DiscardPreview();
                foreach (var c in changes ?? await new QueryLocalChanges(repo).GetResultAsync().ConfigureAwait(false))
                    preview._files[c.Path] = Describe(repo, c.Path);

                return preview;
            });
        }

        public bool IsSame(string repo, string path)
        {
            return _files.TryGetValue(path, out var file) && file == Describe(repo, path);
        }

        private static string Describe(string repo, string path)
        {
            var file = new FileInfo(Native.OS.GetAbsPath(repo, path.TrimEnd('/')));
            if (file.LinkTarget is { } target)
                return $"link {target}";

            if (file.Exists)
                return string.Create(CultureInfo.InvariantCulture, $"file {file.Length} {file.LastWriteTimeUtc.Ticks}");

            return Directory.Exists(file.FullName) ? "directory" : "missing";
        }

        private readonly Dictionary<string, string> _files = [];
    }
}
