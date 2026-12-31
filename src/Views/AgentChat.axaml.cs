using System;
using System.Collections.Specialized;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace SourceGit.Views
{
    public partial class AgentChat : ChromelessWindow
    {
        public AgentChat()
        {
            CloseOnESC = true;
            InitializeComponent();
        }

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);

            if (DataContext is ViewModels.AgentChat vm)
                vm.Messages.CollectionChanged += OnMessagesChanged;
            Question.Focus();
        }

        protected override void OnClosing(WindowClosingEventArgs e)
        {
            base.OnClosing(e);

            if (DataContext is ViewModels.AgentChat vm)
            {
                vm.Messages.CollectionChanged -= OnMessagesChanged;
                vm.Cancel();
            }
        }

        private void OnMessagesChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            // After the layout, so that the new message is already measured.
            Dispatcher.UIThread.Post(Scroller.ScrollToEnd, DispatcherPriority.Background);
        }

        private async void OnSend(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (DataContext is ViewModels.AgentChat vm)
            {
                await vm.SendAsync();
                Question.Focus();
            }
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            (DataContext as ViewModels.AgentChat)?.Cancel();
        }

        private void OnClear(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            (DataContext as ViewModels.AgentChat)?.Clear();
            Question.Focus();
        }
    }
}
