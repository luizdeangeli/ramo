using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace SourceGit.Models
{
    public enum OperationKind { Reset, DeleteBranch, Amend, Rebase, Reflog, Commit, Undo }
    public enum UndoAction { MoveBranch, RestoreBranch, DeleteBranch }

    /// <param name="Target">The commit that the branch goes back to, or is recreated at. For a branch to be deleted again, the commit it must be at.</param>
    /// <param name="IsRedo">The record is itself an undo, so taking it back does the first operation again.</param>
    public record UndoStep(OperationEntry Entry, UndoAction Action, string Branch, string Target, bool IsRedo);
    public enum OperationResult { Unknown, Success, Failed, Canceled, Partial }

    public class OperationEntry
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public DateTime Time { get; set; } = DateTime.UtcNow;
        public OperationKind Kind { get; set; }
        public OperationResult Result { get; set; }
        public string Reference { get; set; }
        public string Before { get; set; }
        public string After { get; set; }

        /// <summary>
        ///     The branch that HEAD was at. Without it, a record about HEAD can't be undone: it could move another branch.
        /// </summary>
        public string Branch { get; set; }

        /// <summary>
        ///     The operation only added or replaced a commit, so its content goes back to the stage when it's undone.
        /// </summary>
        public bool Soft { get; set; }

        /// <summary>
        ///     For an undo: it took another undo back.
        /// </summary>
        public bool Redo { get; set; }

        [JsonIgnore]
        public string Summary => Kind == OperationKind.Reflog ? $"{Time.ToLocalTime():g}  ·  Git reflog" :
            $"{Time.ToLocalTime():g}  ·  {App.Text(Kind == OperationKind.Undo && Redo ? "Journal.Redo" : $"Journal.{Kind}")}  ·  {App.Text($"Journal.{Result}")}";

        [JsonIgnore]
        public string Revisions => Kind == OperationKind.Reflog ? Before :
            $"{Before ?? "?"}  →  {After ?? (Kind == OperationKind.DeleteBranch && Result == OperationResult.Success ? "∅" : "?")}";
    }

    public class OperationHistory
    {
        public bool Enabled { get; set; } = true;
        public List<OperationEntry> Entries { get; set; } = [];
    }

    public class OperationJournal
    {
        public OperationJournal(string repo, string gitDir, Action warn)
        {
            _repo = repo;
            _file = Path.Combine(gitDir, "ramo.operations.json");
            _warn = warn;
        }

        public OperationHistory Read() => Update(null);

        public bool SetEnabled(bool enabled) => Update(state =>
        {
            state.Enabled = enabled;
            return true;
        }) != null;

        public bool Clear() => Update(state =>
        {
            state.Entries.Clear();
            return true;
        }) != null;

        // Save the original tip before running Git. A crash leaves the outcome unknown.
        public async Task<bool> RunAsync(OperationKind kind, Commands.Command command, Func<Task<bool>> run, string reference = "HEAD", Action<OperationEntry> init = null)
        {
            var state = Read();
            if (state == null)
                _warn();
            if (state?.Enabled != true)
                return await run();

            var entry = new OperationEntry
            {
                Kind = kind,
                Reference = reference,
                Before = await ResolveAsync(reference),
                Soft = kind is OperationKind.Commit or OperationKind.Amend,
            };
            if (reference == "HEAD")
                entry.Branch = await CurrentBranchAsync();
            init?.Invoke(entry);
            var started = Update(history =>
            {
                if (!history.Enabled)
                    return false;
                history.Entries.Insert(0, entry);
                return true;
            });
            if (started == null)
                _warn();

            var success = await run();
            if (started?.Enabled != true)
                return success;

            var after = await ResolveAsync(reference);
            var saved = Update(history =>
            {
                // Clearing or disabling while the command ran must not recreate a record.
                var item = history.Entries.Find(x => x.Id == entry.Id);
                if (item == null || !history.Enabled)
                    return false;

                item.After = after;
                if (command.IsCanceled)
                    item.Result = OperationResult.Canceled;
                else if (success)
                    item.Result = kind == OperationKind.Undo || (kind == OperationKind.DeleteBranch) == (after == null) ? OperationResult.Success : OperationResult.Unknown;
                else if (entry.Before == null || after == null)
                    item.Result = OperationResult.Unknown;
                else if (entry.Before != after || (kind == OperationKind.Rebase && IsRebasing()))
                    item.Result = OperationResult.Partial;
                else
                    item.Result = OperationResult.Failed;
                return true;
            });
            if (saved == null)
                _warn();
            return success;
        }

        /// <summary>
        ///     The last operation that changed something, when it can be taken back safely: it ended well and the branch is still
        ///     where the operation left it. Returns null in any other case, and nothing is ever guessed.
        /// </summary>
        public async Task<UndoStep> FindUndoAsync()
        {
            var state = Read();
            if (state?.Enabled != true || IsBusy())
                return null;

            // What failed or was canceled without moving anything is not in the way.
            var entry = state.Entries.Find(x => !(x.Result is OperationResult.Failed or OperationResult.Canceled && x.Before == x.After));
            if (entry == null || entry.Result != OperationResult.Success || entry.Kind == OperationKind.Reflog)
                return null;

            var isRedo = entry.Kind == OperationKind.Undo && !entry.Redo;
            var current = await CurrentBranchAsync();
            if (entry.Reference == "HEAD")
            {
                if (!IsCommitId(entry.Before) || !IsCommitId(entry.After) || entry.Before == entry.After || string.IsNullOrEmpty(entry.Branch) || entry.Branch != current)
                    return null;

                return await ResolveAsync("HEAD") == entry.After ? new UndoStep(entry, UndoAction.MoveBranch, current, entry.Before, isRedo) : null;
            }

            const string heads = "refs/heads/";
            if (entry.Reference?.StartsWith(heads, StringComparison.Ordinal) != true)
                return null;

            var name = entry.Reference.Substring(heads.Length);
            var now = await ResolveAsync(entry.Reference);
            if (!RefName.IsValidBranchName(name))
                return null;
            if (entry.After == null && IsCommitId(entry.Before) && now == null)
                return new UndoStep(entry, UndoAction.RestoreBranch, name, entry.Before, isRedo);
            if (entry.Before == null && IsCommitId(entry.After) && now == entry.After && name != current)
                return new UndoStep(entry, UndoAction.DeleteBranch, name, entry.After, isRedo);
            return null;
        }

        /// <summary>
        ///     Takes the step back, after checking again that nothing changed since it was found. The undo is itself recorded,
        ///     so that it can be taken back too.
        /// </summary>
        public async Task<bool> UndoAsync(UndoStep step, Models.ICommandLog log)
        {
            var fresh = await FindUndoAsync();
            if (fresh == null || fresh.Entry.Id != step.Entry.Id || fresh.Action != step.Action || fresh.Target != step.Target)
                return false;

            Commands.Command command;
            Func<Task<bool>> run;
            switch (step.Action)
            {
                case UndoAction.MoveBranch:
                    // `--keep` refuses to move when a local change would be lost.
                    var reset = new Commands.Reset(_repo, step.Target, step.Entry.Soft ? "--soft" : "--keep");
                    command = reset;
                    run = reset.ExecAsync;
                    break;
                case UndoAction.RestoreBranch:
                    var branch = new Commands.Branch(_repo, step.Branch);
                    command = branch;
                    run = () => branch.RecoverAsync(step.Target);
                    break;
                default:
                    // Only deleted when it's still at the commit that was seen.
                    var remove = new Commands.DeleteRef(_repo, step.Entry.Reference, step.Target);
                    command = remove;
                    run = remove.ExecAsync;
                    break;
            }

            command.Use(log);
            return await RunAsync(OperationKind.Undo, command, run, step.Entry.Reference, entry =>
            {
                entry.Soft = step.Entry.Soft;
                entry.Redo = step.IsRedo;
            });
        }

        private async Task<string> CurrentBranchAsync()
        {
            var name = await new Commands.QueryCurrentBranch(_repo) { RaiseError = false }.GetResultAsync();
            return string.IsNullOrEmpty(name) ? null : name;
        }

        /// <summary>
        ///     During a rebase, a merge or a pick, HEAD belongs to that operation.
        /// </summary>
        private bool IsBusy()
        {
            var dir = Path.GetDirectoryName(_file);
            return IsRebasing() || File.Exists(Path.Combine(dir, "MERGE_HEAD")) || File.Exists(Path.Combine(dir, "CHERRY_PICK_HEAD")) || File.Exists(Path.Combine(dir, "REVERT_HEAD"));
        }

        private bool IsRebasing()
        {
            var dir = Path.GetDirectoryName(_file);
            return Directory.Exists(Path.Combine(dir, "rebase-merge")) || Directory.Exists(Path.Combine(dir, "rebase-apply"));
        }

        private async Task<string> ResolveAsync(string reference)
        {
            var query = new Commands.QueryRevisionByRefName(_repo, $"--verify --quiet --end-of-options {reference.Quoted()}")
            {
                RaiseError = false,
                AllowPrompt = false,
            };
            var sha = await query.GetResultAsync();
            return IsCommitId(sha) ? sha : null;
        }

        public static bool IsCommitId(string value) => value is { Length: 40 or 64 } && value.All(Uri.IsHexDigit);

        private OperationHistory Update(Func<OperationHistory, bool> change)
        {
            lock (_gate)
            {
                try
                {
                    var format = JsonCodeGen.Default.OperationHistory;
                    var state = new OperationHistory();
                    if (File.Exists(_file))
                    {
                        using var input = File.OpenRead(_file);
                        if (input.Length > 2_000_000)
                            return null;
                        state = JsonSerializer.Deserialize(input, format);
                        if (state?.Entries == null || state.Entries.Any(x => x == null))
                            return null;
                    }

                    var cutoff = DateTime.UtcNow.AddDays(-30);
                    var dirty = state.Entries.RemoveAll(x => x.Time.ToUniversalTime() < cutoff) > 0;
                    dirty |= change?.Invoke(state) == true;
                    if (state.Entries.Count > 200)
                    {
                        state.Entries.RemoveRange(200, state.Entries.Count - 200);
                        dirty = true;
                    }

                    if (dirty)
                    {
                        var tmp = _file + "." + Guid.NewGuid().ToString("N");
                        try
                        {
                            using (var output = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write))
                                JsonSerializer.Serialize(output, state, format);
                            File.Move(tmp, _file, true);
                        }
                        finally
                        {
                            File.Delete(tmp);
                        }
                    }
                    return state;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException)
                {
                    return null;
                }
            }
        }

        private static readonly object _gate = new();
        private readonly string _repo;
        private readonly string _file;
        private readonly Action _warn;
    }
}
