using System;
using System.ClientModel;
using System.ClientModel.Primitives;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

using Azure.AI.OpenAI;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenAI;

namespace SourceGit.AI
{
    public class Service : ObservableObject
    {
        public string Name
        {
            get => _name;
            set => SetProperty(ref _name, value);
        }

        public string Server
        {
            get => _server;
            set
            {
                if (SetProperty(ref _server, value))
                {
                    OnPropertyChanged(nameof(HasValidApiKey));
                    OnPropertyChanged(nameof(HasUnsafeServer));
                }
            }
        }

        [JsonIgnore]
        public bool HasValidApiKey
        {
            get => ApiKeyManager.Get(Server) != null;
        }

        [JsonIgnore]
        public bool HasUnsafeServer
        {
            get => !string.IsNullOrWhiteSpace(Server) && !IsSafeServer(Server);
        }

        [JsonIgnore]
        public string CachedApiKey
        {
            get;
            set;
        } = string.Empty;

        [JsonIgnore]
        public List<string> CachedAvailableModels
        {
            get;
            set;
        } = [];

        public string Model
        {
            get => _model;
            set
            {
                if (SetProperty(ref _model, value))
                {
                    if (!_autoFetchAvailableModels)
                    {
                        if (string.IsNullOrEmpty(value))
                            CachedAvailableModels = [];
                        else
                            CachedAvailableModels = [_model];
                    }
                }
            }
        }

        public bool AutoFetchAvailableModels
        {
            get => _autoFetchAvailableModels;
            set
            {
                if (SetProperty(ref _autoFetchAvailableModels, value))
                {
                    if (!value && !string.IsNullOrEmpty(_model))
                        CachedAvailableModels = [_model];
                    else
                        CachedAvailableModels = [];
                }
            }
        }

        public string ReasoningEffortLevel
        {
            get => _reasoningEffortLevel;
            set => SetProperty(ref _reasoningEffortLevel, value);
        }

        public string AdditionalPrompt
        {
            get;
            set;
        } = string.Empty;

        public string ExtraHeaders
        {
            get;
            set;
        } = string.Empty;

        /// <summary>
        ///     The code and the key can't go without encryption, unless they don't leave this computer.
        /// </summary>
        public static bool IsSafeServer(string server)
        {
            return Uri.TryCreate(server, UriKind.Absolute, out var uri) && Models.HostingAccount.IsSafe(uri);
        }

        public async Task<OpenAIClient> GetOpenAIClientAsync(CancellationToken cancellation)
        {
            if (!IsSafeServer(Server))
                throw new InvalidOperationException(App.Text("AIAssistant.UnsafeServer"));

            if (string.IsNullOrEmpty(CachedApiKey))
            {
                var apiKey = ApiKeyManager.Get(Server);
                if (apiKey == null)
                {
                    throw new InvalidOperationException(
                        $"No API key configured for '{Server}'. " +
                        "Please set it in Preferences → AI. " +
                        "If you upgraded from an older version, your previous key was not migrated and must be re-configured.");
                }

                // `GetRawApiKey` may return null when the environment variable is missing.
                CachedApiKey = await Task.Run(apiKey.GetRawApiKey, cancellation).WaitAsync(cancellation) ?? string.Empty;
                if (string.IsNullOrEmpty(CachedApiKey))
                {
                    throw new InvalidOperationException(apiKey.Storage switch
                    {
                        ApiKeyStorage.EnvironmentVariable =>
                            $"Environment variable '{apiKey.KeyToAccess}' is not set or is empty.",
                        ApiKeyStorage.SystemKeychain =>
                            $"Failed to read the API key for '{Server}' from the system keychain.",
                        _ =>
                            $"The API key for '{Server}' is empty. Please re-configure it in Preferences → AI.",
                    });
                }
            }

            var credential = new ApiKeyCredential(CachedApiKey);
            if (Server.Contains("openai.azure.com/", StringComparison.Ordinal))
            {
                var azureOptions = new AzureOpenAIClientOptions() { Transport = _transport };
                if (!string.IsNullOrEmpty(ExtraHeaders))
                    azureOptions.AddPolicy(new ExtraHeadersPolicy(ExtraHeaders), PipelinePosition.PerCall);
                return new AzureOpenAIClient(new Uri(Server), credential, azureOptions);
            }

            var options = new OpenAIClientOptions() { Endpoint = new Uri(Server), Transport = _transport };
            if (!string.IsNullOrEmpty(ExtraHeaders))
                options.AddPolicy(new ExtraHeadersPolicy(ExtraHeaders), PipelinePosition.PerCall);
            return new OpenAIClient(credential, options);
        }

        // A redirect would take the code and the extra headers to a server that the user didn't choose.
        private static readonly HttpClientPipelineTransport _transport = new(new HttpClient(new SocketsHttpHandler()
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
        {
            Timeout = Timeout.InfiniteTimeSpan, // The client has its own limit.
        });

        private string _name = string.Empty;
        private string _server = string.Empty;
        private string _model = string.Empty;
        private string _reasoningEffortLevel = Options.IgnoredReasoningEffortLevel;
        private bool _autoFetchAvailableModels = true;
    }
}
