using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SourceGit.Models;

namespace SourceGit.Views
{
    public partial class PullRequests : ChromelessWindow
    {
        public sealed record Target(ReviewProject Project, string Remote)
        {
            public string Label => $"{Remote} · {Project.Service} · {Project.Owner}/{Project.Name}";
        }

        public PullRequests()
        {
            InitializeComponent();
            CloseOnESC = true;
        }

        public void SetRepository(ViewModels.Repository repo, bool createWithAI = false)
        {
            _repository = repo;
            var accounts = ViewModels.Preferences.Instance.HostingAccounts.Where(x => x.Service is HostingService.GitHub or HostingService.GitLab).ToList();
            _accounts = accounts;
            var hosts = accounts.Select(x => (x.Host, x.Service))
                .Append((Host: "https://github.com", Service: HostingService.GitHub))
                .Append((Host: "https://gitlab.com", Service: HostingService.GitLab)).Distinct();
            var projects = repo.Remotes
                .SelectMany(remote => hosts.Select(host => (Remote: remote.Name, Project: ReviewProject.Match(remote.URL, host.Host, host.Service))))
                .Where(x => x.Project != null)
                .Select(x => new Target(x.Project, x.Remote)).Distinct().ToList();
            _defaultAccount = ViewModels.Preferences.Instance.GetActiveWorkspace().HostingAccountKey;
            var upstream = repo.Branches.Find(b => b.FullName == repo.CurrentBranch?.Upstream);
            Projects.ItemsSource = projects;
            Projects.SelectedItem = projects.Find(x => x.Remote == upstream?.Remote) ?? projects.FirstOrDefault();
            SelectAccount();
            _createWithAI = createWithAI;
            if (createWithAI)
                PublishActions.Content = App.Text("Publish.CreateWithAI");
            if (Projects.SelectedItem == null)
                Status.Text = App.Text("PR.NoProject");
            else if (createWithAI && Accounts.SelectedItem == null)
                Status.Text = App.Text("PR.NoAccount");
        }

        private void SelectAccount()
        {
            if (Projects.SelectedItem is not Target target)
            {
                Accounts.ItemsSource = null;
                return;
            }
            var matches = _accounts.Where(x => Matches(x, target)).ToList();
            Accounts.ItemsSource = matches;
            Accounts.SelectedItem = matches.Find(x => x.GetProfileKey() == _defaultAccount) ??
                (matches.Count == 1 ? matches[0] : null);
        }

        private static bool Matches(HostingAccount account, Target target) =>
            account.Service == target.Project.Service && HostingAccount.TryNormalizeHost(account.Host, out var host) && host == target.Project.Host;

        private void OnSourceChanged(object sender, SelectionChangedEventArgs e)
        {
            if (Status == null)
                return;
            Invalidate();
            if (sender == Projects)
            {
                var gitLab = Projects.SelectedItem is Target { Project.IsGitLab: true };
                GitLabIssues.IsVisible = MergedFilter.IsVisible = gitLab;
                if (!gitLab && State.SelectedIndex == 3)
                    State.SelectedIndex = 0;
                if (!gitLab && Section.SelectedIndex == 4)
                    Section.SelectedIndex = 0;
                SelectAccount();
            }
        }

        private void Invalidate()
        {
            _pending?.Cancel();
            Requests.ItemsSource = null;
            Previous.IsEnabled = Next.IsEnabled = false;
            Page.Text = string.Empty;
            ClearDetail();
            Status.Text = string.Empty;
        }

        private void ClearDetail()
        {
            Detail.Text = string.Empty;
            DetailPrevious.IsEnabled = DetailNext.IsEnabled = false;
            DetailPage.Text = string.Empty;
            Issues.ItemsSource = null;
            Issues.IsVisible = OpenIssue.IsVisible = false;
            BranchPanel.IsVisible = false;
            _reviewedHead = null;
            ShowPipelines.IsEnabled = false;
        }

        private async Task QueryAsync(Func<HostingApi, ReviewProject, CancellationToken, Task<Action>> query)
        {
            _pending?.Cancel();
            if (Projects.SelectedItem is not Target target)
            {
                Status.Text = App.Text("PR.NoProject");
                return;
            }
            if (Accounts.SelectedItem is not HostingAccount account || !Matches(account, target))
            {
                Status.Text = App.Text("PR.NoAccount");
                return;
            }

            using var pending = new CancellationTokenSource();
            _pending = pending;
            Status.Text = App.Text("PR.Loading");
            try
            {
                var token = await account.ReadTokenAsync();
                pending.Token.ThrowIfCancellationRequested();
                if (string.IsNullOrEmpty(token))
                {
                    Status.Text = App.Text(HostingAccount.CanKeepTokens ? "HostingAccount.NoToken" : "HostingAccount.NoKeychain");
                    return;
                }
                var show = await query(new HostingApi(account.Service, account.Host, token), target.Project, pending.Token);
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

        private Task ListAsync(int page)
        {
            Invalidate();
            var state = State.SelectedIndex switch { 1 => "closed", 2 => "all", 3 => "merged", _ => "open" };
            return QueryAsync(async (api, project, token) =>
            {
                var result = await api.GetPullRequestsAsync(project, state, page, token);
                return () =>
                {
                    _page = page;
                    Page.Text = page.ToString();
                    Requests.ItemsSource = result.Items;
                    Previous.IsEnabled = page > 1;
                    Next.IsEnabled = result.HasNext;
                    if (result.Items.Count == 0)
                        Status.Text = App.Text("PR.Empty");
                };
            });
        }

        private Task DetailAsync(int page)
        {
            ClearDetail();
            if (Requests.SelectedItem is not ReviewRequest { Number: > 0 } request)
            {
                _pending?.Cancel();
                return Task.CompletedTask;
            }

            var section = Section.SelectedIndex;
            return QueryAsync(async (api, project, token) =>
            {
                string content;
                var next = false;
                string head = null;
                List<ReviewIssue> issues = [];
                if (section == 1)
                {
                    var result = await api.GetPullRequestFilesAsync(project, request.Number, page, token);
                    content = string.Join("\n\n", result.Items.Select(file =>
                        $"{FileHeader(file)}\n{file.Patch ?? App.Text("PR.NoPatch")}"));
                    next = result.HasNext;
                }
                else if (section == 4 && project.IsGitLab)
                {
                    var result = await api.GetMergeRequestIssuesAsync(project, request.Number, page, token);
                    content = string.Join("\n", result.Items.Select(issue => issue.Label));
                    issues = result.Items.FindAll(issue => issue.URL != null);
                    next = result.HasNext;
                }
                else if (section is 2 or 3)
                {
                    var result = await api.GetPullRequestCommentsAsync(project, request.Number, section == 3, page, token);
                    content = string.Join("\n\n", result.Items.Select(comment => $"{comment.Author} {comment.Path}\n{comment.Body}"));
                    next = result.HasNext;
                }
                else
                {
                    var result = await api.GetPullRequestAsync(project, request.Number, token);
                    head = result.Head;
                    if (!project.IsGitLab)
                        issues = result.GetReferencedIssues().ConvertAll(number => new ReviewIssue($"#{number}", $"{project.WebURL}/issues/{number}"));
                    content = $"{request.Label}\n{request.Author} · {(result.Merged ? App.Text("PR.Merged") : request.State)}\n{result.Source} → {result.Target}\n\n{result.Body}";
                }

                return () =>
                {
                    Detail.Text = string.IsNullOrWhiteSpace(content) ? App.Text("PR.EmptySection") : content;
                    _detailPage = page;
                    DetailPage.Text = section == 0 ? string.Empty : page.ToString();
                    DetailNext.IsEnabled = next;
                    DetailPrevious.IsEnabled = page > 1;
                    Issues.ItemsSource = issues;
                    Issues.IsVisible = OpenIssue.IsVisible = issues.Count > 0;
                    Issues.SelectedIndex = 0;
                    if (OperationJournal.IsCommitId(head))
                    {
                        _reviewedHead = head;
                        ReviewedCommit.Text = App.Text("PR.Commit", head[..12]);
                        ReviewedCommit.SetValue(ToolTip.TipProperty, head);
                        BranchName.Text = project.IsGitLab ? $"mr-{request.Number}" : $"pr-{request.Number}";
                        BranchPanel.IsVisible = true;
                        ShowPipelines.IsEnabled = true;
                    }
                };
            });
        }

        protected override void OnClosed(EventArgs e)
        {
            _pending?.Cancel();
            _fetch?.Cancel();
            base.OnClosed(e);
        }

        private async void OnLoad(object sender, RoutedEventArgs e) => await ListAsync(1);
        private async void OnPrevious(object sender, RoutedEventArgs e) => await ListAsync(_page - 1);
        private async void OnNext(object sender, RoutedEventArgs e) => await ListAsync(_page + 1);
        private async void OnRequestSelected(object sender, SelectionChangedEventArgs e) => await DetailAsync(1);
        private async void OnSectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (Requests?.SelectedItem is ReviewRequest)
                await DetailAsync(1);
        }
        private async void OnDetailPrevious(object sender, RoutedEventArgs e) => await DetailAsync(_detailPage - 1);
        private async void OnDetailNext(object sender, RoutedEventArgs e) => await DetailAsync(_detailPage + 1);

        protected override async void OnOpened(EventArgs e)
        {
            base.OnOpened(e);
            if (_createWithAI && Projects.SelectedItem is Target target &&
                Accounts.SelectedItem is HostingAccount account && Matches(account, target))
                await OpenProposalAsync(target, account, null, null);
        }

        private async void OnPublishMenu(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button || Projects.SelectedItem is not Target target ||
                Accounts.SelectedItem is not HostingAccount account || !Matches(account, target))
            {
                Status.Text = App.Text("PR.NoAccount");
                return;
            }

            if (_createWithAI)
            {
                await OpenProposalAsync(target, account, null, null);
                return;
            }

            var menu = new ContextMenu();
            void Add(string label, ReviewRequest request, ReviewAction? action)
            {
                var item = new MenuItem { Header = App.Text(label) };
                item.Click += async (_, _) => await OpenProposalAsync(target, account, request, action);
                menu.Items.Add(item);
            }

            Add("Publish.New", null, null);
            if (Requests.SelectedItem is ReviewRequest request && OperationJournal.IsCommitId(_reviewedHead))
            {
                Add("Publish.Comment", request, ReviewAction.Comment);
                Add("Publish.Approve", request, ReviewAction.Approve);
                if (!target.Project.IsGitLab)
                    Add("Publish.RequestChanges", request, ReviewAction.RequestChanges);
            }
            menu.Open(button);
        }

        private async Task OpenProposalAsync(Target target, HostingAccount account, ReviewRequest request, ReviewAction? action)
        {
            var dialog = new PublishProposal();
            dialog.SetContext(_repository, target.Project, account, request, action, _reviewedHead, target.Remote, _createWithAI);
            await dialog.ShowDialog(this);
            if (dialog.Published)
                await ListAsync(1);
        }

        private async void OnShowPipelines(object sender, RoutedEventArgs e)
        {
            if (Projects.SelectedItem is Target target && Requests.SelectedItem is ReviewRequest request &&
                Accounts.SelectedItem is HostingAccount account && Matches(account, target) &&
                OperationJournal.IsCommitId(_reviewedHead))
            {
                var window = new ReviewPipelines();
                window.SetContext(target.Project, account, request.Number, _reviewedHead);
                await window.ShowDialog(this);
            }
        }

        private async void OnCreateBranch(object sender, RoutedEventArgs e)
        {
            if (_fetch != null || Projects.SelectedItem is not Target target ||
                Requests.SelectedItem is not ReviewRequest { Number: > 0 } request ||
                !OperationJournal.IsCommitId(_reviewedHead))
                return;

            var remote = _repository.Remotes.Find(x => x.Name == target.Remote);
            if (remote == null)
            {
                Status.Text = App.Text("PR.Branch.RemoteChanged");
                return;
            }

            var name = BranchName.Text?.Trim();
            if (!RefName.IsValidBranchName(name))
            {
                Status.Text = App.Text("PR.Branch.InvalidSelection");
                return;
            }

            using var fetch = new CancellationTokenSource();
            _fetch = fetch;
            CreateBranch.IsEnabled = false;
            Status.Text = App.Text("PR.Fetching");
            try
            {
                using var watcher = _repository.LockWatcher();
                var command = new Commands.FetchReview(_repository.FullPath, remote, target.Project) { RaiseError = false };
                var result = await command.CreateBranchAsync(request.Number, _reviewedHead, name, fetch.Token);
                if (result == Commands.FetchReviewResult.Created)
                {
                    _repository.MarkBranchesDirtyManually();
                    _repository.SendNotification(App.Text("PR.Branch.Created", name));
                }
                if (IsVisible && ReferenceEquals(Projects.SelectedItem, target) && ReferenceEquals(Requests.SelectedItem, request))
                    Status.Text = App.Text($"PR.Branch.{result}", name);
            }
            finally
            {
                _fetch = null;
                CreateBranch.IsEnabled = true;
            }
        }

        private void OnBrowser(object sender, RoutedEventArgs e)
        {
            if (Projects.SelectedItem is Target target)
                Native.OS.OpenBrowser(Requests.SelectedItem is ReviewRequest { Number: > 0 } request ?
                    target.Project.RequestURL(request.Number) : target.Project.RequestsURL);
        }

        private void OnOpenIssue(object sender, RoutedEventArgs e)
        {
            if (Issues.SelectedItem is ReviewIssue { URL: { } url })
                Native.OS.OpenBrowser(url);
        }

        private List<HostingAccount> _accounts = [];
        private static string FileHeader(ReviewFile file) =>
            file.Additions.HasValue ? $"{file.Path}  +{file.Additions} / −{file.Deletions}" : file.Path;

        private bool _createWithAI;
        private ViewModels.Repository _repository;
        private CancellationTokenSource _fetch;
        private string _reviewedHead;
        private string _defaultAccount;
        private CancellationTokenSource _pending;
        private int _page;
        private int _detailPage;
    }
}
