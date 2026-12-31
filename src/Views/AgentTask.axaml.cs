using System;

using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class AgentTask : ChromelessWindow
    {
        public AgentTask()
        {
            CloseOnESC = true;
            InitializeComponent();
        }

        protected override async void OnOpened(EventArgs e)
        {
            base.OnOpened(e);

            if (DataContext is ViewModels.AgentTask vm)
                await vm.StartAsync();
        }

        protected override void OnClosing(WindowClosingEventArgs e)
        {
            base.OnClosing(e);
            (DataContext as ViewModels.AgentTask)?.Cancel();
        }

        private async void OnSendWithoutSensitive(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (DataContext is ViewModels.AgentTask vm)
                await vm.ContinueAsync(false);
        }

        private async void OnSendAll(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (DataContext is ViewModels.AgentTask vm)
                await vm.ContinueAsync(true);
        }

        private async void OnApprove(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.AgentTask vm)
                await vm.ApproveAsync();
        }

        private async void OnAgain(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (DataContext is ViewModels.AgentTask vm)
                await vm.StartAsync();
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            (DataContext as ViewModels.AgentTask)?.Cancel();
        }

        private async void OnCopy(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (DataContext is ViewModels.AgentTask vm)
                await this.CopyTextAsync(vm.Response);
        }

        private async void OnUse(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (DataContext is ViewModels.AgentTask vm && await vm.UseAsync())
                Close();
        }
    }
}
