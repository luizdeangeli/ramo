using System;
using System.Collections.Specialized;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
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

        protected override async void OnOpened(EventArgs e)
        {
            base.OnOpened(e);

            Question.Focus();
            if (DataContext is ViewModels.AgentChat vm)
            {
                vm.Messages.CollectionChanged += OnMessagesChanged;
                await vm.LoadAttachmentAsync();
            }
        }

        private void OnRemoveAttachment(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            (DataContext as ViewModels.AgentChat)?.RemoveAttachment();
        }

        /// <summary>
        ///     Opens, in the main window, the dialog of an operation that the answer talks about. The user confirms it there.
        /// </summary>
        private async void OnOpenAction(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (sender is not Button { DataContext: AI.ChatAction action } || DataContext is not ViewModels.AgentChat vm)
                return;

            var popup = await vm.CreatePopupAsync(action);
            if (popup == null || !vm.Repository.CanCreatePopup())
                return;

            vm.Repository.ShowPopup(popup);

            // The dialog is in the main window, which this one has no tie to: without bringing it forward, the dialog would open unseen.
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } main })
            {
                if (main.WindowState == WindowState.Minimized)
                    main.WindowState = WindowState.Normal;
                main.Activate();
            }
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
