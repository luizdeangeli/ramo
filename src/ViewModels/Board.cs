using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Avalonia.Threading;

using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    /// <summary>
    ///     The page that shows the branches as a board, by person and by state.
    /// </summary>
    public class Board : ObservableObject
    {
        public List<Models.BoardLane> Lanes
        {
            get => _lanes;
            private set => SetProperty(ref _lanes, value);
        }

        public bool IsLoading
        {
            get => _isLoading;
            private set => SetProperty(ref _isLoading, value);
        }

        /// <summary>
        ///     What to say in place of the board: that it could not be read, or that there is nothing to show.
        /// </summary>
        public string Message
        {
            get => _message;
            private set => SetProperty(ref _message, value);
        }

        public string Summary
        {
            get => _summary;
            private set => SetProperty(ref _summary, value);
        }

        public bool OnlyMine
        {
            get => _onlyMine;
            set
            {
                if (SetProperty(ref _onlyMine, value))
                    Apply();
            }
        }

        public int ActiveCount
        {
            get => _activeCount;
            private set => SetProperty(ref _activeCount, value);
        }

        public int StaleCount
        {
            get => _staleCount;
            private set => SetProperty(ref _staleCount, value);
        }

        public int ReviewCount
        {
            get => _reviewCount;
            private set => SetProperty(ref _reviewCount, value);
        }

        public int ReadyCount
        {
            get => _readyCount;
            private set => SetProperty(ref _readyCount, value);
        }

        /// <summary>
        ///     The requests of the provider were read, so the board has the columns of review.
        /// </summary>
        public bool HasProvider
        {
            get => _hasProvider;
            private set => SetProperty(ref _hasProvider, value);
        }

        public int MergedCount
        {
            get => _mergedCount;
            private set => SetProperty(ref _mergedCount, value);
        }

        public Board(Repository repo)
        {
            _repo = repo;
        }

        /// <summary>
        ///     The branches changed. The board is read again right away only when it's the page being shown.
        /// </summary>
        public void MarkDirty()
        {
            // While the provider is being read, the board waits: a new reading would throw that answer away.
            _isDirty = true;
            if (_repo.IsBoardVisible && !_isAskingProvider)
                Refresh();
        }

        public void Open()
        {
            if (!_askedProvider)
                Refresh(true);
            else if (_isDirty)
                Refresh(false);
        }

        /// <param name="askProvider">
        ///     Also read the requests of the provider again. It is done when the page opens for the first time and when
        ///     the person asks; a change of the branches reuses what was read, since each reading costs many requests.
        /// </param>
        public void Refresh(bool askProvider = false)
        {
            _isDirty = false;
            var version = ++_version;
            IsLoading = true;

            Target target = null;
            if (askProvider)
            {
                _askedProvider = true;
                _isAskingProvider = true;
                _pending?.Cancel();
                _pending = new CancellationTokenSource();
                target = FindTarget();
                _provider = null;
                _providerNote = target switch
                {
                    null => string.Empty,
                    { Account: null } => App.Text("Board.NoAccount", target.Project.IsGitLab ? "GitLab" : "GitHub"),
                    _ => string.Empty,
                };
            }

            var cancellation = _pending?.Token ?? CancellationToken.None;
            Task.Run(async () =>
            {
                Commands.QueryBoard.Result result = null;
                try
                {
                    result = await new Commands.QueryBoard(_repo.FullPath).GetResultAsync().ConfigureAwait(false);
                }
                catch
                {
                    // Shown as a board that could not be read.
                }

                Models.Board.Provider provider = null;
                string note = null;
                if (result != null && target is { Account: { } account })
                {
                    try
                    {
                        var token = await account.ReadTokenAsync().ConfigureAwait(false);
                        if (string.IsNullOrEmpty(token))
                        {
                            note = App.Text(Models.HostingAccount.CanKeepTokens ? "HostingAccount.NoToken" : "HostingAccount.NoKeychain");
                        }
                        else
                        {
                            var api = new Models.HostingApi(account.Service, account.Host, token);
                            var list = await api.GetBoardRequestsAsync(target.Project, DateTimeOffset.Now, cancellation).ConfigureAwait(false);
                            provider = new Models.Board.Provider(list.Items, target.Remote, account.Username);
                            note = App.Text(list.IsTruncated ? "Board.ProviderTruncated" : "Board.Provider", $"{target.Project.Owner}/{target.Project.Name}");
                        }
                    }
                    catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                    {
                        return;
                    }
                    catch (Exception e)
                    {
                        note = App.Text("Board.ProviderFailed", RemoteRepositories.Describe(e));
                    }
                }

                Dispatcher.UIThread.Post(() =>
                {
                    if (version != _version)
                        return;

                    if (askProvider)
                        _isAskingProvider = false;

                    if (target != null)
                    {
                        _provider = provider;
                        _providerNote = note ?? _providerNote;
                    }

                    _all = result == null ? null : Models.Board.Build(result.Refs, result.Base, result.MyEmail, DateTimeOffset.Now, _provider, result.MyName);
                    _base = result == null ? string.Empty : Models.Board.FriendlyName(result.Base);
                    _isTruncated = result is { IsTruncated: true };
                    IsLoading = false;
                    Apply();

                    if (_isDirty && _repo.IsBoardVisible)
                        Refresh();
                });
            });
        }

        public void Close()
        {
            _pending?.Cancel();
        }

        /// <summary>
        ///     The project of the provider that this repository is a copy of, and the account to read it with.
        /// </summary>
        private Target FindTarget()
        {
            var pref = Preferences.Instance;
            var accounts = new List<Models.HostingAccount>();
            foreach (var account in pref.HostingAccounts)
            {
                if (account.Service is Models.HostingService.GitHub or Models.HostingService.GitLab)
                    accounts.Add(account);
            }

            var hosts = new List<(string Host, Models.HostingService Service)>();
            foreach (var account in accounts)
                hosts.Add((account.Host, account.Service));
            hosts.Add(("https://github.com", Models.HostingService.GitHub));
            hosts.Add(("https://gitlab.com", Models.HostingService.GitLab));

            // The remote that the current branch follows comes first, then `origin`, then the others.
            var remotes = new List<Models.Remote>(_repo.Remotes ?? []);
            var upstream = _repo.Branches?.Find(x => x.FullName == _repo.CurrentBranch?.Upstream)?.Remote;
            int Rank(Models.Remote remote) => remote.Name == upstream ? 0 : remote.Name == "origin" ? 1 : 2;
            remotes.Sort((l, r) => Rank(l).CompareTo(Rank(r)));

            var preferred = pref.GetActiveWorkspace().HostingAccountKey;
            foreach (var remote in remotes)
            {
                foreach (var (host, service) in hosts)
                {
                    var project = Models.ReviewProject.Match(remote.URL, host, service);
                    if (project == null)
                        continue;

                    var matches = accounts.FindAll(x => x.Service == service && Models.HostingAccount.TryNormalizeHost(x.Host, out var normalized) && normalized == project.Host);
                    return new Target(project, remote.Name, matches.Find(x => x.GetProfileKey() == preferred) ?? (matches.Count > 0 ? matches[0] : null));
                }
            }

            return null;
        }

        public void OpenRequest(Models.BoardCard card)
        {
            if (card.Request != null)
                Native.OS.OpenBrowser(card.Request.URL);
        }

        public void ShowInHistory(Models.BoardCard card)
        {
            _repo.NavigateToCommit(card.Head);
        }

        public async Task CheckoutAsync(Models.BoardCard card)
        {
            var branch = _repo.Branches.Find(x => x.FullName.Equals(card.FullName, StringComparison.Ordinal));
            if (branch != null && !branch.IsCurrent)
                await _repo.CheckoutBranchAsync(branch);
        }

        private void Apply()
        {
            if (_all == null)
            {
                Lanes = [];
                ActiveCount = StaleCount = ReviewCount = ReadyCount = MergedCount = 0;
                HasProvider = false;
                Summary = string.Empty;
                Message = App.Text("Board.Failed");
                return;
            }

            var lanes = _onlyMine ? _all.FindAll(x => x.IsMe) : _all;
            int active = 0, stale = 0, review = 0, ready = 0, merged = 0;
            foreach (var lane in lanes)
            {
                active += lane.Active.Count;
                stale += lane.Stale.Count;
                review += lane.Review.Count;
                ready += lane.Ready.Count;
                merged += lane.Merged.Count;
            }

            HasProvider = _provider != null;
            ReviewCount = review;
            ReadyCount = ready;

            Lanes = lanes;
            ActiveCount = active;
            StaleCount = stale;
            MergedCount = merged;
            Summary = $"{App.Text(_isTruncated ? "Board.BaseTruncated" : "Board.Base", _base)} {_providerNote}".TrimEnd();
            Message = lanes.Count > 0 ? string.Empty : App.Text(_onlyMine && _all.Count > 0 ? "Board.NoMine" : "Board.Empty", _base);
        }

        private record Target(Models.ReviewProject Project, string Remote, Models.HostingAccount Account);

        private readonly Repository _repo;
        private Models.Board.Provider _provider = null;
        private CancellationTokenSource _pending = null;
        private string _providerNote = string.Empty;
        private bool _askedProvider = false;
        private bool _isAskingProvider = false;
        private bool _hasProvider = false;
        private int _reviewCount = 0;
        private int _readyCount = 0;
        private List<Models.BoardLane> _all = null;
        private List<Models.BoardLane> _lanes = [];
        private string _base = string.Empty;
        private string _message = string.Empty;
        private string _summary = string.Empty;
        private bool _isTruncated = false;
        private bool _isLoading = false;
        private bool _isDirty = true;
        private bool _onlyMine = false;
        private int _activeCount = 0;
        private int _staleCount = 0;
        private int _mergedCount = 0;
        private int _version = 0;
    }
}
