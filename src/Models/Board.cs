using System;
using System.Collections.Generic;

namespace SourceGit.Models
{
    public enum BoardColumn { Active, Stale, Merged }

    /// <summary>
    ///     A branch as `git for-each-ref` tells it, with its distance to the base of the board.
    /// </summary>
    public record BoardRef(string Name, string Head, string Author, string Email, ulong Time, string Subject, string Upstream, int Ahead, int Behind, bool IsHead, bool IsSymbolic = false);

    public class BoardCard
    {
        public string FullName { get; init; }
        public string Name { get; init; }
        public string Head { get; init; }
        public string Subject { get; init; }
        public ulong Time { get; init; }
        public int Ahead { get; init; }
        public int Behind { get; init; }
        public bool IsLocal { get; init; }
        public bool IsCurrent { get; init; }
        public BoardColumn Column { get; init; }

        /// <summary>
        ///     Exists only on this computer: a local branch that follows no remote one.
        /// </summary>
        public bool IsLocalOnly { get; init; }

        public string Distance => $"↑{Ahead} ↓{Behind}";
        public bool HasDistance => Column != BoardColumn.Merged;
    }

    public class BoardLane
    {
        public User Person { get; init; }
        public bool IsMe { get; init; }
        public List<BoardCard> Active { get; } = [];
        public List<BoardCard> Stale { get; } = [];
        public List<BoardCard> Merged { get; } = [];
        public ulong LastTime { get; set; }
    }

    /// <summary>
    ///     The branches of a repository as a board: one row for each person and a column for each state. Everything comes
    ///     from git, so nobody moves a card: it changes column when the branch does.
    /// </summary>
    public static class Board
    {
        /// <summary>Without a commit for this long, a branch that was not integrated counts as stopped.</summary>
        public const int StaleDays = 14;

        /// <summary>An integrated branch is shown while its last commit is this recent.</summary>
        public const int MergedDays = 30;

        private const string Heads = "refs/heads/";
        private const string Remotes = "refs/remotes/";

        /// <summary>
        ///     The branch that the others are compared with: the default one of the remote, or else `main` or `master`,
        ///     or else the current one.
        /// </summary>
        /// <param name="refs">Each reference and, for a symbolic one, where it points to.</param>
        public static string PickBase(List<(string Name, string Target)> refs, string current)
        {
            string found = null;
            foreach (var (name, target) in refs)
            {
                if (!name.StartsWith(Remotes, StringComparison.Ordinal) || !name.EndsWith("/HEAD", StringComparison.Ordinal) || string.IsNullOrEmpty(target))
                    continue;

                if (name.Equals("refs/remotes/origin/HEAD", StringComparison.Ordinal))
                    return target;

                found ??= target;
            }

            if (found != null)
                return found;

            foreach (var candidate in (string[])["refs/heads/main", "refs/heads/master", "refs/remotes/origin/main", "refs/remotes/origin/master"])
            {
                if (refs.Exists(x => x.Name.Equals(candidate, StringComparison.Ordinal)))
                    return candidate;
            }

            return string.IsNullOrEmpty(current) ? null : current;
        }

        public static string FriendlyName(string reference)
        {
            if (reference.StartsWith(Heads, StringComparison.Ordinal))
                return reference.Substring(Heads.Length);
            return reference.StartsWith(Remotes, StringComparison.Ordinal) ? reference.Substring(Remotes.Length) : reference;
        }

        /// <summary>
        ///     The name without the remote, so that `main` and `origin/main` are known as the same branch.
        /// </summary>
        private static string BranchName(string reference)
        {
            var name = FriendlyName(reference);
            if (!reference.StartsWith(Remotes, StringComparison.Ordinal))
                return name;

            var slash = name.IndexOf('/');
            return slash < 0 ? name : name.Substring(slash + 1);
        }

        /// <param name="myEmail">The e-mail that git uses for the commits of this computer, to put that person first.</param>
        public static List<BoardLane> Build(List<BoardRef> refs, string baseRef, string myEmail, DateTimeOffset now)
        {
            var baseName = BranchName(baseRef);
            var followed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var one in refs)
            {
                if (one.Name.StartsWith(Heads, StringComparison.Ordinal) && !string.IsNullOrEmpty(one.Upstream))
                    followed.Add(one.Upstream);
            }

            var lanes = new Dictionary<string, BoardLane>(StringComparer.OrdinalIgnoreCase);
            var order = new List<BoardLane>();
            var time = (ulong)Math.Max(0, now.ToUnixTimeSeconds());
            foreach (var one in refs)
            {
                var isLocal = one.Name.StartsWith(Heads, StringComparison.Ordinal);
                if (one.IsSymbolic || (!isLocal && !one.Name.StartsWith(Remotes, StringComparison.Ordinal)))
                    continue;

                // The base is what the others are measured against. A remote branch that a local one follows is the same card.
                if (one.Name.Equals(baseRef, StringComparison.Ordinal) || BranchName(one.Name).Equals(baseName, StringComparison.Ordinal) || (!isLocal && followed.Contains(one.Name)))
                    continue;

                var age = time > one.Time ? (time - one.Time) / 86400 : 0;
                BoardColumn column;
                if (one.Ahead == 0)
                {
                    if (age > MergedDays)
                        continue;
                    column = BoardColumn.Merged;
                }
                else
                {
                    column = age > StaleDays ? BoardColumn.Stale : BoardColumn.Active;
                }

                var key = string.IsNullOrWhiteSpace(one.Email) ? one.Author ?? string.Empty : one.Email;
                if (!lanes.TryGetValue(key, out var lane))
                {
                    lane = new BoardLane
                    {
                        Person = User.FindOrAdd($"{one.Author}±{one.Email}"),
                        IsMe = !string.IsNullOrWhiteSpace(myEmail) && myEmail.Equals(one.Email, StringComparison.OrdinalIgnoreCase),
                    };
                    lanes.Add(key, lane);
                    order.Add(lane);
                }

                var card = new BoardCard
                {
                    FullName = one.Name,
                    Name = FriendlyName(one.Name),
                    Head = one.Head,
                    Subject = one.Subject,
                    Time = one.Time,
                    Ahead = one.Ahead,
                    Behind = one.Behind,
                    IsLocal = isLocal,
                    IsCurrent = one.IsHead,
                    IsLocalOnly = isLocal && string.IsNullOrEmpty(one.Upstream),
                    Column = column,
                };

                (column switch { BoardColumn.Active => lane.Active, BoardColumn.Stale => lane.Stale, _ => lane.Merged }).Add(card);
                lane.LastTime = Math.Max(lane.LastTime, one.Time);
            }

            foreach (var lane in order)
            {
                lane.Active.Sort(Newest);
                lane.Stale.Sort(Newest);
                lane.Merged.Sort(Newest);
            }

            order.Sort((l, r) => l.IsMe != r.IsMe ? (l.IsMe ? -1 : 1) : r.LastTime.CompareTo(l.LastTime));
            return order;
        }

        private static int Newest(BoardCard l, BoardCard r)
        {
            return l.Time != r.Time ? r.Time.CompareTo(l.Time) : string.CompareOrdinal(l.Name, r.Name);
        }
    }
}
