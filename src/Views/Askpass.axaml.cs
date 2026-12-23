using System;
using System.Security.Cryptography;
using System.Text;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class Askpass : ChromelessWindow
    {
        public Askpass()
        {
            InitializeComponent();
        }

        public void SetPrompt(string prompt)
        {
            TxtDescription.Text = prompt;

            // The same program is called for user names and for the confirmation of unknown SSH hosts, which are not secrets.
            if (prompt.StartsWith("Username", StringComparison.OrdinalIgnoreCase) || prompt.Contains("(yes/no", StringComparison.OrdinalIgnoreCase))
            {
                TxtPassphrase.PasswordChar = '\0';
                ToggleShowPassword.IsVisible = false;
            }
        }

        protected override void OnClosing(WindowClosingEventArgs e)
        {
            base.OnClosing(e);

            // Closing the window is the same as cancelling. Otherwise, git would take it as an empty answer.
            if (!_isAnswered)
                Environment.Exit(-1);
        }

        protected override void OnLoaded(RoutedEventArgs e)
        {
            base.OnLoaded(e);
            TxtPassphrase.Focus(NavigationMethod.Directional);
        }

        private void CloseWindow(object _1, RoutedEventArgs _2)
        {
            Close();
        }

        private void OnPassphraseLostFocus(object sender, RoutedEventArgs e)
        {
            ToggleShowPassword.IsChecked = false;
        }

        private void EnterPassword(object _1, RoutedEventArgs _2)
        {
            var passphrase = TxtPassphrase.Text ?? string.Empty;
            byte[] passBytes = Encoding.UTF8.GetBytes(passphrase);
            try
            {
                var outStream = Console.OpenStandardOutput();
                outStream.Write(passBytes, 0, passBytes.Length);
                outStream.WriteByte((byte)'\n');
                outStream.Flush();
            }
            finally
            {
                CryptographicOperations.ZeroMemory(passBytes);
                TxtPassphrase.Text = string.Empty;
            }
            _isAnswered = true;
            App.Quit(0);
        }

        private bool _isAnswered = false;
    }
}
