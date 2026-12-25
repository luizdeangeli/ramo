using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    /// <summary>
    ///     A question to the AI agent chosen in the preferences. The answer is only a suggestion: nothing is changed in the repository.
    /// </summary>
    public class AgentTask : ObservableObject
    {
        public string Title { get; }

        public string Status
        {
            get => _status;
            private set => SetProperty(ref _status, value);
        }

        public string Response
        {
            get => _response;
            private set => SetProperty(ref _response, value);
        }

        public string Error
        {
            get => _error;
            private set => SetProperty(ref _error, value);
        }

        public bool IsRunning
        {
            get => _isRunning;
            private set => SetProperty(ref _isRunning, value);
        }

        /// <summary>
        ///     Files that may hold secrets. While it's not empty, nothing was sent and the user must choose what to do.
        /// </summary>
        public List<string> SensitiveFiles
        {
            get => _sensitiveFiles;
            private set => SetProperty(ref _sensitiveFiles, value);
        }

        public bool IsCommitMessage { get; private init; }

        private AgentTask(Repository repo, AI.CliAgent agent, string title, Func<CancellationToken, Task<string>> readDiff, Func<CancellationToken, Task<string>> readMessages, Func<string, string, string> toPrompt)
        {
            _repo = repo;
            _agent = agent;
            _readDiff = readDiff;
            _readMessages = readMessages;
            _toPrompt = toPrompt;
            Title = title;
        }

        public static AgentTask WriteCommitMessage(Repository repo, AI.CliAgent agent, List<Models.Change> changes)
        {
            var pref = Preferences.Instance;
            var sendRecent = pref.AISendRecentMessages && string.IsNullOrWhiteSpace(pref.AICommitRules);
            return new AgentTask(repo, agent, App.Text("AIAgent.CommitMessage"),
                token => ReadStagedAsync(repo, changes, token),
                sendRecent ? async token => AI.AgentPrompts.RemoveSecrets(await Commands.ReadForAI.RecentMessages(repo.FullPath).ReadAsync(token)) : null,
                (diff, recent) => AI.AgentPrompts.CommitMessage(Language, repo.CurrentBranch?.Name ?? "HEAD", pref.AICommitRules, recent, diff))
            { IsCommitMessage = true };
        }

        public static AgentTask Review(Repository repo, AI.CliAgent agent, List<Models.Change> changes)
        {
            return new AgentTask(repo, agent, App.Text("AIAgent.Review"),
                token => ReadStagedAsync(repo, changes, token),
                null,
                (diff, _) => AI.AgentPrompts.Review(Language, diff));
        }

        public static AgentTask ExplainLocalChanges(Repository repo, AI.CliAgent agent, List<Models.Change> changes, bool isStaged)
        {
            return new AgentTask(repo, agent, App.Text("AIAgent.Explain"),
                token => isStaged ? ReadStagedAsync(repo, changes, token) : ReadUnstagedAsync(repo, changes, token),
                null,
                (diff, _) => AI.AgentPrompts.Explain(Language, "Changes that were not committed yet.", diff));
        }

        public static AgentTask ExplainCommit(Repository repo, AI.CliAgent agent, Models.Commit commit, Models.Change change = null)
        {
            var files = change == null ? null : GetPaths([change]);
            return new AgentTask(repo, agent, App.Text("AIAgent.ExplainTitle", change == null ? commit.SHA.Substring(0, 10) : change.Path),
                token => Commands.ReadForAI.Commit(repo.FullPath, commit.SHA, files).ReadAsync(token),
                token => Commands.ReadForAI.Message(repo.FullPath, commit.SHA).ReadAsync(token),
                (diff, message) => AI.AgentPrompts.Explain(Language, $"{(change == null ? "A commit" : "One file of a commit")}, with this message:\n{message}", diff));
        }

        public static AgentTask ExplainBranch(Repository repo, AI.CliAgent agent, Models.Branch branch, Models.Branch current)
        {
            return new AgentTask(repo, agent, App.Text("AIAgent.ExplainTitle", $"{current.FriendlyName} → {branch.FriendlyName}"),
                token => Commands.ReadForAI.Range(repo.FullPath, current.Head, branch.Head).ReadAsync(token),
                token => Commands.ReadForAI.Subjects(repo.FullPath, current.Head, branch.Head).ReadAsync(token),
                (diff, subjects) => AI.AgentPrompts.Explain(Language, $"What the branch {branch.FriendlyName} has that {current.FriendlyName} doesn't. Commits:\n{subjects}", diff));
        }

        public async Task StartAsync()
        {
            var token = Restart();
            Status = App.Text("AIAgent.Reading");

            await RunAsync(token, async () =>
            {
                _package = AI.DiffPackage.Parse(await _readDiff(token));
                if (_package.Files.Count == 0)
                    throw new InvalidOperationException(App.Text("AIAgent.NoChanges"));

                // Everything is read before asking, so that what is sent is what the user has decided about.
                _messages = _readMessages == null ? string.Empty : await _readMessages(token);

                var sensitive = _package.SensitiveFiles;
                if (HasSecretInMessages)
                    sensitive.Add(App.Text("AIAgent.Sensitive.Messages"));
                if (sensitive.Count > 0)
                {
                    token.ThrowIfCancellationRequested();
                    Status = string.Empty;
                    SensitiveFiles = sensitive;
                    return;
                }

                await SendAsync(false, token);
            });
        }

        /// <summary>
        ///     Continues after the user has decided about the files that may hold secrets.
        /// </summary>
        public async Task ContinueAsync(bool includeSensitive)
        {
            var token = Restart();
            await RunAsync(token, () => SendAsync(includeSensitive, token));
        }

        public void Use()
        {
            if (IsCommitMessage && !string.IsNullOrEmpty(_response))
                _repo.SetCommitMessage(_response);
        }

        public void Cancel()
        {
            _cancel?.Cancel();
            if (IsRunning)
            {
                IsRunning = false;
                Status = App.Text("AIAgent.Cancelled");
            }
        }

        private bool HasSecretInMessages => AI.DiffPackage.HasSecret(_messages);

        private static string Language
        {
            get
            {
                var key = Preferences.Instance.Locale;
                var locale = Models.Locale.Supported.Find(x => x.Key.Equals(key, StringComparison.Ordinal));
                return $"{locale?.Name} ({key})";
            }
        }

        private CancellationToken Restart()
        {
            _cancel?.Cancel();
            _cancel = new CancellationTokenSource();
            SensitiveFiles = [];
            Response = string.Empty;
            Error = string.Empty;
            IsRunning = true;
            return _cancel.Token;
        }

        private async Task SendAsync(bool includeSensitive, CancellationToken token)
        {
            var (diff, count, isCut) = _package.Build(includeSensitive);
            if (count == 0)
                throw new InvalidOperationException(App.Text("AIAgent.NothingLeft"));

            var messages = HasSecretInMessages && !includeSensitive ? "[not included: it may hold secrets]" : _messages;
            if (messages.Length > MAX_CHARS_OF_MESSAGES)
            {
                messages = $"{messages.Substring(0, MAX_CHARS_OF_MESSAGES)}\n[the rest was cut]";
                isCut = true;
            }

            var prompt = _toPrompt(diff, messages);
            token.ThrowIfCancellationRequested();

            var size = $"{Math.Max(1, prompt.Length / 1024)} KB";
            var suffix = isCut ? $" {App.Text("AIAgent.Cut")}" : string.Empty;
            Status = App.Text("AIAgent.Waiting", _agent.Name, _agent.Vendor, count, size) + suffix;

            var answer = await _agent.AskAsync(prompt, AI.CliAgent.DefaultTimeout, token);
            token.ThrowIfCancellationRequested();

            Response = AI.AgentPrompts.CleanAnswer(answer);
            Status = App.Text("AIAgent.Done", _agent.Name, _agent.Vendor, count, size) + suffix;
        }

        private async Task RunAsync(CancellationToken token, Func<Task> action)
        {
            try
            {
                await action();
            }
            catch (Exception e)
            {
                // Another request may be running already.
                if (token.IsCancellationRequested)
                    return;

                Status = string.Empty;
                Error = e.Message;
            }

            if (!token.IsCancellationRequested)
                IsRunning = false;
        }

        private static async Task<string> ReadStagedAsync(Repository repo, List<Models.Change> changes, CancellationToken token)
        {
            var amend = changes.Count > 0 ? changes[0].DataForAmend?.ParentSHA : null;
            return await Commands.ReadForAI.Staged(repo.FullPath, amend, GetPaths(changes)).ReadAsync(token);
        }

        private static async Task<string> ReadUnstagedAsync(Repository repo, List<Models.Change> changes, CancellationToken token)
        {
            var untracked = changes.FindAll(x => x.WorkTree == Models.ChangeState.Untracked);
            var tracked = changes.FindAll(x => x.WorkTree != Models.ChangeState.Untracked);
            var parts = new List<string>();

            if (tracked.Count > 0)
                parts.Add(await Commands.ReadForAI.Unstaged(repo.FullPath, GetPaths(tracked)).ReadAsync(token));

            var left = Commands.ReadForAI.MaxChars - (parts.Count > 0 ? parts[0].Length : 0);
            foreach (var change in untracked)
            {
                parts.Add(await Commands.ReadForAI.Untracked(repo.FullPath, change.Path).ReadAsync(token, left));
                left -= parts[^1].Length;
            }

            return string.Join('\n', parts);
        }

        private static List<string> GetPaths(List<Models.Change> changes)
        {
            var paths = new List<string>();
            foreach (var change in changes)
            {
                if (!string.IsNullOrEmpty(change.OriginalPath) && !change.OriginalPath.Equals(change.Path, StringComparison.Ordinal))
                    paths.Add(change.OriginalPath);
                paths.Add(change.Path);
            }

            return paths;
        }

        private const int MAX_CHARS_OF_MESSAGES = 20_000;

        private readonly Repository _repo = null;
        private readonly AI.CliAgent _agent = null;
        private readonly Func<CancellationToken, Task<string>> _readDiff = null;
        private readonly Func<CancellationToken, Task<string>> _readMessages = null;
        private readonly Func<string, string, string> _toPrompt = null;
        private string _messages = string.Empty;
        private AI.DiffPackage _package = null;
        private CancellationTokenSource _cancel = null;
        private List<string> _sensitiveFiles = [];
        private string _status = string.Empty;
        private string _response = string.Empty;
        private string _error = string.Empty;
        private bool _isRunning = false;
    }
}
