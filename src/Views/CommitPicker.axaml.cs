using System;

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    public partial class CommitPicker : UserControl
    {
        /// <summary>Raised when a commit is double clicked.</summary>
        public event EventHandler Confirmed;

        public CommitPicker()
        {
            InitializeComponent();
        }

        private void OnJumpToKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && DataContext is ViewModels.CommitPicker picker)
            {
                picker.Jump();
                e.Handled = true;
            }
        }

        private void OnCommitListDoubleTapped(object sender, TappedEventArgs e)
        {
            if (e.Source is Control c && c.FindAncestorOfType<DataGridRow>(true) != null)
                Confirmed?.Invoke(this, EventArgs.Empty);

            e.Handled = true;
        }

        private void OnCommitListLayoutUpdated(object sender, EventArgs e)
        {
            if (!IsLoaded || CommitList.FindDescendantOfType<DataGridRowsPresenter>() is not { } rowsPresenter)
                return;

            double rowHeight = CommitList.RowHeight;
            double startY = 0;
            foreach (var child in rowsPresenter.Children)
            {
                if (child is DataGridRow { IsVisible: true } row)
                {
                    rowHeight = row.Bounds.Height;

                    if (row.Bounds.Top <= 0 && row.Bounds.Top > -rowHeight)
                        startY = Math.Max(startY, rowHeight * row.Index - row.Bounds.Top);
                }
            }

            var layout = new Models.CommitGraphLayout(startY, CommitList.Columns[0].ActualWidth - 4, rowHeight);
            if (layout != Graph.Layout)
                Graph.Layout = layout;
        }
    }
}
