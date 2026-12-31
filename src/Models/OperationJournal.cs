using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace SourceGit.Models
{
    public enum OperationKind { Reset, DeleteBranch, Amend, Rebase, Reflog }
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

        [JsonIgnore]
        public string Summary => Kind == OperationKind.Reflog ? $"{Time.ToLocalTime():g}  ·  Git reflog" :
            $"{Time.ToLocalTime():g}  ·  {App.Text($"Journal.{Kind}")}  ·  {App.Text($"Journal.{Result}")}";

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
        public async Task<bool> RunAsync(OperationKind kind, Commands.Command command, Func<Task<bool>> run, string reference = "HEAD")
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
            };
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
                    item.Result = (kind == OperationKind.DeleteBranch) == (after == null) ? OperationResult.Success : OperationResult.Unknown;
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
