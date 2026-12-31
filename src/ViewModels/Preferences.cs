using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public class Preferences : ObservableObject
    {
        [JsonIgnore]
        public static Preferences Instance
        {
            get
            {
                if (_instance != null)
                    return _instance;

                _instance = Load(FilePath);
                _instance._isLoading = false;

                _instance.PrepareGit();
                _instance.PrepareShellOrTerminal();
                _instance.PrepareExternalDiffMergeTool();
                _instance.PrepareWorkspaces();

                return _instance;
            }
        }

        public string Locale
        {
            get => _locale;
            set
            {
                if (SetProperty(ref _locale, value) && !_isLoading)
                {
                    App.SetLocale(value);
                    RefreshLocalizedLabels();
                }
            }
        }

        [JsonIgnore]
        public List<LocalizedText> CommitSearchMethodLabels { get; } =
        [
            new("Repository.Search.BySHA"),
            new("Repository.Search.ByAuthor"),
            new("Repository.Search.ByMessage"),
            new("Repository.Search.ByPath"),
            new("Repository.Search.ByContent"),
        ];

        [JsonIgnore]
        public List<LocalizedText> CustomActionScopeLabels { get; } =
        [
            new("Configure.CustomAction.Scope.Repository"),
            new("Configure.CustomAction.Scope.Commit"),
            new("Configure.CustomAction.Scope.Branch"),
            new("Configure.CustomAction.Scope.Tag"),
            new("Configure.CustomAction.Scope.Remote"),
            new("Configure.CustomAction.Scope.File"),
        ];

        public string Theme
        {
            get => _theme;
            set
            {
                if (SetProperty(ref _theme, value) && !_isLoading)
                    App.SetTheme(_theme, _themeOverrides);
            }
        }

        public string ThemeOverrides
        {
            get => _themeOverrides;
            set
            {
                if (SetProperty(ref _themeOverrides, value) && !_isLoading)
                    App.SetTheme(_theme, value);
            }
        }

        public string DefaultFontFamily
        {
            get => _defaultFontFamily;
            set
            {
                if (SetProperty(ref _defaultFontFamily, value) && !_isLoading)
                    App.SetFonts(value, _monospaceFontFamily);
            }
        }

        public string MonospaceFontFamily
        {
            get => _monospaceFontFamily;
            set
            {
                if (SetProperty(ref _monospaceFontFamily, value) && !_isLoading)
                    App.SetFonts(_defaultFontFamily, value);
            }
        }

        public bool UseSystemWindowFrame
        {
            get => Native.OS.UseSystemWindowFrame;
            set => Native.OS.UseSystemWindowFrame = value;
        }

        public double DefaultFontSize
        {
            get => _defaultFontSize;
            set => SetProperty(ref _defaultFontSize, value);
        }

        public double EditorFontSize
        {
            get => _editorFontSize;
            set => SetProperty(ref _editorFontSize, value);
        }

        public int EditorTabWidth
        {
            get => _editorTabWidth;
            set => SetProperty(ref _editorTabWidth, value);
        }

        public double Zoom
        {
            get => _zoom;
            set => SetProperty(ref _zoom, value);
        }

        public LayoutInfo Layout
        {
            get => _layout;
            set => SetProperty(ref _layout, value);
        }

        public bool ShowLocalChangesByDefault
        {
            get;
            set;
        } = false;

        public int MaxHistoryCommits
        {
            get => _maxHistoryCommits;
            set => SetProperty(ref _maxHistoryCommits, value);
        }

        public int SubjectGuideLength
        {
            get => _subjectGuideLength;
            set => SetProperty(ref _subjectGuideLength, value);
        }

        public int DateTimeFormat
        {
            get => Models.DateTimeFormat.ActiveIndex;
            set
            {
                if (value != Models.DateTimeFormat.ActiveIndex &&
                    value >= 0 &&
                    value < Models.DateTimeFormat.Supported.Count)
                {
                    Models.DateTimeFormat.ActiveIndex = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool Use24Hours
        {
            get => Models.DateTimeFormat.Use24Hours;
            set
            {
                if (value != Models.DateTimeFormat.Use24Hours)
                {
                    Models.DateTimeFormat.Use24Hours = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool UseFixedTabWidth
        {
            get => _useFixedTabWidth;
            set => SetProperty(ref _useFixedTabWidth, value);
        }

        public bool UseAutoHideScrollBars
        {
            get => _useAutoHideScrollBars;
            set => SetProperty(ref _useAutoHideScrollBars, value);
        }

        public bool UseGitHubStyleAvatar
        {
            get => _useGitHubStyleAvatar;
            set => SetProperty(ref _useGitHubStyleAvatar, value);
        }

        public bool Check4UpdatesOnStartup
        {
            get => _check4UpdatesOnStartup;
            set => SetProperty(ref _check4UpdatesOnStartup, value);
        }

        public bool CheckRepositoryStatusOnWelcome
        {
            get => _checkRepositoryStatusOnWelcome;
            set => SetProperty(ref _checkRepositoryStatusOnWelcome, value);
        }

        public string IgnoreUpdateTag
        {
            get => _ignoreUpdateTag;
            set => SetProperty(ref _ignoreUpdateTag, value);
        }

        public bool ShowTagsInGraph
        {
            get => _showTagsInGraph;
            set => SetProperty(ref _showTagsInGraph, value);
        }

        public bool UseCompactBranchNamesInGraph
        {
            get => _useCompactBranchNamesInGraph;
            set => SetProperty(ref _useCompactBranchNamesInGraph, value);
        }

        public bool UseTwoColumnsLayoutInHistories
        {
            get => _useTwoColumnsLayoutInHistories;
            set => SetProperty(ref _useTwoColumnsLayoutInHistories, value);
        }

        public bool DisplayTimeAsPeriodInHistories
        {
            get => _displayTimeAsPeriodInHistories;
            set => SetProperty(ref _displayTimeAsPeriodInHistories, value);
        }

        public bool UseSideBySideDiff
        {
            get => _useSideBySideDiff;
            set => SetProperty(ref _useSideBySideDiff, value);
        }

        public bool UseSyntaxHighlighting
        {
            get => _useSyntaxHighlighting;
            set => SetProperty(ref _useSyntaxHighlighting, value);
        }

        public bool IgnoreCRAtEOLInDiff
        {
            get => _ignoreCRAtEOLInDiff;
            set => SetProperty(ref _ignoreCRAtEOLInDiff, value);
        }

        public bool UseStashAndReapplyByDefault
        {
            get;
            set;
        } = false;

        public bool EnableAutoFetch
        {
            get;
            set;
        } = false;

        public int AutoFetchInterval
        {
            get;
            set;
        } = 10;

        public bool IgnoreWhitespaceChangesInDiff
        {
            get => _ignoreWhitespaceChangesInDiff;
            set => SetProperty(ref _ignoreWhitespaceChangesInDiff, value);
        }

        public bool EnableDiffViewWordWrap
        {
            get => _enableDiffViewWordWrap;
            set => SetProperty(ref _enableDiffViewWordWrap, value);
        }

        public bool ShowHiddenSymbolsInDiffView
        {
            get => _showHiddenSymbolsInDiffView;
            set => SetProperty(ref _showHiddenSymbolsInDiffView, value);
        }

        public bool UseFullTextDiff
        {
            get => _useFullTextDiff;
            set => SetProperty(ref _useFullTextDiff, value);
        }

        public int LFSImageActiveIdx
        {
            get => _lfsImageActiveIdx;
            set => SetProperty(ref _lfsImageActiveIdx, value);
        }

        public int ImageDiffActiveIdx
        {
            get => _imageDiffActiveIdx;
            set => SetProperty(ref _imageDiffActiveIdx, value);
        }

        public bool EnableCompactFoldersInChangesTree
        {
            get => _enableCompactFoldersInChangesTree;
            set => SetProperty(ref _enableCompactFoldersInChangesTree, value);
        }

        public Models.ChangeViewMode ChangeViewMode
        {
            get => _changeViewMode;
            set => SetProperty(ref _changeViewMode, value);
        }

        public string GitInstallPath
        {
            get => Native.OS.GitExecutable;
            set
            {
                if (Native.OS.GitExecutable != value)
                {
                    Native.OS.GitExecutable = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(CredentialHelperInUse));
                }
            }
        }

        public string GitDefaultCloneDir
        {
            get => _gitDefaultCloneDir;
            set => SetProperty(ref _gitDefaultCloneDir, value);
        }

        public bool UseLibsecretInsteadOfGCM
        {
            get => Native.OS.CredentialHelper.Equals("libsecret", StringComparison.Ordinal);
            set
            {
                var helper = value ? "libsecret" : "manager";
                if (OperatingSystem.IsLinux() && !Native.OS.CredentialHelper.Equals(helper, StringComparison.Ordinal))
                {
                    Native.OS.CredentialHelper = helper;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(CredentialHelperInUse));
                }
            }
        }

        public string CredentialHelperInUse
        {
            get
            {
                var chosen = $"git-credential-{Native.OS.CredentialHelper}";
                if (Native.OS.IsCredentialHelperInstalled)
                    return App.Text("Preferences.Git.CredentialHelper.InUse", chosen);

                return Native.OS.CanStoreGitCredentials ?
                    App.Text("Preferences.Git.CredentialHelper.Keychain", chosen, Brand.Name) :
                    App.Text("Preferences.Git.CredentialHelper.Missing", chosen, "git-credential-cache");
            }
        }

        public int ShellOrTerminalType
        {
            get => _shellOrTerminalType;
            set
            {
                if (SetProperty(ref _shellOrTerminalType, value) && !_isLoading)
                {
                    if (value >= 0 && value < Models.ShellOrTerminal.Supported.Count)
                        Native.OS.SetShellOrTerminal(Models.ShellOrTerminal.Supported[value]);
                    else
                        Native.OS.SetShellOrTerminal(null);

                    OnPropertyChanged(nameof(ShellOrTerminalPath));
                    OnPropertyChanged(nameof(ShellOrTerminalArgs));
                }
            }
        }

        public string ShellOrTerminalPath
        {
            get => Native.OS.ShellOrTerminal;
            set
            {
                if (value != Native.OS.ShellOrTerminal)
                {
                    Native.OS.ShellOrTerminal = value;
                    OnPropertyChanged();
                }
            }
        }

        public string ShellOrTerminalArgs
        {
            get => Native.OS.ShellOrTerminalArgs;
            set
            {
                if (value != Native.OS.ShellOrTerminalArgs)
                {
                    Native.OS.ShellOrTerminalArgs = value;
                    OnPropertyChanged();
                }
            }
        }

        public int ExternalMergeToolType
        {
            get => Native.OS.ExternalMergerType;
            set
            {
                if (Native.OS.ExternalMergerType != value)
                {
                    Native.OS.ExternalMergerType = value;
                    OnPropertyChanged();

                    if (!_isLoading)
                    {
                        Native.OS.AutoSelectExternalMergeToolExecFile();
                        OnPropertyChanged(nameof(ExternalMergeToolPath));
                        OnPropertyChanged(nameof(ExternalMergeToolDiffArgs));
                        OnPropertyChanged(nameof(ExternalMergeToolMergeArgs));
                    }
                }
            }
        }

        public string ExternalMergeToolPath
        {
            get => Native.OS.ExternalMergerExecFile;
            set
            {
                if (!Native.OS.ExternalMergerExecFile.Equals(value, StringComparison.Ordinal))
                {
                    Native.OS.ExternalMergerExecFile = value;
                    OnPropertyChanged();
                }
            }
        }

        public string ExternalMergeToolDiffArgs
        {
            get => Native.OS.ExternalDiffArgs;
            set
            {
                if (!Native.OS.ExternalDiffArgs.Equals(value, StringComparison.Ordinal))
                {
                    Native.OS.ExternalDiffArgs = value;
                    OnPropertyChanged();
                }
            }
        }

        public string ExternalMergeToolMergeArgs
        {
            get => Native.OS.ExternalMergeArgs;
            set
            {
                if (!Native.OS.ExternalMergeArgs.Equals(value, StringComparison.Ordinal))
                {
                    Native.OS.ExternalMergeArgs = value;
                    OnPropertyChanged();
                }
            }
        }

        public List<RepositoryNode> RepositoryNodes
        {
            get;
            set;
        } = [];

        public List<Workspace> Workspaces
        {
            get;
            set;
        } = [];

        public AvaloniaList<Models.CustomAction> CustomActions
        {
            get;
            set;
        } = [];

        /// <summary>
        ///     The AI agent of the command line. It's off until the user chooses one, because it sends the changes to its vendor.
        /// </summary>
        public AI.CliAgentType AIAgent
        {
            get => _aiAgent;
            set
            {
                if (SetProperty(ref _aiAgent, value))
                {
                    OnPropertyChanged(nameof(AIAgentStatus));
                    OnPropertyChanged(nameof(AIAgentEfforts));
                    OnPropertyChanged(nameof(IsAIAgentChosen));
                    OnPropertyChanged(nameof(HasAIAgentOptions));

                    // Each agent has its own names of models and levels of effort.
                    if (_isLoading)
                        return;
                    AIAgentModel = string.Empty;
                    AIAgentLightModel = string.Empty;
                    AIAgentEffort = string.Empty;
                }
            }
        }

        /// <summary>
        ///     The model asked to the agent. Empty: the agent uses its own default.
        /// </summary>
        public string AIAgentModel
        {
            get => _aiAgentModel;
            set => SetProperty(ref _aiAgentModel, value ?? string.Empty);
        }

        /// <summary>
        ///     The reasoning effort asked to the agent. Empty: the agent uses its own default.
        /// </summary>
        public string AIAgentEffort
        {
            get => _aiAgentEffort;
            set
            {
                // The list of efforts is replaced when the agent changes, and the selection is cleared for a moment.
                if (value != null)
                    SetProperty(ref _aiAgentEffort, value);
            }
        }

        [JsonIgnore]
        public List<string> AIAgentEfforts => AI.CliAgent.GetEfforts(_aiAgent);

        [JsonIgnore]
        public bool IsAIAgentChosen => _aiAgent != AI.CliAgentType.None;

        /// <summary>
        ///     A model for the short texts (messages of commit and stash, names of branches), which don't need the strongest one.
        ///     Empty: the same model of the other actions.
        /// </summary>
        public string AIAgentLightModel
        {
            get => _aiAgentLightModel;
            set => SetProperty(ref _aiAgentLightModel, value ?? string.Empty);
        }

        /// <summary>
        ///     The chosen agent with the chosen model and effort, or null when it's off or not installed.
        /// </summary>
        /// <param name="light">For a short text: uses the light model, when there is one, with the default effort of the agent.</param>
        public AI.CliAgent FindAIAgent(bool light = false)
        {
            if (_aiAgent == AI.CliAgentType.Service)
                return OpenAIServices.Count > 0 ? new AI.ServiceAgent(OpenAIServices[0]) : null;

            if (light && AI.CliAgent.NormalizeModel(_aiAgentLightModel).Length > 0)
                return AI.CliAgent.Find(_aiAgent, _aiAgentLightModel, null);

            return AI.CliAgent.Find(_aiAgent, _aiAgentModel, _aiAgentEffort);
        }

        [JsonIgnore]
        public bool HasAIAgentOptions => _aiAgent is not (AI.CliAgentType.None or AI.CliAgentType.Service);

        public string AICommitRules
        {
            get => _aiCommitRules;
            set => SetProperty(ref _aiCommitRules, value);
        }

        /// <summary>
        ///     Off by default: the recent messages are not part of what the user chose to send.
        /// </summary>
        public bool AISendRecentMessages
        {
            get => _aiSendRecentMessages;
            set => SetProperty(ref _aiSendRecentMessages, value);
        }

        [JsonIgnore]
        public string AIAgentStatus
        {
            get
            {
                if (_aiAgent == AI.CliAgentType.None)
                    return App.Text("Preferences.AI.Agent.Off");

                var agent = FindAIAgent();
                if (agent == null)
                    return App.Text(_aiAgent == AI.CliAgentType.Service ? "Preferences.AI.Agent.NoService" : "AIAgent.NotInstalled");

                return _aiAgent switch
                {
                    AI.CliAgentType.Service => App.Text("Preferences.AI.Agent.ServiceNotice", agent.Description),
                    AI.CliAgentType.Ollama => App.Text("Preferences.AI.Agent.LocalNotice", agent.ExecFile),
                    AI.CliAgentType.Gemini or AI.CliAgentType.Copilot => App.Text("Preferences.AI.Agent.Notice", agent.Vendor, agent.ExecFile) + " " + App.Text("Preferences.AI.Agent.WeakNotice"),
                    _ => App.Text("Preferences.AI.Agent.Notice", agent.Vendor, agent.ExecFile),
                };
            }
        }

        public AvaloniaList<AI.Service> OpenAIServices
        {
            get;
            set;
        } = [];

        /// <summary>
        ///     Their tokens are in the keychain of the system, never in this file.
        /// </summary>
        public AvaloniaList<Models.HostingAccount> HostingAccounts
        {
            get;
            set;
        } = [];

        public bool ShowOrganizationRepositories
        {
            get;
            set;
        } = false;

        [JsonIgnore]
        public bool IsUnreadable
        {
            get;
            private init;
        } = false;

        public void SetCanModify()
        {
            // Only the main window saves the preferences, so only it has to keep a file that could not be read.
            _isReadonly = IsUnreadable && !Models.SettingsFile.Preserve(FilePath);
        }

        public bool IsGitConfigured()
        {
            var path = GitInstallPath;
            return !string.IsNullOrEmpty(path) && File.Exists(path);
        }

        public bool ShouldCheck4UpdateOnStartup()
        {
            // Checked on every startup. Otherwise the notice would disappear when the application is restarted on the same day.
            return _check4UpdatesOnStartup;
        }

        public Workspace GetActiveWorkspace()
        {
            foreach (var w in Workspaces)
            {
                if (w.IsActive)
                    return w;
            }

            var first = Workspaces[0];
            first.IsActive = true;
            return first;
        }

        public void AddNode(RepositoryNode node, RepositoryNode to, bool save)
        {
            var collection = to == null ? RepositoryNodes : to.SubNodes;
            collection.Add(node);
            SortNodes(collection);

            if (save)
                Save();
        }

        public void SortNodes(List<RepositoryNode> collection)
        {
            collection?.Sort((l, r) =>
            {
                if (l.IsRepository != r.IsRepository)
                    return l.IsRepository ? 1 : -1;

                return Models.NumericSort.Compare(l.Name, r.Name);
            });
        }

        public RepositoryNode FindNode(string id)
        {
            return FindNodeRecursive(id, RepositoryNodes);
        }

        public RepositoryNode FindOrCreateGroupRecursive(string path)
        {
            List<RepositoryNode> collection = RepositoryNodes;
            RepositoryNode node = null;

            foreach (var name in path.Split('/'))
            {
                node = FindOrCreateGroupInCollection(collection, name);
                collection = node.SubNodes;
            }

            return node;
        }

        public RepositoryNode FindOrAddNodeByRepositoryPath(string repo, RepositoryNode parent, bool shouldMoveNode, bool save = true)
        {
            var normalized = repo.Replace('\\', '/').TrimEnd('/');

            var node = FindNodeRecursive(normalized, RepositoryNodes);
            if (node == null)
            {
                node = new RepositoryNode()
                {
                    Id = normalized,
                    Name = Path.GetFileName(normalized),
                    Bookmark = 0,
                    IsRepository = true,
                };

                AddNode(node, parent, save);
            }
            else if (shouldMoveNode)
            {
                MoveNode(node, parent, save);
            }

            return node;
        }

        public void MoveNode(RepositoryNode node, RepositoryNode to, bool save)
        {
            if (to == null && RepositoryNodes.Contains(node))
                return;
            if (to != null && to.SubNodes.Contains(node))
                return;

            RemoveNode(node, false);
            AddNode(node, to, false);

            if (save)
                Save();
        }

        public void RemoveNode(RepositoryNode node, bool save)
        {
            RemoveNodeRecursive(node, RepositoryNodes);

            if (save)
                Save();
        }

        public void SortByRenamedNode(RepositoryNode node)
        {
            var container = FindNodeContainer(node, RepositoryNodes);
            SortNodes(container);
            Save();
        }

        public void AutoRemoveInvalidNode()
        {
            RemoveInvalidRepositoriesRecursive(RepositoryNodes);
        }

        public void Save()
        {
            if (_isLoading || _isReadonly)
                return;

            Models.SettingsFile.Write(FilePath, JsonSerializer.Serialize(this, JsonCodeGen.Default.Preferences));
        }

        /// <summary>
        ///     The other processes of this app, such as the password window, are started by git with the C locale and read the language
        ///     from this file.
        /// </summary>
        public void SaveIfNotExists()
        {
            if (!File.Exists(FilePath))
                Save();
        }

        private static string FilePath => Path.Combine(Native.OS.BasicDirectories.ConfigDir, "preference.json");

        public static Preferences Load(string path)
        {
            if (!File.Exists(path))
                return new Preferences();

            try
            {
                using var stream = File.OpenRead(path);
                return JsonSerializer.Deserialize(stream, JsonCodeGen.Default.Preferences) ?? new Preferences() { IsUnreadable = true };
            }
            catch
            {
                return new Preferences() { IsUnreadable = true };
            }
        }

        private static string GetSystemLocale()
        {
            var system = System.Globalization.CultureInfo.CurrentUICulture.Name.Replace('-', '_');
            var supported = Models.Locale.Supported.Find(x => x.Key.Equals(system, StringComparison.OrdinalIgnoreCase));
            return supported?.Key ?? "en_US";
        }

        private void PrepareGit()
        {
            var path = Native.OS.GitExecutable;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                GitInstallPath = Native.OS.FindGitExecutable();
        }

        private void PrepareShellOrTerminal()
        {
            if (_shellOrTerminalType >= 0)
                return;

            for (int i = 0; i < Models.ShellOrTerminal.Supported.Count; i++)
            {
                var shell = Models.ShellOrTerminal.Supported[i];
                if (Native.OS.TestShellOrTerminal(shell))
                {
                    ShellOrTerminalType = i;
                    break;
                }
            }
        }

        private void PrepareExternalDiffMergeTool()
        {
            var mergerType = Native.OS.ExternalMergerType;
            if (mergerType > 0 && mergerType < Models.ExternalMerger.Supported.Count)
            {
                var merger = Models.ExternalMerger.Supported[mergerType];
                if (string.IsNullOrEmpty(Native.OS.ExternalDiffArgs))
                    Native.OS.ExternalDiffArgs = merger.DiffCmd;
                if (string.IsNullOrEmpty(Native.OS.ExternalMergeArgs))
                    Native.OS.ExternalMergeArgs = merger.MergeCmd;
            }
        }

        private void PrepareWorkspaces()
        {
            if (Workspaces.Count == 0)
            {
                Workspaces.Add(new Workspace() { Name = "Default" });
                return;
            }

            foreach (var workspace in Workspaces)
            {
                if (!workspace.RestoreOnStartup)
                {
                    workspace.Repositories.Clear();
                    workspace.ActiveIdx = 0;
                }
            }
        }

        private RepositoryNode FindNodeRecursive(string id, List<RepositoryNode> collection)
        {
            foreach (var node in collection)
            {
                if (node.Id == id)
                    return node;

                var sub = FindNodeRecursive(id, node.SubNodes);
                if (sub != null)
                    return sub;
            }

            return null;
        }

        private RepositoryNode FindOrCreateGroupInCollection(List<RepositoryNode> collection, string name)
        {
            foreach (var node in collection)
            {
                if (!node.IsRepository && node.Name.Equals(name, StringComparison.Ordinal))
                    return node;
            }

            var added = new RepositoryNode()
            {
                Id = Guid.NewGuid().ToString(),
                Name = name,
                IsRepository = false,
                IsExpanded = true,
            };
            collection.Add(added);

            SortNodes(collection);
            return added;
        }

        private List<RepositoryNode> FindNodeContainer(RepositoryNode node, List<RepositoryNode> collection)
        {
            foreach (var sub in collection)
            {
                if (node == sub)
                    return collection;

                var subCollection = FindNodeContainer(node, sub.SubNodes);
                if (subCollection != null)
                    return subCollection;
            }

            return null;
        }

        private bool RemoveNodeRecursive(RepositoryNode node, List<RepositoryNode> collection)
        {
            if (collection.Contains(node))
            {
                collection.Remove(node);
                return true;
            }

            foreach (var one in collection)
            {
                if (RemoveNodeRecursive(node, one.SubNodes))
                    return true;
            }

            return false;
        }

        private bool RemoveInvalidRepositoriesRecursive(List<RepositoryNode> collection)
        {
            bool changed = false;

            for (int i = collection.Count - 1; i >= 0; i--)
            {
                var node = collection[i];
                if (node.IsInvalid)
                {
                    collection.RemoveAt(i);
                    changed = true;
                }
                else if (!node.IsRepository)
                {
                    changed |= RemoveInvalidRepositoriesRecursive(node.SubNodes);
                }
            }

            return changed;
        }

        private void RefreshLocalizedLabels()
        {
            foreach (var label in CommitSearchMethodLabels)
                label.Refresh();
            foreach (var label in CustomActionScopeLabels)
                label.Refresh();
        }

        private static Preferences _instance = null;

        private bool _isLoading = true;
        private bool _isReadonly = true;
        private string _locale = GetSystemLocale();
        private AI.CliAgentType _aiAgent = AI.CliAgentType.None;
        private string _aiAgentModel = string.Empty;
        private string _aiAgentEffort = string.Empty;
        private string _aiAgentLightModel = string.Empty;
        private string _aiCommitRules = string.Empty;
        private bool _aiSendRecentMessages = false;
        private string _theme = "Default";
        private string _themeOverrides = string.Empty;
        private string _defaultFontFamily = string.Empty;
        private string _monospaceFontFamily = string.Empty;
        private double _defaultFontSize = 13;
        private double _editorFontSize = 13;
        private int _editorTabWidth = 4;
        private double _zoom = 1.0;
        private LayoutInfo _layout = new();

        private int _maxHistoryCommits = 20000;
        private int _subjectGuideLength = 50;
        private bool _useFixedTabWidth = true;
        private bool _useAutoHideScrollBars = true;
        private bool _useGitHubStyleAvatar = true;
        private bool _useCompactBranchNamesInGraph = true;

        private bool _check4UpdatesOnStartup = true;
        private bool _checkRepositoryStatusOnWelcome = true;
        private string _ignoreUpdateTag = string.Empty;

        private bool _showTagsInGraph = true;
        private bool _useTwoColumnsLayoutInHistories = false;
        private bool _displayTimeAsPeriodInHistories = false;
        private bool _useSideBySideDiff = false;
        private bool _ignoreWhitespaceChangesInDiff = false;
        private bool _ignoreCRAtEOLInDiff = true;
        private bool _useSyntaxHighlighting = false;
        private bool _enableDiffViewWordWrap = false;
        private bool _showHiddenSymbolsInDiffView = false;
        private bool _useFullTextDiff = false;
        private int _lfsImageActiveIdx = 0;
        private int _imageDiffActiveIdx = 0;
        private bool _enableCompactFoldersInChangesTree = false;
        private Models.ChangeViewMode _changeViewMode = Models.ChangeViewMode.List;

        private string _gitDefaultCloneDir = string.Empty;
        private int _shellOrTerminalType = -1;
    }
}
