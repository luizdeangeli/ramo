using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public class AgentChatMessage
    {
        public bool FromUser { get; init; }
        public string Author { get; init; }
        public string Text { get; init; }

        /// <summary>
        ///     The summary of the repository that went with this question. Empty when nothing went.
        /// </summary>
        public string State { get; init; } = string.Empty;

        /// <summary>
        ///     The changes that went with this question. Null when nothing went.
        /// </summary>
        public AgentChatAttachment Attachment { get; init; }

        /// <summary>
        ///     The operations of an answer that have a dialog in Ramo.
        /// </summary>
        public List<AI.ChatAction> Actions { get; init; } = [];

        public bool HasAttachment => Attachment != null;
        public bool HasActions => Actions.Count > 0;
    }

    /// <summary>
    ///     Changes chosen by the user to go with the next question: a commit, files or what a branch has.
    /// </summary>
    public class AgentChatAttachment
    {
        public string Title { get; init; }
        public string Text { get; init; }
        public string Info { get; init; }
    }

    /// <summary>
    ///     A conversation with the AI agent chosen in the preferences. The agent only answers with text: it runs without tools,
    ///     out of the repository, and receives what the user typed and, only when asked, a summary of the repository without the content of any file.
    /// </summary>
    public class AgentChat : ObservableObject
    {
        public const int MaxPathsInState = 50;

        public string Title => App.Text("AIChat.Title");
        public string Destination => _agent.Description;
        public AvaloniaList<AgentChatMessage> Messages { get; } = [];

        public string Input
        {
            get => _input;
            set => SetProperty(ref _input, value);
        }

        /// <summary>
        ///     Off by default: the names of branches and files are sent only when the user asks.
        /// </summary>
        public bool IncludeState
        {
            get => _includeState;
            set => SetProperty(ref _includeState, value);
        }

        public bool IsRunning
        {
            get => _isRunning;
            private set => SetProperty(ref _isRunning, value);
        }

        /// <summary>
        ///     Goes with the next question, and is shown before that.
        /// </summary>
        public AgentChatAttachment Attachment
        {
            get => _attachment;
            private set
            {
                if (SetProperty(ref _attachment, value))
                    OnPropertyChanged(nameof(HasAttachment));
            }
        }

        public bool HasAttachment => _attachment != null;
        public Repository Repository => _repo;

        public string Status
        {
            get => _status;
            private set => SetProperty(ref _status, value);
        }

        public string Error
        {
            get => _error;
            private set => SetProperty(ref _error, value);
        }

        public AgentChat(Repository repo, AI.CliAgent agent)
        {
            _repo = repo;
            _agent = agent;
        }

        /// <summary>
        ///     A chat that starts with changes attached. They are read when the window opens, with <see cref="LoadAttachmentAsync"/>.
        /// </summary>
        public static AgentChat About(Repository repo, AI.CliAgent agent, string title, Func<CancellationToken, Task<string>> read)
        {
            return new AgentChat(repo, agent) { _pendingTitle = title, _pendingRead = read };
        }

        public async Task LoadAttachmentAsync()
        {
            if (_pendingRead == null || IsRunning)
                return;

            var read = _pendingRead;
            _pendingRead = null;
            _cancel = new CancellationTokenSource();
            var token = _cancel.Token;
            IsRunning = true;
            Error = string.Empty;
            Status = App.Text("AIAgent.Reading");

            try
            {
                var package = AI.DiffPackage.Parse(await read(token));
                token.ThrowIfCancellationRequested();
                if (package.Files.Count == 0)
                    throw new InvalidOperationException(App.Text("AIAgent.NoChanges"));

                // The files that may hold secrets never go with a chat: there is no question to ask here.
                var (text, count, isCut) = package.Build(false);
                if (count == 0)
                    throw new InvalidOperationException(App.Text("AIAgent.NothingLeft"));

                if (text.Length > AI.AgentPrompts.MaxChatAttachmentChars)
                {
                    text = $"{text[..AI.AgentPrompts.MaxChatAttachmentChars]}\n[the rest was cut]";
                    isCut = true;
                }

                var info = App.Text("AIChat.Attachment.Info", count, $"{Math.Max(1, text.Length / 1024)} KB");
                var hidden = package.SensitiveFiles.Count;
                if (hidden > 0)
                    info += $" {App.Text("AIChat.Attachment.Hidden", hidden)}";
                if (isCut)
                    info += $" {App.Text("AIAgent.Cut")}";

                Attachment = new AgentChatAttachment() { Title = _pendingTitle, Text = text, Info = info };
                Status = string.Empty;
            }
            catch (Exception e)
            {
                Status = string.Empty;
                if (!token.IsCancellationRequested)
                    Error = e.Message;
            }
            finally
            {
                IsRunning = false;
            }
        }

        public void RemoveAttachment()
        {
            if (!IsRunning)
                Attachment = null;
        }

        /// <summary>
        ///     Finds what an operation of an answer refers to, so that its dialog can be opened. Returns null, with the reason in
        ///     <see cref="Error"/>, when the target doesn't exist in this repository.
        /// </summary>
        public async Task<Popup> CreatePopupAsync(AI.ChatAction action)
        {
            Error = string.Empty;
            var current = _repo?.CurrentBranch;
            if (_repo == null || current == null || !_repo.CanCreatePopup())
            {
                Error = App.Text("AIChat.Action.Busy");
                return null;
            }

            switch (action.Kind)
            {
                case AI.ChatActionKind.Stash:
                    return new StashChanges(_repo, null);
                case AI.ChatActionKind.Pull:
                    return new Pull(_repo, null);
                case AI.ChatActionKind.Push:
                    return new Push(_repo, null);
                case AI.ChatActionKind.Fetch:
                    return new Fetch(_repo);
                case AI.ChatActionKind.Branch:
                    return new CreateBranch(_repo, current) { Name = action.Target };
            }

            var branch = _repo.Branches.Find(x => x.FriendlyName.Equals(action.Target, StringComparison.Ordinal));
            if (branch != null && action.Kind == AI.ChatActionKind.Merge)
                return new Merge(_repo, branch, current.Name, false);
            if (branch != null && action.Kind == AI.ChatActionKind.Rebase)
                return new Rebase(_repo, current, branch);

            var commit = await new Commands.QuerySingleCommit(_repo.FullPath, action.Target) { RaiseError = false }.GetResultAsync();
            if (commit == null)
            {
                Error = App.Text("AIChat.Action.NotFound", action.Target);
                return null;
            }

            return action.Kind switch
            {
                AI.ChatActionKind.Reset => new Reset(_repo, current, commit),
                AI.ChatActionKind.Revert => new Revert(_repo, commit),
                AI.ChatActionKind.CherryPick => new CherryPick(_repo, [commit]),
                AI.ChatActionKind.Rebase => new Rebase(_repo, current, commit),
                _ => new Merge(_repo, commit, current.Name),
            };
        }

        public async Task SendAsync()
        {
            var question = _input?.Trim() ?? string.Empty;
            if (IsRunning || question.Length == 0)
                return;

            Error = string.Empty;
            Status = string.Empty;

            // The same check of the changes: a pasted output may carry a token.
            if (AI.DiffPackage.HasSecret(question))
            {
                Error = App.Text("AIChat.Secret");
                return;
            }

            var state = _includeState ? DescribeState(_repo) : string.Empty;
            var attachment = _attachment;
            var turns = new List<AI.ChatTurn>();
            foreach (var message in Messages)
                turns.Add(new AI.ChatTurn(message.FromUser, AI.AgentPrompts.ChatQuestion(message.Text, message.Attachment?.Title, message.Attachment?.Text)));
            turns.Add(new AI.ChatTurn(true, AI.AgentPrompts.ChatQuestion(question, attachment?.Title, attachment?.Text)));

            var (prompt, dropped) = AI.AgentPrompts.Chat(Language, state, turns);
            if (prompt == null)
            {
                Error = App.Text("AIChat.TooLong");
                return;
            }

            var asked = new AgentChatMessage() { FromUser = true, Author = App.Text("AIChat.You"), Text = question, State = state, Attachment = attachment };
            Messages.Add(asked);
            Input = string.Empty;
            Attachment = null;

            _cancel = new CancellationTokenSource();
            var token = _cancel.Token;
            IsRunning = true;
            Status = App.Text("AIChat.Waiting", _agent.Name) + (dropped > 0 ? $" {App.Text("AIChat.Dropped")}" : string.Empty);

            try
            {
                var answer = await _agent.AskAsync(prompt, AI.CliAgent.DefaultTimeout, token);
                token.ThrowIfCancellationRequested();
                var text = answer.ReplaceLineEndings("\n").Trim();
                Messages.Add(new AgentChatMessage() { Author = _agent.Name, Text = text, Actions = _repo == null ? [] : AI.ChatActions.Find(text) });
                Status = dropped > 0 ? App.Text("AIChat.Dropped") : string.Empty;
            }
            catch (Exception e)
            {
                // A question without an answer leaves the conversation, and goes back to the input to be sent again.
                Messages.Remove(asked);
                if (string.IsNullOrEmpty(_input))
                    Input = question;
                Attachment ??= attachment;

                var cancelled = token.IsCancellationRequested;
                Status = cancelled ? App.Text("AIAgent.Cancelled") : string.Empty;
                Error = cancelled ? string.Empty : e.Message;
            }
            finally
            {
                IsRunning = false;
            }
        }

        public void Cancel()
        {
            _cancel?.Cancel();
        }

        public void Clear()
        {
            Cancel();
            Messages.Clear();
            Attachment = null;
            Error = string.Empty;
            Status = string.Empty;
        }

        public static string DescribeState(Repository repo)
        {
            var working = repo?.WorkingCopy;
            return DescribeState(repo?.CurrentBranch, working?.InProgressContext?.Name, working?.Staged, working?.Unstaged);
        }

        /// <summary>
        ///     Names only, never the content. The files that usually hold secrets are counted, but not named.
        /// </summary>
        public static string DescribeState(Models.Branch current, string operation, List<Models.Change> staged, List<Models.Change> unstaged)
        {
            var builder = new StringBuilder();
            if (current == null)
            {
                builder.AppendLine("Current branch: unknown");
            }
            else
            {
                builder.Append("Current branch: ").AppendLine(current.Name);
                if (current.IsDetachedHead)
                    builder.AppendLine("HEAD is detached.");
                if (string.IsNullOrEmpty(current.Upstream))
                    builder.AppendLine("Upstream: none");
                else
                    builder.Append("Upstream: ").Append(current.Upstream).Append(" (").Append(current.Ahead.Count).Append(" ahead, ").Append(current.Behind.Count).AppendLine(" behind)");
            }

            if (!string.IsNullOrEmpty(operation))
                builder.Append("Operation in progress: ").AppendLine(operation);

            AppendChanges(builder, "Staged files", staged, true);
            AppendChanges(builder, "Files with changes that are not staged", unstaged, false);
            return builder.ToString().TrimEnd();
        }

        private static void AppendChanges(StringBuilder builder, string title, List<Models.Change> changes, bool staged)
        {
            var count = changes?.Count ?? 0;
            builder.Append(title).Append(": ").Append(count).AppendLine();
            if (count == 0)
                return;

            var shown = 0;
            var hidden = 0;
            foreach (var change in changes)
            {
                if (AI.DiffPackage.IsSensitivePath(change.Path) || change.Path.Contains('\n'))
                {
                    hidden++;
                }
                else if (shown < MaxPathsInState)
                {
                    builder.Append("- ").Append(staged ? change.Index : change.WorkTree).Append(": ").AppendLine(change.Path);
                    shown++;
                }
            }

            if (hidden > 0)
                builder.Append("- [").Append(hidden).AppendLine(" not named: they may hold secrets]");
            if (count - hidden > shown)
                builder.Append("- [").Append(count - hidden - shown).AppendLine(" more]");
        }

        private static string Language
        {
            get
            {
                var key = Preferences.Instance.Locale;
                var locale = Models.Locale.Supported.Find(x => x.Key.Equals(key, StringComparison.Ordinal));
                return $"{locale?.Name} ({key})";
            }
        }

        private readonly Repository _repo;
        private readonly AI.CliAgent _agent;
        private CancellationTokenSource _cancel = null;
        private string _input = string.Empty;
        private bool _includeState = false;
        private AgentChatAttachment _attachment = null;
        private string _pendingTitle = null;
        private Func<CancellationToken, Task<string>> _pendingRead = null;
        private bool _isRunning = false;
        private string _status = string.Empty;
        private string _error = string.Empty;
    }
}
