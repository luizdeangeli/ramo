using System;
using System.Threading.Tasks;

using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    /// <summary>
    ///     The commit a new branch or tag points to: the parent of the working copy or a given revision.
    /// </summary>
    public class RevisionSelector : ObservableObject
    {
        public Repository Repository
        {
            get;
        }

        public bool UseWorkingCopyParent
        {
            get => _useWorkingCopyParent;
            set
            {
                if (SetProperty(ref _useWorkingCopyParent, value))
                    Describe();
            }
        }

        public string Text
        {
            get => _text;
            set
            {
                if (SetProperty(ref _text, value))
                    Describe();
            }
        }

        /// <summary>Hash and subject of the given revision, or the reason why it can't be used.</summary>
        public string Description
        {
            get => _description;
            private set => SetProperty(ref _description, value);
        }

        public bool IsInvalid
        {
            get => _isInvalid;
            private set => SetProperty(ref _isInvalid, value);
        }

        public RevisionSelector(Repository repo)
        {
            Repository = repo;
            _useWorkingCopyParent = true;
        }

        /// <param name="repo">Repository</param>
        /// <param name="name">Text shown to the user, such as the name of a branch</param>
        /// <param name="sha">The commit that it means, even if there's a tag with the same name</param>
        public RevisionSelector(Repository repo, string name, string sha)
        {
            Repository = repo;
            _presetText = name;
            _presetSHA = sha;
            _text = name;
            Describe();
        }

        public bool IsPreset()
        {
            return !_useWorkingCopyParent && _presetText != null && _presetText.Equals(_text?.Trim(), StringComparison.Ordinal);
        }

        /// <summary>
        ///     Fills the commit that is used if the user chooses to give one.
        /// </summary>
        public void Suggest(Models.Commit commit)
        {
            if (commit is { IsCurrentHead: false })
                Text = commit.SHA;
        }

        public void Select(Models.Commit commit)
        {
            Text = commit.SHA;
            UseWorkingCopyParent = false;
        }

        public async Task<Models.Commit> ResolveAsync()
        {
            var revision = _useWorkingCopyParent ? "HEAD" : IsPreset() ? _presetSHA : _text?.Trim();
            var sha = await new Commands.VerifyRevision(Repository.FullPath, revision).GetResultAsync();
            var commit = sha == null ? null : await new Commands.QuerySingleCommit(Repository.FullPath, sha).GetResultAsync();
            if (commit == null)
            {
                IsInvalid = true;
                Description = App.Text("RevisionSelector.NotFound");
            }

            return commit;
        }

        private void Describe()
        {
            var version = ++_version;

            IsInvalid = false;
            Description = string.Empty;

            if (_useWorkingCopyParent || string.IsNullOrWhiteSpace(_text))
                return;

            DispatcherTimer.RunOnce(async () =>
            {
                if (version != _version)
                    return;

                var revision = IsPreset() ? _presetSHA : _text.Trim();
                var sha = await new Commands.VerifyRevision(Repository.FullPath, revision).GetResultAsync();
                var commit = sha == null ? null : await new Commands.QuerySingleCommit(Repository.FullPath, sha).GetResultAsync();
                if (version != _version)
                    return;

                IsInvalid = commit == null;
                Description = commit == null ? App.Text("RevisionSelector.NotFound") : $"{commit.SHA.AsSpan(0, 10)}  {commit.Subject}";
            }, TimeSpan.FromMilliseconds(300));
        }

        private readonly string _presetText = null;
        private readonly string _presetSHA = null;
        private bool _useWorkingCopyParent = false;
        private string _text = string.Empty;
        private string _description = string.Empty;
        private bool _isInvalid = false;
        private int _version = 0;
    }
}
