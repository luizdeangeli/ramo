using System.Threading.Tasks;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class SyncReview : ChromelessWindow
    {
        public SyncReview()
        {
            InitializeComponent();
            CloseOnESC = true;
        }

        public static async Task<bool> AskAsync(ViewModels.Repository repo, Commands.SyncPreview preview, Models.Remote remote,
            bool force = false, bool tags = false, Models.MergeOptions options = null, Models.DealWithLocalChanges changes = default,
            System.Func<Commands.SyncPreview, Task<bool>> confirm = null, int index = 1, int total = 1)
        {
            if (!await preview.LoadAsync())
            {
                if (!preview.CancellationToken.IsCancellationRequested)
                    repo.SendNotification(App.Text(preview.MultipleDestinations ? "Sync.Multiple" : "Sync.Error"), true);
                return false;
            }

            if (!preview.IsPush)
            {
                repo.MarkFetched();
                repo.MarkBranchesDirtyManually();
            }

            if (confirm != null)
            {
                if (!await confirm(preview))
                    return false;
            }
            else
            {
                if (Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner })
                    return false;

                var dialog = new SyncReview();
                dialog.Fill(preview, remote, force, tags, options, changes);
                if (total > 1)
                {
                    dialog.Route.Text = $"{index}/{total}   {dialog.Route.Text}";
                    dialog.Proceed.Content = App.Text(index < total ? "Sync.Next" : "Sync.SendBatch");
                }
                if (!await dialog.ShowDialog<bool>(owner))
                    return false;
            }

            if (await preview.IsCurrentAsync())
                return true;

            if (!preview.CancellationToken.IsCancellationRequested)
                repo.SendNotification(App.Text("Sync.Changed"), true);
            return false;
        }

        private void Fill(Commands.SyncPreview preview, Models.Remote remote, bool force, bool tags,
            Models.MergeOptions options, Models.DealWithLocalChanges changes)
        {
            var destination = $"{Models.Remote.HidePassword(remote.Name)}/{preview.Destination}";
            Route.Text = preview.IsPush ? $"{preview.Local}  →  {destination}" : $"{destination}  →  {preview.Local}";
            Address.Text = $"{preview.CheckedAt:T}  ·  {Models.Remote.HidePassword(preview.Endpoint)}";
            Stats.Text = App.Text("Sync.Stats", preview.FileCount, preview.Added, preview.Removed, preview.Binary);
            var local = $"{preview.Local}  {preview.LocalTip}";
            var server = $"{destination}  {preview.RemoteTip ?? App.Text("Sync.New")}";
            Revisions.Text = preview.IsPush ? $"{local}\n{server}" : $"{server}\n{local}";
            LocalHeading.Text = App.Text("Sync.Local", preview.Ahead);
            RemoteHeading.Text = App.Text("Sync.Remote", preview.Behind);
            RemoteList.Text = Limited(preview.RemoteCommits, preview.Behind, 20);
            LocalList.Text = Limited(preview.LocalCommits, preview.Ahead, 20);
            Paths.Text = Limited(string.Join('\n', preview.Files), preview.FileCount, 40);
            if (preview.IsPush)
            {
                Proceed.Content = App.Text(force ? "Push.Force" : "Push");
                Strategy.Text = App.Text(force ? "Push.Force" : "Push") + (tags ? "  ·  " + App.Text("Push.WithAllTags") : string.Empty);
                if (preview.Behind > 0)
                {
                    Warning.Text = force ? App.Text("Sync.Overwrite", preview.Behind) : App.Text("Sync.Rejected");
                    Proceed.IsEnabled = force;
                }
            }
            else
            {
                Proceed.Content = App.Text("Pull");
                var strategy = options.Rebase ? "rebase" : $"merge {options.ToMergeArgs()}";
                var status = preview.Behind == 0 ? "Sync.Current" : preview.CanFastForward ? "Sync.Fast" : "Sync.Diverged";
                Strategy.Text = $"{strategy}  ·  {App.Text(status)}\n{App.Text("Pull.LocalChanges")} {App.Text($"DealWithLocalChanges.{changes}")}";
                if (options.FastForwardOnly && !options.Rebase && preview.Ahead > 0 && preview.Behind > 0)
                {
                    Proceed.IsEnabled = false;
                    Warning.Text = App.Text("Sync.NoFast");
                }
                else if (preview.Ahead > 0 && preview.Behind > 0)
                {
                    Warning.Text = App.Text(preview.Conflicts switch
                    {
                        true => "Sync.Conflict",
                        false => "Sync.Clean",
                        _ => "Sync.Unknown",
                    });
                }
            }

            Warning.IsVisible = !string.IsNullOrEmpty(Warning.Text);
        }

        private static string Limited(string text, int count, int limit)
        {
            if (count == 0)
                return "—";
            return text.TrimEnd() + (count > limit ? "\n" + App.Text("Sync.More", count - limit) : string.Empty);
        }

        private void Confirm(object sender, RoutedEventArgs e)
        {
            Close(true);
        }

        private void CloseWindow(object sender, RoutedEventArgs e)
        {
            Close(false);
        }
    }
}
