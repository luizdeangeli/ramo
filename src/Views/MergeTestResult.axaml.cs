using Avalonia;
using Avalonia.Controls;

namespace SourceGit.Views
{
    public partial class MergeTestResult : UserControl
    {
        public static readonly StyledProperty<ViewModels.MergeTestingState> StateProperty =
            AvaloniaProperty.Register<MergeTestResult, ViewModels.MergeTestingState>(nameof(State));

        public ViewModels.MergeTestingState State
        {
            get => GetValue(StateProperty);
            set => SetValue(StateProperty, value);
        }

        public MergeTestResult()
        {
            InitializeComponent();
        }
    }
}
