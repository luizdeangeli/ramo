using System;
using System.Collections.Generic;

namespace SourceGit.Models
{
    public enum BoardColumn { Active, Stale, Review, Ready, Merged }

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

        /// <summary>The pull request or merge request of this branch, when the provider was asked and has one.</summary>
        public BoardRequest Request { get; init; }

        /// <summary>Stopped, on a board that has no column for it.</summary>
        public bool IsStale { get; init; }

        public string Distance => $"↑{Ahead} ↓{Behind}";
        public bool HasDistance => Column != BoardColumn.Merged;
        public bool HasRequest => Request != null;
        public bool IsOpenRequest => Request is { IsMerged: false };
        public bool IsDraft => Request is { IsMerged: false, IsDraft: true };
        public bool HasConflict => Request is { IsMerged: false, HasConflict: true };
        public bool ChecksPassed => Request is { IsMerged: false, Checks: BoardChecks.Passed };
        public bool ChecksFailed => Request is { IsMerged: false, Checks: BoardChecks.Failed };
        public bool ChecksRunning => Request is { IsMerged: false, Checks: BoardChecks.Running };
        public bool IsApproved => Request is { IsMerged: false, Review: BoardReview.Approved };
        public bool ChangesRequested => Request is { IsMerged: false, Review: BoardReview.ChangesRequested };
        public string RequestTip => Request == null ? null : $"{Request.Label}  {Request.Title}\n{Request.Author}";
    }

    public class BoardLane
    {
        public User Person { get; init; }
        public bool IsMe { get; init; }

        /// <summary>With the requests of the provider, the board has the columns of review in place of the one of stopped branches.</summary>
        public bool HasProvider { get; init; }
        public List<BoardCard> Active { get; } = [];
        public List<BoardCard> Stale { get; } = [];
        public List<BoardCard> Review { get; } = [];
        public List<BoardCard> Ready { get; } = [];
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

        /// <summary>
        ///     What the provider knows, to add the columns of review.
        /// </summary>
        /// <param name="Remote">The remote of this repository that is the project of the requests.</param>
        /// <param name="Login">The name of the account in the provider. Its requests go to the row of who uses this computer.</param>
        public record Provider(List<BoardRequest> Requests, string Remote, string Login);

        /// <summary>
        ///     The name that a request would call this branch by: the one it has in the remote of the project.
        /// </summary>
        public static string SourceName(BoardRef one, string remote)
        {
            var prefix = $"{Remotes}{remote}/";
            if (one.Name.StartsWith(prefix, StringComparison.Ordinal))
                return one.Name.Substring(prefix.Length);
            return one.Name.StartsWith(Heads, StringComparison.Ordinal) && one.Upstream.StartsWith(prefix, StringComparison.Ordinal) ? one.Upstream.Substring(prefix.Length) : null;
        }

        /// <param name="myEmail">The e-mail that git uses for the commits of this computer, to put that person first.</param>
        public static List<BoardLane> Build(List<BoardRef> refs, string baseRef, string myEmail, DateTimeOffset now, Provider provider = null, string myName = null)
        {
            var open = new Dictionary<string, BoardRequest>(StringComparer.Ordinal);
            var merged = new Dictionary<string, BoardRequest>(StringComparer.Ordinal);
            foreach (var request in provider?.Requests ?? [])
            {
                // The provider lists the most recently updated first, and that one wins.
                if (request.IsMerged)
                    merged.TryAdd($"{request.Source}\n{request.Head}", request);
                else
                    open.TryAdd(request.Source, request);
            }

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
                var source = provider == null ? null : SourceName(one, provider.Remote);
                BoardRequest found = null;
                BoardColumn column;
                if (source != null && open.TryGetValue(source, out found))
                {
                    column = found.IsReady ? BoardColumn.Ready : BoardColumn.Review;
                }
                else if ((source != null && merged.TryGetValue($"{source}\n{one.Head}", out found)) || one.Ahead == 0)
                {
                    // A request merged by squash leaves the commits of the branch out of the base: the provider is who knows.
                    if (age > MergedDays)
                        continue;
                    column = BoardColumn.Merged;
                }
                else
                {
                    column = age > StaleDays && provider == null ? BoardColumn.Stale : BoardColumn.Active;
                }

                // Who asked for the merge is who answers for the branch, whoever wrote its last commit.
                var mine = found != null && !string.IsNullOrWhiteSpace(myEmail) && !string.IsNullOrEmpty(provider.Login) && provider.Login.Equals(found.Author, StringComparison.OrdinalIgnoreCase);
                var author = mine && !string.IsNullOrWhiteSpace(myName) ? myName : one.Author;
                var email = mine ? myEmail : one.Email;
                var key = string.IsNullOrWhiteSpace(email) ? author ?? string.Empty : email;
                if (!lanes.TryGetValue(key, out var lane))
                {
                    lane = new BoardLane
                    {
                        Person = User.FindOrAdd($"{author}±{email}"),
                        IsMe = !string.IsNullOrWhiteSpace(myEmail) && myEmail.Equals(email, StringComparison.OrdinalIgnoreCase),
                        HasProvider = provider != null,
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
                    Request = found,
                    IsStale = column == BoardColumn.Active && age > StaleDays,
                };

                (column switch
                {
                    BoardColumn.Active => lane.Active,
                    BoardColumn.Stale => lane.Stale,
                    BoardColumn.Review => lane.Review,
                    BoardColumn.Ready => lane.Ready,
                    _ => lane.Merged,
                }).Add(card);
                lane.LastTime = Math.Max(lane.LastTime, one.Time);
            }

            foreach (var lane in order)
            {
                lane.Active.Sort(Newest);
                lane.Stale.Sort(Newest);
                lane.Review.Sort(Newest);
                lane.Ready.Sort(Newest);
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
