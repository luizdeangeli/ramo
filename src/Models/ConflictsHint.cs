using System;

namespace SourceGit.Models
{
    /// <summary>
    ///     When a merge, cherry-pick, revert or rebase stops with conflicts, git appends the list of the conflicted files to the
    ///     prepared commit message as comments ("# Conflicts:"). They are not removed on commit because this app continues those
    ///     operations with another comment char, so that lines such as "#123" are kept.
    /// </summary>
    public static class ConflictsHint
    {
        public static string Remove(string message)
        {
            if (string.IsNullOrEmpty(message))
                return message;

            var lines = message.TrimEnd().ReplaceLineEndings("\n").Split('\n');

            // Conflicted files: one per line, such as "#\tpath/to/file".
            var first = lines.Length;
            var comment = string.Empty;
            while (first > 0)
            {
                var tab = lines[first - 1].IndexOf('\t');
                if (tab <= 0 || (comment.Length > 0 && !comment.Equals(lines[first - 1][..tab], StringComparison.Ordinal)))
                    break;

                comment = lines[first - 1][..tab];
                first--;
            }

            if (first == 0 || first == lines.Length || !lines[first - 1].Equals($"{comment} Conflicts:", StringComparison.Ordinal))
                return message;

            first--;

            // With commit.cleanup=scissors, git also writes a cut line and its explanation before the list.
            var cut = first - 1;
            while (cut >= 0 && lines[cut].StartsWith(comment, StringComparison.Ordinal) && !lines[cut].Contains(" >8 ", StringComparison.Ordinal))
                cut--;
            if (cut >= 0 && lines[cut].StartsWith(comment, StringComparison.Ordinal))
                first = cut;

            return string.Join('\n', lines, 0, first).TrimEnd();
        }
    }
}
