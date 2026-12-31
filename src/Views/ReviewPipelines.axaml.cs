using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SourceGit.Models;

namespace SourceGit.Views
{
    public partial class ReviewPipelines : ChromelessWindow
    {
        public ReviewPipelines()
        {
            InitializeComponent();
            CloseOnESC = true;
        }

        public void SetContext(ReviewProject project, HostingAccount account, int request, string sha)
        {
            _project = project;
            _account = account;
            _request = request;
            _sha = sha;
            Revision.Text = App.Text("CI.Revision", sha);
        }

        protected override async void OnOpened(EventArgs e)
        {
            base.OnOpened(e);
            await LoadPipelinesAsync(1);
        }

        protected override void OnClosed(EventArgs e)
        {
            _pending?.Cancel();
            _api = null;
            base.OnClosed(e);
        }

        private async Task LoadAsync(Func<HostingApi, CancellationToken, Task<Action>> run)
        {
            _pending?.Cancel();
            using var pending = new CancellationTokenSource();
            _pending = pending;
            Status.Text = App.Text("PR.Loading");
            try
            {
                if (_api == null)
                {
                    var service = _account.Service;
                    var host = _account.Host;
                    var token = await _account.ReadTokenAsync();
                    pending.Token.ThrowIfCancellationRequested();
                    if (string.IsNullOrEmpty(token))
                    {
                        Status.Text = App.Text(HostingAccount.CanKeepTokens ? "HostingAccount.NoToken" : "HostingAccount.NoKeychain");
                        return;
                    }
                    _api = new HostingApi(service, host, token);
                }

                var show = await run(_api, pending.Token);
                pending.Token.ThrowIfCancellationRequested();
                Status.Text = string.Empty;
                show();
            }
            catch (OperationCanceledException) when (pending.IsCancellationRequested)
            {
            }
            catch (HostingApiException error)
            {
                if (!pending.IsCancellationRequested)
                    Status.Text = ViewModels.RemoteRepositories.Describe(error);
            }
            catch (Exception)
            {
                if (!pending.IsCancellationRequested)
                    Status.Text = App.Text("PR.Error");
            }
            finally
            {
                if (_pending == pending)
                    _pending = null;
            }
        }

        private Task LoadPipelinesAsync(int page)
        {
            Pipelines.ItemsSource = null;
            ClearJobs();
            PipelinePrevious.IsEnabled = PipelineNext.IsEnabled = false;
            return LoadAsync(async (api, token) =>
            {
                var result = await api.GetReviewPipelinesAsync(_project, _request, _sha, page, token);
                return () =>
                {
                    _pipelinePage = page;
                    Pipelines.ItemsSource = result.Items;
                    PipelinePrevious.IsEnabled = page > 1;
                    PipelineNext.IsEnabled = result.HasNext;
                    if (result.Items.Count == 0)
                        Status.Text = App.Text("CI.Empty");
                };
            });
        }

        private void ClearJobs()
        {
            Jobs.ItemsSource = null;
            JobPrevious.IsEnabled = JobNext.IsEnabled = false;
            Detail.Text = string.Empty;
            LogButton.IsEnabled = false;
            SetLog(null);
        }

        private void SetLog(string text)
        {
            _log = text;
            ExplainButton.IsEnabled = !string.IsNullOrWhiteSpace(text);
        }

        private void OnExplainLog(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_log) || Jobs.SelectedItem is not ReviewJob job)
                return;

            // The end of the log is where the failure is.
            var text = _log.Length > AI.DiffPackage.MaxCharsPerFile - 1000 ? _log[^(AI.DiffPackage.MaxCharsPerFile - 1000)..] : _log;
            this.RunAgent(agent => ViewModels.AgentTask.ExplainText(null, agent, App.Text("CI.ExplainLog"), "pipeline-log.txt", text,
                $"The log of a failed job of a CI pipeline, named {job.Name}. It may be only the end of the log. " +
                "Point to the lines that show the failure, say the most likely cause and what to check in the code or in the pipeline."));
        }

        private Task LoadJobsAsync(int page)
        {
            ClearJobs();
            if (Pipelines.SelectedItem is not ReviewPipeline pipeline)
            {
                _pending?.Cancel();
                return Task.CompletedTask;
            }

            return LoadAsync(async (api, token) =>
            {
                var result = await api.GetReviewJobsAsync(_project, pipeline, page, token);
                return () =>
                {
                    _jobPage = page;
                    Jobs.ItemsSource = result.Items;
                    JobPrevious.IsEnabled = page > 1;
                    JobNext.IsEnabled = result.HasNext;
                    if (result.Items.Count == 0)
                        Status.Text = App.Text("CI.EmptyJobs");
                };
            });
        }

        private void OnJobChanged(object sender, SelectionChangedEventArgs e)
        {
            if (Jobs.SelectedItem is ReviewJob job)
            {
                _pending?.Cancel();
                Status.Text = string.Empty;
                Detail.Text = DescribeJob(job);
                LogButton.IsEnabled = job.Failed;
                SetLog(null);
            }
            else
            {
                Detail.Text = string.Empty;
                LogButton.IsEnabled = false;
                SetLog(null);
            }
        }

        private static string DescribeJob(ReviewJob job)
        {
            var lines = new List<string> { $"{job.Label}  ·  {Duration(job.Duration)}" };
            if (!string.IsNullOrEmpty(job.Stage))
                lines.Add(App.Text("CI.Stage", job.Stage));
            foreach (var step in job.Steps)
                lines.Add($"{step.Name}  ·  {step.Status}  ·  {Duration(step.Duration)}");
            return string.Join('\n', lines);
        }

        private static string Duration(TimeSpan? duration) => duration?.ToString(@"hh\:mm\:ss") ?? "—";

        private async void OnLog(object sender, RoutedEventArgs e)
        {
            if (Pipelines.SelectedItem is not ReviewPipeline pipeline || Jobs.SelectedItem is not ReviewJob { Failed: true } job)
                return;

            LogButton.IsEnabled = false;
            await LoadAsync(async (api, token) =>
            {
                var log = await api.GetReviewLogAsync(_project, pipeline, job.Id, token);
                return () =>
                {
                    var warning = log.TransferLimitReached ? App.Text("CI.LogLimit") :
                        log.IsExcerpt ? App.Text("CI.LogExcerpt") : string.Empty;
                    Detail.Text = $"{DescribeJob(job)}\n\n{warning}\n{log.Text}";
                    SetLog(log.Text);
                };
            });
            if (ReferenceEquals(Jobs.SelectedItem, job))
                LogButton.IsEnabled = true;
        }

        private async void OnRefresh(object sender, RoutedEventArgs e) => await LoadPipelinesAsync(1);
        private async void OnPipelineChanged(object sender, SelectionChangedEventArgs e) => await LoadJobsAsync(1);
        private async void OnPipelinePrevious(object sender, RoutedEventArgs e) => await LoadPipelinesAsync(_pipelinePage - 1);
        private async void OnPipelineNext(object sender, RoutedEventArgs e) => await LoadPipelinesAsync(_pipelinePage + 1);
        private async void OnJobPrevious(object sender, RoutedEventArgs e) => await LoadJobsAsync(_jobPage - 1);
        private async void OnJobNext(object sender, RoutedEventArgs e) => await LoadJobsAsync(_jobPage + 1);
        private void OnBrowser(object sender, RoutedEventArgs e) =>
            Native.OS.OpenBrowser(_project.IsGitLab ? $"{_project.RequestURL(_request)}/pipelines" :
                $"{_project.RequestURL(_request)}/checks");

        private ReviewProject _project;
        private HostingAccount _account;
        private HostingApi _api;
        private CancellationTokenSource _pending;
        private int _request;
        private string _sha;
        private int _pipelinePage;
        private int _jobPage;
        private string _log;
    }
}
