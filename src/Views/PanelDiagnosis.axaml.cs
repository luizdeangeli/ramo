using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class PanelDiagnosis : ChromelessWindow
    {
        public PanelDiagnosis()
        {
            InitializeComponent();
            CloseOnESC = true;
        }

        public void SetReport(Models.PanelDiagnosis result)
        {
            Message.Text = result.Report;
            Proceed.Content = App.Text(result.Action switch
            {
                Models.PanelAction.Preferences => "Hotkeys.Global.OpenPreferences",
                Models.PanelAction.Locate => "Panel.Locate",
                _ => "Welcome.OpenOrInit",
            });
        }

        private async void OnCopy(object sender, RoutedEventArgs e)
        {
            await this.CopyTextAsync(Message.Text);
        }

        private void OnProceed(object sender, RoutedEventArgs e)
        {
            Close(true);
        }
    }
}
