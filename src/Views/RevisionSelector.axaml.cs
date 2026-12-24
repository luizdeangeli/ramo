using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class RevisionSelector : UserControl
    {
        public RevisionSelector()
        {
            InitializeComponent();
        }

        private async void OnPickCommit(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is not ViewModels.RevisionSelector selector)
                return;

            var dialog = new PickCommit() { DataContext = new ViewModels.CommitPicker(selector.Repository) };
            await this.ShowDialogAsync(dialog);

            if (dialog.Picked is { } commit)
                selector.Select(commit);
        }
    }
}
