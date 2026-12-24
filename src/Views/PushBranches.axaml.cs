using System;

using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    public partial class PushBranches : UserControl
    {
        public PushBranches()
        {
            InitializeComponent();
            SizeChanged += OnAnySizeChanged;
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);

            _page = this.FindAncestorOfType<LauncherPage>();
            if (_page != null)
                _page.SizeChanged += OnAnySizeChanged;
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            if (_page != null)
                _page.SizeChanged -= OnAnySizeChanged;

            _page = null;
            base.OnDetachedFromVisualTree(e);
        }

        /// <summary>
        ///     The list gives way to the warnings, so the buttons of the dialog are visible even in the smallest window.
        /// </summary>
        private void OnAnySizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_page == null || this.TranslatePoint(new Point(0, 0), _page) is not { } topLeft)
                return;

            var others = Bounds.Height - ItemsScroller.Bounds.Height;
            ItemsScroller.MaxHeight = Math.Clamp(_page.Bounds.Height - topLeft.Y - others - BOTTOM, 60, 150);
        }

        // Buttons of the dialog and its margins.
        private const double BOTTOM = 58;

        private LauncherPage _page = null;
    }
}
