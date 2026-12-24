using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    /// <summary>
    ///     Summary of the repository of the active tab, at the bottom of the window.
    /// </summary>
    public partial class StatusBar : UserControl
    {
        public StatusBar()
        {
            InitializeComponent();
        }

        private void OnGotoHead(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.Repository { CurrentBranch: { } branch } repo)
                repo.NavigateToCommit(branch.Head);

            e.Handled = true;
        }

        private void OnOpenFileStatus(object sender, RoutedEventArgs e)
        {
            (DataContext as ViewModels.Repository)?.OpenPage(ViewModels.RepositoryPage.FileStatus);
            e.Handled = true;
        }

        private void OnOpenStashes(object sender, RoutedEventArgs e)
        {
            (DataContext as ViewModels.Repository)?.OpenPage(ViewModels.RepositoryPage.Stashes);
            e.Handled = true;
        }
    }
}
