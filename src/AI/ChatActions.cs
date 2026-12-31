using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SourceGit.AI
{
    public enum ChatActionKind
    {
        Reset,
        Revert,
        CherryPick,
        Rebase,
        Merge,
        Stash,
        Branch,
        Pull,
        Push,
        Fetch,
    }

    /// <param name="Target">A revision, or the name of the new branch. Empty when the dialog doesn't need one.</param>
    public record ChatAction(ChatActionKind Kind, string Target)
    {
        public string Label => Target.Length > 0 ? $"{Kind}: {Target}" : Kind.ToString();
    }

    /// <summary>
    ///     Finds, in an answer of the chat, the git commands that have a dialog in Ramo. Nothing is run from the answer:
    ///     only the kind of operation and its target are taken, to open the dialog where the user decides.
    /// </summary>
    public static partial class ChatActions
    {
        public const int MaxActions = 4;

        [GeneratedRegex(@"\bgit\s+(reset|revert|cherry-pick|rebase|merge|stash|checkout|switch|branch|pull|push|fetch)\b([^\n`;&|]*)")]
        private static partial Regex Command();

        [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._/~^@{}-]{0,199}$")]
        private static partial Regex Revision();

        public static List<ChatAction> Find(string answer)
        {
            var found = new List<ChatAction>();
            foreach (Match match in Command().Matches(answer ?? string.Empty))
            {
                var action = Parse(match.Groups[1].Value, match.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                if (action != null && !found.Contains(action))
                    found.Add(action);
                if (found.Count == MaxActions)
                    break;
            }

            return found;
        }

        private static ChatAction Parse(string command, string[] args)
        {
            switch (command)
            {
                case "reset":
                    return WithTarget(ChatActionKind.Reset, args);
                case "revert":
                    return WithTarget(ChatActionKind.Revert, args);
                case "cherry-pick":
                    return WithTarget(ChatActionKind.CherryPick, args);
                case "rebase":
                    // Continuing or aborting is done in the banner of the operation in progress.
                    return HasOption(args, "--continue", "--abort", "--skip", "-i", "--interactive") ? null : WithTarget(ChatActionKind.Rebase, args);
                case "merge":
                    return HasOption(args, "--continue", "--abort") ? null : WithTarget(ChatActionKind.Merge, args);
                case "stash":
                    return args.Length == 0 || args[0] is "push" or "save" || args[0].StartsWith('-') ? new ChatAction(ChatActionKind.Stash, string.Empty) : null;
                case "checkout":
                    return HasOption(args, "-b", "-B") ? WithTarget(ChatActionKind.Branch, args) : null;
                case "switch":
                    return HasOption(args, "-c", "-C", "--create") ? WithTarget(ChatActionKind.Branch, args) : null;
                case "branch":
                    return HasOption(args, "-d", "-D", "-m", "-M", "-a", "-r", "-v", "-vv", "--list", "--delete", "--move", "-u") ? null : WithTarget(ChatActionKind.Branch, args);
                case "pull":
                    return new ChatAction(ChatActionKind.Pull, string.Empty);
                case "push":
                    return new ChatAction(ChatActionKind.Push, string.Empty);
                default:
                    return new ChatAction(ChatActionKind.Fetch, string.Empty);
            }
        }

        /// <summary>
        ///     The first argument that is not an option. Placeholders, such as `&lt;commit&gt;`, and anything unusual are not targets.
        /// </summary>
        private static ChatAction WithTarget(ChatActionKind kind, string[] args)
        {
            foreach (var arg in args)
            {
                if (arg.StartsWith('-'))
                    continue;
                return Revision().IsMatch(arg) && !arg.Contains("..", StringComparison.Ordinal) ? new ChatAction(kind, arg) : null;
            }

            return null;
        }

        private static bool HasOption(string[] args, params string[] options)
        {
            return Array.Exists(args, arg => Array.IndexOf(options, arg) >= 0);
        }
    }
}
