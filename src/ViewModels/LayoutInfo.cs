using System.Text.Json.Serialization;

using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public class LayoutInfo : ObservableObject
    {
        public double LauncherWidth
        {
            get;
            set;
        } = 1280;

        public double LauncherHeight
        {
            get;
            set;
        } = 720;

        public int LauncherPositionX
        {
            get;
            set;
        } = int.MinValue;

        public int LauncherPositionY
        {
            get;
            set;
        } = int.MinValue;

        public WindowState LauncherWindowState
        {
            get;
            set;
        } = WindowState.Normal;

        public double RepositorySidebarWidth
        {
            get;
            set;
        } = 250;

        public double RepositorySearchCommitWidth
        {
            get;
            set;
        } = 250;

        public bool IsSidebarCollapsedInLocalChanges
        {
            get => _isSidebarCollapsedInLocalChanges;
            set => SetProperty(ref _isSidebarCollapsedInLocalChanges, value);
        }

        public GridLength WorkingCopyLeftWidth
        {
            get => _workingCopyLeftWidth;
            set => SetProperty(ref _workingCopyLeftWidth, value);
        }

        public GridLength StashesLeftWidth
        {
            get => _stashesLeftWidth;
            set => SetProperty(ref _stashesLeftWidth, value);
        }

        public GridLength CommitDetailChangesLeftWidth
        {
            get => _commitDetailChangesLeftWidth;
            set => SetProperty(ref _commitDetailChangesLeftWidth, value);
        }

        public GridLength CommitDetailFilesLeftWidth
        {
            get => _commitDetailFilesLeftWidth;
            set => SetProperty(ref _commitDetailFilesLeftWidth, value);
        }

        public double CommitDetailInfoRatio
        {
            get;
            set;
        } = 1.25;

        public double CommitDetailChangesRatio
        {
            get;
            set;
        } = 1;

        [JsonIgnore]
        public GridLength CommitDetailInfoHeight
        {
            get => new GridLength(CommitDetailInfoRatio, GridUnitType.Star);
            set => CommitDetailInfoRatio = value.Value;
        }

        [JsonIgnore]
        public GridLength CommitDetailChangesHeight
        {
            get => new GridLength(CommitDetailChangesRatio, GridUnitType.Star);
            set => CommitDetailChangesRatio = value.Value;
        }

        private GridLength _workingCopyLeftWidth = new GridLength(400, GridUnitType.Pixel);
        private GridLength _stashesLeftWidth = new GridLength(300, GridUnitType.Pixel);
        private GridLength _commitDetailChangesLeftWidth = new GridLength(460, GridUnitType.Pixel);
        private GridLength _commitDetailFilesLeftWidth = new GridLength(256, GridUnitType.Pixel);
        private bool _isSidebarCollapsedInLocalChanges = false;
    }
}
