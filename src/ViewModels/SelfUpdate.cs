using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public class SelfUpdate : ObservableObject
    {
        public string DownloadStatus
        {
            get => _downloadStatus;
            set => SetProperty(ref _downloadStatus, value);
        }

        public object Data
        {
            get => _data;
            set => SetProperty(ref _data, value);
        }

        private object _data = null;
        private string _downloadStatus = string.Empty;
    }
}
