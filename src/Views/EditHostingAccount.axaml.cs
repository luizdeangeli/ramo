using System;

using Avalonia.Input;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class EditHostingAccount : ChromelessWindow
    {
        public EditHostingAccount()
        {
            CloseOnESC = true;
            InitializeComponent();
        }

        protected override async void OnKeyDown(KeyEventArgs e)
        {
            // Enter checks the token first, and confirms the dialog after it was accepted.
            if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None, Source: Avalonia.Controls.TextBox } &&
                DataContext is ViewModels.EditHostingAccount vm)
            {
                e.Handled = true;

                if (vm.CanSave)
                    OnSure(this, new RoutedEventArgs());
                else
                    await vm.CheckAsync();
                return;
            }

            base.OnKeyDown(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            (DataContext as ViewModels.EditHostingAccount)?.Cancel();
            base.OnClosed(e);
        }

        private async void OnCheck(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is ViewModels.EditHostingAccount vm)
                await vm.CheckAsync();
        }

        private void OnCreateToken(object sender, PointerPressedEventArgs e)
        {
            if (DataContext is ViewModels.EditHostingAccount vm)
                Native.OS.OpenBrowser(vm.GetTokenPageURL());

            e.Handled = true;
        }

        private async void OnSure(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            // The window may have been closed while the system was asking for the password of the keychain.
            if (DataContext is ViewModels.EditHostingAccount vm && await vm.SaveAsync() is { } account && IsVisible)
                Close(account);
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            Close(null);
            e.Handled = true;
        }
    }
}
