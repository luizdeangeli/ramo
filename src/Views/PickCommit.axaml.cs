using System;

using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class PickCommit : ChromelessWindow
    {
        public Models.Commit Picked
        {
            get;
            private set;
        } = null;

        public PickCommit()
        {
            CloseOnESC = true;
            InitializeComponent();
        }

        private void OnConfirmed(object sender, EventArgs e)
        {
            Confirm();
        }

        private void OnSure(object sender, RoutedEventArgs e)
        {
            Confirm();
            e.Handled = true;
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            Close();
            e.Handled = true;
        }

        private void Confirm()
        {
            if (DataContext is ViewModels.CommitPicker { Selected: { } commit })
            {
                Picked = commit;
                Close();
            }
        }
    }
}
