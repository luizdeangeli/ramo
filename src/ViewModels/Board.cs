using System;
using System.Collections.Generic;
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
            _isDirty = true;
            if (_repo.IsBoardVisible)
                Refresh();
        }

        public void Open()
        {
            if (_isDirty)
                Refresh();
        }

        public void Refresh()
        {
            _isDirty = false;
            var version = ++_version;
            IsLoading = true;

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

                var lanes = result == null ? null : Models.Board.Build(result.Refs, result.Base, result.MyEmail, DateTimeOffset.Now);
                Dispatcher.UIThread.Post(() =>
                {
                    if (version != _version)
                        return;

                    _all = lanes;
                    _base = result == null ? string.Empty : Models.Board.FriendlyName(result.Base);
                    _isTruncated = result is { IsTruncated: true };
                    IsLoading = false;
                    Apply();
                });
            });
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
                ActiveCount = StaleCount = MergedCount = 0;
                Summary = string.Empty;
                Message = App.Text("Board.Failed");
                return;
            }

            var lanes = _onlyMine ? _all.FindAll(x => x.IsMe) : _all;
            int active = 0, stale = 0, merged = 0;
            foreach (var lane in lanes)
            {
                active += lane.Active.Count;
                stale += lane.Stale.Count;
                merged += lane.Merged.Count;
            }

            Lanes = lanes;
            ActiveCount = active;
            StaleCount = stale;
            MergedCount = merged;
            Summary = App.Text(_isTruncated ? "Board.BaseTruncated" : "Board.Base", _base);
            Message = lanes.Count > 0 ? string.Empty : App.Text(_onlyMine && _all.Count > 0 ? "Board.NoMine" : "Board.Empty", _base);
        }

        private readonly Repository _repo;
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
