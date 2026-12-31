using System;
using System.Threading;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class RegressionCandidates : ChromelessWindow
    {
        public RegressionCandidates()
        {
            InitializeComponent();
            CloseOnESC = true;
        }

        public Models.Commit CommitToOpen { get; private set; }

        public void SetContext(ViewModels.Compare comparison, string path)
        {
            _comparison = comparison;
            _path = path;
            ContextText.Text = $"{path}\n{comparison.BaseHead.SHA} → {comparison.ToHead.SHA}";
        }

        protected override async void OnOpened(EventArgs args)
        {
            base.OnOpened(args);
            using var cancellation = new CancellationTokenSource();
            _pending = cancellation;
            Status.Text = App.Text("ReviewAI.Searching");
            try
            {
                var commits = await _comparison.FindRegressionCandidatesAsync(_path, cancellation.Token);
                if (cancellation.IsCancellationRequested)
                    return;
                Candidates.ItemsSource = commits;
                Candidates.SelectedIndex = 0;
                Status.Text = commits.Count == 0 ? App.Text("ReviewAI.NoCandidates") :
                    commits.Count == 100 ? App.Text("ReviewAI.CandidateLimit") : string.Empty;
            }
            catch (Exception) when (!cancellation.IsCancellationRequested)
            {
                Status.Text = App.Text("ReviewAI.SearchFailed");
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                _pending = null;
            }
        }

        protected override void OnClosed(EventArgs args)
        {
            _pending?.Cancel();
            base.OnClosed(args);
        }

        private void OnDiff(object sender, RoutedEventArgs e)
        {
            if (Candidates.SelectedItem is Models.Commit commit)
            {
                CommitToOpen = commit;
                Close();
            }
        }

        private async void OnAnalyze(object sender, RoutedEventArgs e)
        {
            if (Candidates.SelectedItem is Models.Commit commit && AgentMenu.FindAgent() is { } agent)
            {
                var window = new AgentTask
                {
                    DataContext = ViewModels.AgentTask.InvestigateCommit(_comparison.Repository, agent, commit, _path),
                };
                await window.ShowDialog(this);
            }
        }

        private ViewModels.Compare _comparison;
        private string _path;
        private CancellationTokenSource _pending;
    }
}
