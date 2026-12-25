using System;
using System.Diagnostics;

using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class ConfirmRestart : ChromelessWindow
    {
        public ConfirmRestart()
        {
            InitializeComponent();
        }

        private async void Restart(object _1, RoutedEventArgs _2)
        {
            if (App.GetLauncher() is { IsBusy: true } launcher && !await launcher.ConfirmCloseAsync())
                return;

            var selfExecFile = Environment.ProcessPath;
            Process.Start(selfExecFile);
            App.Quit(-1);
        }
    }
}
