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
            var turns = new List<AI.ChatTurn>();
            foreach (var message in Messages)
                turns.Add(new AI.ChatTurn(message.FromUser, message.Text));
            turns.Add(new AI.ChatTurn(true, question));

            var (prompt, dropped) = AI.AgentPrompts.Chat(Language, state, turns);
            if (prompt == null)
            {
                Error = App.Text("AIChat.TooLong");
                return;
            }

            var asked = new AgentChatMessage() { FromUser = true, Author = App.Text("AIChat.You"), Text = question, State = state };
            Messages.Add(asked);
            Input = string.Empty;

            _cancel = new CancellationTokenSource();
            var token = _cancel.Token;
            IsRunning = true;
            Status = App.Text("AIChat.Waiting", _agent.Name) + (dropped > 0 ? $" {App.Text("AIChat.Dropped")}" : string.Empty);

            try
            {
                var answer = await _agent.AskAsync(prompt, AI.CliAgent.DefaultTimeout, token);
                token.ThrowIfCancellationRequested();
                Messages.Add(new AgentChatMessage() { Author = _agent.Name, Text = answer.ReplaceLineEndings("\n").Trim() });
                Status = dropped > 0 ? App.Text("AIChat.Dropped") : string.Empty;
            }
            catch (Exception e)
            {
                // A question without an answer leaves the conversation, and goes back to the input to be sent again.
                Messages.Remove(asked);
                if (string.IsNullOrEmpty(_input))
                    Input = question;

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
        private bool _isRunning = false;
        private string _status = string.Empty;
        private string _error = string.Empty;
    }
}
