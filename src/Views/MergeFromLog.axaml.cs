using System;

using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    public partial class MergeFromLog : UserControl
    {
        public MergeFromLog()
        {
            InitializeComponent();
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);

            _page = this.FindAncestorOfType<LauncherPage>();
            if (_page != null)
            {
                _page.SizeChanged += OnPageSizeChanged;
                UpdateHeight();
            }
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            if (_page != null)
                _page.SizeChanged -= OnPageSizeChanged;

            _page = null;
            base.OnDetachedFromVisualTree(e);
        }

        private void OnPageSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateHeight();
        }

        private void OnOptionsSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateHeight();
        }

        /// <summary>The log takes the space that the toolbar and the options leave free.</summary>
        private void UpdateHeight()
        {
            // 202: toolbar, title, result of the test, buttons and margins.
            if (_page != null)
                Picker.Height = Math.Clamp(_page.Bounds.Height - 202 - OptionsEditor.Bounds.Height, 200, 800);
        }

        private LauncherPage _page = null;
    }
}
