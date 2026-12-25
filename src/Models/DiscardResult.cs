using System.Collections.Generic;

namespace SourceGit.Models
{
    public enum DiscardStatus
    {
        Done,
        StateUnknown,
        Outdated,
        NestedRepository,
        DirtySubmodule,
        Blocked,
        UnsupportedName,
        TrashFailed,
        GitFailed,
    }

    public class DiscardResult
    {
        public DiscardStatus Status { get; init; } = DiscardStatus.Done;

        /// <summary>
        ///     The path that stopped the operation.
        /// </summary>
        public string Path { get; init; } = string.Empty;

        public string Error { get; init; } = string.Empty;

        /// <summary>
        ///     Files that are already in the trash, even if the operation stopped after them.
        /// </summary>
        public int Trashed { get; init; } = 0;

        /// <summary>
        ///     Nested repositories and submodules, which are never deleted.
        /// </summary>
        public List<string> Kept { get; init; } = [];

        public bool IsSuccess => Status == DiscardStatus.Done;

        /// <summary>
        ///     Text to show to the user, or an empty one when there is nothing to tell. Git shows its own errors.
        /// </summary>
        public string Describe()
        {
            return Status switch
            {
                DiscardStatus.StateUnknown => App.Text("Discard.StateUnknown", Error),
                DiscardStatus.Outdated => App.Text("Discard.Outdated", Path),
                DiscardStatus.NestedRepository => App.Text("Discard.NestedRepository", Path),
                DiscardStatus.DirtySubmodule => App.Text("Discard.DirtySubmodule", Path),
                DiscardStatus.Blocked => App.Text("Discard.Blocked", Path),
                DiscardStatus.UnsupportedName => App.Text("Discard.UnsupportedName", Path),
                DiscardStatus.TrashFailed => App.Text("Discard.TrashFailed", Path, Error, Trashed),
                DiscardStatus.Done when Kept.Count > 0 => App.Text("Discard.Kept", string.Join(", ", Kept)),
                _ => string.Empty,
            };
        }
    }
}
