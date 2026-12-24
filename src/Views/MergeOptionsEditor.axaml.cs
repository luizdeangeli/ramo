using Avalonia;
using Avalonia.Controls;

namespace SourceGit.Views
{
    public partial class MergeOptionsEditor : UserControl
    {
        public static readonly StyledProperty<bool> IsPullProperty =
            AvaloniaProperty.Register<MergeOptionsEditor, bool>(nameof(IsPull));

        public bool IsPull
        {
            get => GetValue(IsPullProperty);
            set => SetValue(IsPullProperty, value);
        }

        public MergeOptionsEditor()
        {
            InitializeComponent();
        }
    }
}
