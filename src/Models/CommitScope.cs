using System;
using System.Collections.Generic;

namespace SourceGit.Models
{
    /// <summary>
    ///     What a commit will include, counting the files that the filter of the file status page hides.
    /// </summary>
    public class CommitScope
    {
        public int Staged { get; }
        public int HiddenStaged { get; }
        public int ToStage { get; }
        public int HiddenToStage { get; }

        /// <summary>
        ///     Distinct files. The same file can have staged and unstaged changes.
        /// </summary>
        public int Total { get; }

        public bool HasHidden => HiddenStaged > 0 || HiddenToStage > 0;

        public CommitScope(List<Change> staged, List<Change> toStage, string filter)
        {
            Staged = staged.Count;
            HiddenStaged = staged.FindAll(x => !IsVisible(x, filter)).Count;
            ToStage = toStage.Count;
            HiddenToStage = toStage.FindAll(x => !IsVisible(x, filter)).Count;

            var paths = new HashSet<string>();
            foreach (var c in staged)
                paths.Add(c.Path);
            foreach (var c in toStage)
                paths.Add(c.Path);
            Total = paths.Count;
        }

        public static bool IsVisible(Change change, string filter)
        {
            return string.IsNullOrEmpty(filter) || change.Path.Contains(filter, StringComparison.OrdinalIgnoreCase);
        }
    }
}
