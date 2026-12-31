using Avalonia.Controls;

namespace SourceGit.Views
{
    public partial class CreateBranch : UserControl
    {
        public CreateBranch()
        {
            InitializeComponent();
        }

        private void OnSuggestName(object sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            e.Handled = true;
            if (DataContext is ViewModels.CreateBranch vm)
                this.RunAgent(agent => ViewModels.AgentTask.SuggestBranchName(vm.Repository, agent, name => vm.Name = name), true);
        }
    }
}
