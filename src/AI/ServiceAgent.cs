using System;
using System.Threading;
using System.Threading.Tasks;

using OpenAI.Chat;

namespace SourceGit.AI
{
    /// <summary>
    ///     Takes the actions of the agents to a service with an API key. The service receives only the text, in a single request
    ///     without tools, with the same rules of address and key of <see cref="Service"/>.
    /// </summary>
    public class ServiceAgent : CliAgent
    {
        public ServiceAgent(Service service) : base(CliAgentType.Service, string.Empty)
        {
            _service = service;
            _server = service.Server;
            Name = string.IsNullOrWhiteSpace(service.Name) ? "API" : service.Name.Trim();
            Vendor = Uri.TryCreate(_server, UriKind.Absolute, out var uri) ? uri.Host : _server;
            Model = service.Model ?? string.Empty;
            Effort = Options.IgnoredReasoningEffortLevel.Equals(service.ReasoningEffortLevel, StringComparison.OrdinalIgnoreCase) ? string.Empty : service.ReasoningEffortLevel ?? string.Empty;
        }

        public override async Task<string> AskAsync(string prompt, TimeSpan timeout, CancellationToken cancellation)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limit.CancelAfter(timeout);

            try
            {
                var client = (await _service.GetOpenAIClientAsync(_server, limit.Token).ConfigureAwait(false)).GetChatClient(Model);
                var options = new ChatCompletionOptions();
#pragma warning disable OPENAI001
                if (Effort.Length > 0)
                    options.ReasoningEffortLevel = new ChatReasoningEffortLevel(Effort);
#pragma warning restore OPENAI001

                ChatCompletion completion = await client.CompleteChatAsync([new UserChatMessage(prompt)], options, limit.Token).ConfigureAwait(false);
                var text = completion.Content.Count > 0 ? completion.Content[0].Text?.Trim() : null;
                if (string.IsNullOrEmpty(text))
                    throw new InvalidOperationException(App.Text("AIAgent.EmptyAnswer", Name));
                return text;
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                throw new TimeoutException(App.Text("AIAgent.Timeout", Name, (int)Math.Ceiling(timeout.TotalMinutes)));
            }
        }

        private readonly Service _service;
        private readonly string _server;
    }
}
