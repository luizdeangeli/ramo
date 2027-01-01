using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Interactivity;
using SourceGit.Models;

namespace SourceGit.Views
{
    public partial class PublishProposal : ChromelessWindow
    {
        public PublishProposal()
        {
            InitializeComponent();
            CloseOnESC = true;
        }

        public bool Published { get; private set; }

        public void SetContext(ViewModels.Repository repository, ReviewProject project, HostingAccount account,
            ReviewRequest request, ReviewAction? action, string head, string remote, bool createWithAI)
        {
            _repository = repository;
            _project = project;
            _account = account;
            _request = request;
            _action = action;
            _head = head;
            ContextText.Text = $"{account.Username} · {project.Service} · {project.WebURL}";
            if (request == null)
            {
                var current = repository.CurrentBranch;
                var upstream = repository.Branches.Find(b => b.FullName == current?.Upstream && b.Remote == remote);
                Source.Text = upstream?.Name ?? (current is { IsDetachedHead: false } ? current.Name : string.Empty);
                if (createWithAI)
                {
                    PublishAsDraft.IsChecked = true;
                    Status.Text = App.Text("Publish.AIChooseBranches");
                }
                return;
            }

            var label = action switch
            {
                ReviewAction.Approve => "Publish.Approve",
                ReviewAction.RequestChanges => "Publish.RequestChanges",
                _ => "Publish.Comment",
            };
            ContextText.Text += $"\n{App.Text(label)} · {request.Label}\n{head}";
            Branches.IsVisible = Subject.IsVisible = PublishAsDraft.IsVisible = false;
            Body.IsVisible = !(project.IsGitLab && action == ReviewAction.Approve);

            // For a review, the draft is about what the request changes, as the service tells it.
            Draft.IsVisible = Body.IsVisible;
            Draft.Content = App.Text("Publish.DraftReview");
        }

        protected override void OnClosed(EventArgs args)
        {
            _active?.Cancel();
            base.OnClosed(args);
        }

        private async Task RunAsync(Func<HostingApi, CancellationToken, Task> run)
        {
            if (_active != null)
                return;

            using var cancellation = new CancellationTokenSource();
            _active = cancellation;
            Prepare.IsEnabled = Publish.IsEnabled = Draft.IsEnabled = false;
            Status.Text = App.Text("PR.Loading");
            try
            {
                var token = await _account.ReadTokenAsync();
                cancellation.Token.ThrowIfCancellationRequested();
                if (string.IsNullOrEmpty(token))
                {
                    Status.Text = App.Text("HostingAccount.NoToken");
                    return;
                }
                var api = new HostingApi(_account.Service, _account.Host, token);
                var actor = await api.GetUsernameAsync(cancellation.Token);
                if (!actor.Equals(_account.Username, StringComparison.OrdinalIgnoreCase))
                {
                    Status.Text = App.Text("Publish.AccountChanged");
                    return;
                }
                await run(api, cancellation.Token);
            }
            catch (ReviewPublishUncertainException)
            {
                _uncertain = true;
                _prepared = false;
                Status.Text = App.Text("Publish.Uncertain");
            }
            catch (ReviewChangedException)
            {
                _prepared = false;
                Status.Text = App.Text("Publish.Changed");
            }
            catch (HostingApiException error)
            {
                Status.Text = ViewModels.RemoteRepositories.Describe(error);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
                Status.Text = App.Text("Publish.Invalid");
            }
            finally
            {
                _active = null;
                Prepare.IsEnabled = !_uncertain || _request == null;
                Draft.IsEnabled = true;
                Publish.IsEnabled = _prepared && !_uncertain && !Published;
            }
        }

        private async void OnPrepare(object sender, RoutedEventArgs e) => await PrepareAsync();

        private async Task PrepareAsync()
        {
            await RunAsync(async (api, token) =>
            {
                _prepared = false;
                if (_request == null)
                {
                    if (!RefName.IsValidBranchName(Source.Text?.Trim()) || !RefName.IsValidBranchName(Destination.Text?.Trim()))
                    {
                        Status.Text = App.Text("Publish.Invalid");
                        return;
                    }
                    _source = await api.GetReviewBranchAsync(_project, Source.Text.Trim(), token);
                    _destination = await api.GetReviewBranchAsync(_project, Destination.Text.Trim(), token);
                    if (_source.Name == _destination.Name)
                    {
                        Status.Text = App.Text("Publish.Invalid");
                        return;
                    }

                    var existing = await api.FindOpenReviewAsync(_project, _source.Name, _destination.Name, token);
                    if (existing.HasValue)
                    {
                        _publishedNumber = existing.Value;
                        Status.Text = App.Text("Publish.Existing", existing.Value);
                        return;
                    }
                    _uncertain = false;
                    Status.Text = $"{_source.Name}  {_source.Sha}\n{_destination.Name}  {_destination.Sha}";
                }
                else
                {
                    var actual = await api.GetPullRequestAsync(_project, _request.Number, token);
                    if (_head != actual.Head)
                        throw new ReviewChangedException();
                    Status.Text = $"{actual.Source} → {actual.Target}\n{_head}";
                }
                _prepared = true;
            });
        }

        private async void OnPublish(object sender, RoutedEventArgs e)
        {
            if (!_prepared || _uncertain || Published)
                return;
            var body = Body.Text?.Trim() ?? string.Empty;
            var title = Subject.Text?.Trim();
            var asDraft = PublishAsDraft.IsChecked == true;
            if ((_request == null && (!PreparedBranches || string.IsNullOrWhiteSpace(title))) ||
                (_request != null && _action != ReviewAction.Approve && body.Length == 0))
            {
                Status.Text = App.Text("Publish.Invalid");
                return;
            }

            await RunAsync(async (api, token) =>
            {
                if (_request == null)
                {
                    var existing = await api.FindOpenReviewAsync(_project, _source.Name, _destination.Name, token);
                    if (existing.HasValue)
                    {
                        _publishedNumber = existing.Value;
                        Status.Text = App.Text("Publish.Existing", existing.Value);
                        _prepared = false;
                        return;
                    }
                    _publishedNumber = await api.CreateReviewAsync(_project, _source, _destination, title, body, token, draft: asDraft);
                }
                else
                {
                    await api.PublishReviewActionAsync(_project, _request.Number, _head, _action.Value, body, token);
                }

                Published = true;
                Status.Text = App.Text("Publish.Sent");
            });
        }

        private bool PreparedBranches => _source?.Name == Source.Text?.Trim() && _destination?.Name == Destination.Text?.Trim();

        /// <summary>
        ///     Reads the files of the request up to a limit, and shows what would be sent before anything goes to the agent.
        /// </summary>
        private async Task DraftReviewAsync()
        {
            if (AgentMenu.FindAgent() is not { } agent)
                return;

            const int maxPages = 8;
            var files = new List<(string Path, string Patch)>();
            var partial = false;
            var loaded = false;
            await RunAsync(async (api, token) =>
            {
                for (var page = 1; ; page++)
                {
                    var result = await api.GetPullRequestFilesAsync(_project, _request.Number, page, token);
                    files.AddRange(result.Items.Select(x => (x.Path, x.Patch)));
                    if (!result.HasNext)
                        break;

                    if (page == maxPages)
                    {
                        partial = true;
                        break;
                    }
                }

                loaded = true;
                Status.Text = string.Empty;
            });

            if (!loaded)
                return;

            var (diff, without) = AI.DiffPackage.FromPatches(files);
            if (diff.Length == 0)
            {
                Status.Text = App.Text("Publish.NoPatches");
                return;
            }

            var window = new AgentTask
            {
                DataContext = ViewModels.AgentTask.DraftPullRequestReview(_repository, agent, _request.Label, diff, without, partial, text => Body.Text = text),
            };
            await window.ShowDialog(this);
        }

        private async void OnDraft(object sender, RoutedEventArgs e)
        {
            if (_active != null || Published)
                return;

            if (_request != null)
            {
                await DraftReviewAsync();
                return;
            }

            if (AgentMenu.FindAgent() is not { } agent)
                return;

            if (!_prepared || !PreparedBranches)
                await PrepareAsync();
            if (!_prepared || !PreparedBranches)
                return;

            var window = new AgentTask
            {
                DataContext = ViewModels.AgentTask.DraftReview(_repository, agent, _source, _destination, _project.IsGitLab,
                    Body.Text, text =>
                    {
                        var separator = text.IndexOf('\n');
                        Subject.Text = text[..separator].Trim();
                        Body.Text = text[(separator + 1)..].Trim();
                    }),
            };
            await window.ShowDialog(this);
        }

        private void OnBrowser(object sender, RoutedEventArgs e)
        {
            var number = _publishedNumber ?? _request?.Number;
            Native.OS.OpenBrowser(number.HasValue ? _project.RequestURL(number.Value) : _project.RequestsURL);
        }

        private ViewModels.Repository _repository;
        private ReviewProject _project;
        private HostingAccount _account;
        private ReviewRequest _request;
        private ReviewAction? _action;
        private string _head;
        private ReviewBranch _source;
        private ReviewBranch _destination;
        private int? _publishedNumber;
        private bool _prepared;
        private bool _uncertain;
        private CancellationTokenSource _active;
    }
}
