using Avalonia.Controls;


namespace SourceGit.Views
{
    public partial class StashChanges : UserControl
    {
        public StashChanges()
        {
            InitializeComponent();
        }

        private void OnSuggestMessage(object sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            e.Handled = true;
            if (DataContext is ViewModels.StashChanges vm)
                this.RunAgent(agent => ViewModels.AgentTask.SuggestStashMessage(vm.Repository, agent, vm.SelectedChanges, text => vm.Message = text), true);
        }
    }
}
