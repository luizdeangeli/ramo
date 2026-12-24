using System.Collections.Generic;

using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.Models
{
    /// <summary>
    ///     Options shown by the merge and the pull dialogs.
    /// </summary>
    public class MergeOptions : ObservableObject
    {
        public bool CommitImmediately
        {
            get => _commitImmediately;
            set => SetProperty(ref _commitImmediately, value);
        }

        public bool IncludeMessages
        {
            get => _includeMessages;
            set => SetProperty(ref _includeMessages, value);
        }

        public bool NoFastForward
        {
            get => _noFastForward;
            set => SetProperty(ref _noFastForward, value);
        }

        public bool FastForwardOnly
        {
            get => _fastForwardOnly;
            set
            {
                if (SetProperty(ref _fastForwardOnly, value))
                {
                    if (value)
                        Squash = false;
                    NotifyAvailability();
                }
            }
        }

        public bool Squash
        {
            get => _squash;
            set
            {
                if (SetProperty(ref _squash, value))
                {
                    if (value)
                        FastForwardOnly = false;
                    NotifyAvailability();
                }
            }
        }

        public bool Rebase
        {
            get => _rebase;
            set
            {
                if (SetProperty(ref _rebase, value))
                    NotifyAvailability();
            }
        }

        public bool EditMessage
        {
            get => _editMessage;
            set => SetProperty(ref _editMessage, value);
        }

        public bool DetectRenames
        {
            get => _detectRenames;
            set => SetProperty(ref _detectRenames, value);
        }

        public int RenameSimilarity
        {
            get => _renameSimilarity;
            set => SetProperty(ref _renameSimilarity, value);
        }

        public bool IsMerge => !_rebase;

        /// <summary>Squash and fast-forward never create a merge commit, so the options about it make no sense.</summary>
        public bool CanCreateMergeCommit => !_rebase && !_squash && !_fastForwardOnly;

        public static MergeOptions From(MergeMode mode)
        {
            var options = new MergeOptions();
            if (mode == MergeMode.FastForward)
                options.FastForwardOnly = true;
            else if (mode == MergeMode.NoFastForward)
                options.NoFastForward = true;
            else if (mode == MergeMode.Squash)
                options.Squash = true;
            else if (mode == MergeMode.DontCommit)
                options.CommitImmediately = false;
            return options;
        }

        /// <summary>
        ///     Applies the value of `merge.ff` (or `pull.ff`), so that the dialog shows what git would do.
        /// </summary>
        public MergeOptions WithFastForwardConfig(string value)
        {
            switch (value?.Trim().ToLowerInvariant())
            {
                case "only":
                    FastForwardOnly = true;
                    break;
                case "false" or "no" or "off" or "0":
                    NoFastForward = true;
                    break;
            }

            return this;
        }

        public string ToMergeArgs()
        {
            var args = new List<string>();

            if (_squash)
            {
                args.Add("--ff --squash");
            }
            else if (_fastForwardOnly)
            {
                args.Add("--ff-only");
            }
            else
            {
                // A fast-forward can't be stopped by `--no-commit`.
                if (!_commitImmediately)
                    args.Add("--no-ff --no-commit");
                else
                    args.Add(_noFastForward ? "--no-ff" : "--ff");

                if (_includeMessages)
                    args.Add("--log");
            }

            if (_detectRenames)
                args.Add($"--strategy-option=find-renames={_renameSimilarity}%");

            return string.Join(' ', args);
        }

        public string ToPullArgs()
        {
            return _rebase ? "--rebase=true" : $"--rebase=false {ToMergeArgs()}";
        }

        private void NotifyAvailability()
        {
            OnPropertyChanged(nameof(IsMerge));
            OnPropertyChanged(nameof(CanCreateMergeCommit));
        }

        private bool _commitImmediately = true;
        private bool _includeMessages = false;
        private bool _noFastForward = false;
        private bool _fastForwardOnly = false;
        private bool _squash = false;
        private bool _rebase = false;
        private bool _editMessage = false;
        private bool _detectRenames = false;
        private int _renameSimilarity = 90;
    }
}
