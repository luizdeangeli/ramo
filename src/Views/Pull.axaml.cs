using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class Pull : UserControl
    {
        public Pull()
        {
            InitializeComponent();
        }

        private async void OnRefresh(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is ViewModels.Pull pull)
                await pull.RefreshRemoteBranchesAsync();
        }
    }
}
