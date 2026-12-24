using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using Avalonia.Collections;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    /// <summary>
    ///     The log where a commit is chosen. It has its own filters, since the ones of the history page may hide the wanted commit.
    /// </summary>
    public class CommitPicker : ObservableObject
    {
        public Models.Branch CurrentBranch => _repo.CurrentBranch;
        public bool HasSingleRemote => _repo.Remotes.Count == 1;
        public AvaloniaList<Models.IssueTracker> IssueTrackers => _repo.IssueTrackers;

        /// <summary>0: all branches, 1: current branch</summary>
        public int Scope
        {
            get => _scope;
            set
            {
                if (value >= 0 && SetProperty(ref _scope, value))
                    Refresh();
            }
        }

        public bool ShowRemoteBranches
        {
            get => _showRemoteBranches;
            set
            {
                if (SetProperty(ref _showRemoteBranches, value))
                    Refresh();
            }
        }

        /// <summary>0: by date, 1: by ancestors</summary>
        public int Order
        {
            get => _order;
            set
            {
                if (value >= 0 && SetProperty(ref _order, value))
                    Refresh();
            }
        }

        public bool IsLoading
        {
            get => _isLoading;
            private set => SetProperty(ref _isLoading, value);
        }

        public List<Models.Commit> Commits
        {
            get => _commits;
            private set => SetProperty(ref _commits, value);
        }

        public Models.CommitGraph Graph
        {
            get => _graph;
            private set => SetProperty(ref _graph, value);
        }

        public List<Models.Commit> SelectedCommits
        {
            get => _selectedCommits;
            set
            {
                if (SetProperty(ref _selectedCommits, value ?? []))
                {
                    var selected = Selected;
                    if (selected == null)
                        Detail = null;
                    else if (_detail == null)
                        Detail = new CommitDetail(_repo, null) { Commit = selected };
                    else
                        _detail.Commit = selected;

                    OnPropertyChanged(nameof(Selected));
                }
            }
        }

        public Models.Commit Selected => _selectedCommits.Count == 1 ? _selectedCommits[0] : null;

        public CommitDetail Detail
        {
            get => _detail;
            private set => SetProperty(ref _detail, value);
        }

        public string JumpTo
        {
            get => _jumpTo;
            set => SetProperty(ref _jumpTo, value);
        }

        public CommitPicker(Repository repo)
        {
            _repo = repo;
            Refresh();
        }

        /// <summary>
        ///     Selects the next commit whose hash, branch, tag or subject matches the typed text.
        /// </summary>
        public void Jump()
        {
            var filter = _jumpTo?.Trim();
            if (string.IsNullOrEmpty(filter) || _commits.Count == 0)
                return;

            var start = Selected == null ? 0 : _commits.IndexOf(Selected) + 1;
            for (var i = 0; i < _commits.Count; i++)
            {
                var commit = _commits[(start + i) % _commits.Count];
                if (commit.SHA.StartsWith(filter, StringComparison.OrdinalIgnoreCase) ||
                    commit.Subject.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    commit.Decorators.Find(x => x.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)) != null)
                {
                    SelectedCommits = [commit];
                    return;
                }
            }
        }

        private void Refresh()
        {
            var version = ++_version;
            var last = Selected?.SHA;
            var order = _order == 0 ? "--date-order" : "--topo-order";
            var refs = _scope == 1 ? "HEAD" : _showRemoteBranches ? "--branches --remotes --tags HEAD" : "--branches --tags HEAD";
            var decorates = _showRemoteBranches ? string.Empty : "--decorate-refs-exclude=refs/remotes ";
            var limits = $"-{Preferences.Instance.MaxHistoryCommits} {order} {decorates}{refs}";

            IsLoading = true;

            Task.Run(async () =>
            {
                var commits = await new Commands.QueryCommits(_repo.FullPath, limits).GetResultAsync().ConfigureAwait(false);
                Commands.QueryCommits.PropagateMerged(commits);
                var graph = Models.CommitGraph.Generate(commits, false, Models.CommitGraphHighlighting.All, []);

                Dispatcher.UIThread.Post(() =>
                {
                    if (version != _version)
                        return;

                    IsLoading = false;
                    SelectedCommits = [];
                    Commits = commits;
                    Graph = graph;

                    if (last != null && commits.Find(x => x.SHA.Equals(last, StringComparison.Ordinal)) is { } commit)
                        SelectedCommits = [commit];
                });
            });
        }

        private readonly Repository _repo = null;
        private int _scope = 0;
        private bool _showRemoteBranches = true;
        private int _order = 0;
        private bool _isLoading = false;
        private List<Models.Commit> _commits = [];
        private Models.CommitGraph _graph = null;
        private List<Models.Commit> _selectedCommits = [];
        private CommitDetail _detail = null;
        private string _jumpTo = string.Empty;
        private int _version = 0;
    }
}
