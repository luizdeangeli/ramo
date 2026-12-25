using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

using Avalonia.VisualTree;

namespace SourceGit.Views
{
    /// <summary>
    ///     Commands of the "Actions" menu that work on the selected files.
    /// </summary>
    public partial class Launcher
    {
        private async Task RunFileCommandAsync(ViewModels.Repository repo, string cmd)
        {
            if (!IsSelectionEnough(repo, "repo.file." + cmd))
                return;

            var selected = GetSelectedFiles(repo);
            switch (cmd)
            {
                case "open":
                    Native.OS.OpenWithDefaultEditor(Native.OS.GetAbsPath(repo.FullPath, selected.Files[0].Path));
                    break;
                case "reveal":
                    Native.OS.OpenInFileManager(Native.OS.GetAbsPath(repo.FullPath, selected.Files[0].Path));
                    break;
                case "copypath":
                    await this.CopyTextAsync(string.Join(Environment.NewLine, selected.Files.ConvertAll(x => x.Path)));
                    break;
                case "diff":
                    if (selected.Commit == null)
                        repo.WorkingCopy.UseExternalDiffTool(selected.Files[0], selected.IsUnstaged);
                    else if (repo.Histories.DetailContext is ViewModels.CommitDetail detail)
                        detail.OpenChangeInMergeTool(selected.Files[0]);
                    break;
                case "stage":
                    if (this.FindDescendantOfType<WorkingCopy>() is { } staging)
                        await staging.StageSelectedOrAllAsync();
                    break;
                case "unstage":
                    if (this.FindDescendantOfType<WorkingCopy>() is { } unstaging)
                        await unstaging.UnstageSelectedOrAllAsync();
                    break;
                case "commit":
                    if (this.FindDescendantOfType<WorkingCopy>() is { } committing)
                        await committing.StageSelectedAndStartCommitAsync();
                    break;
                case "remove":
                    if (repo.CanCreatePopup())
                        repo.ShowPopup(new ViewModels.RemoveFiles(repo, selected.Files));
                    break;
                case "ignore":
                    if (repo.CanCreatePopup())
                        repo.ShowPopup(new ViewModels.AddToIgnore(repo, Models.GitIgnoreFile.GetRuleOfPath(selected.Files[0].Path, false)));
                    break;
                case "untrack":
                    await repo.WorkingCopy.StopTrackingAsync(selected.Files);
                    break;
                case "log":
                    this.ShowWindow(selected.Commit == null ?
                        new ViewModels.FileHistories(repo.FullPath, selected.Files[0].Path) :
                        new ViewModels.FileHistories(repo.FullPath, selected.Files[0].Path, selected.Commit.SHA));
                    break;
                case "blame":
                    var commit = selected.Commit ?? await new Commands.QuerySingleCommit(repo.FullPath, "HEAD").GetResultAsync();
                    if (commit != null)
                        this.ShowWindow(new ViewModels.Blame(repo.FullPath, selected.Files[0].Path, commit));
                    break;
            }
        }

        /// <summary>
        ///     Files selected in the file status page or in the commit shown in the history.
        /// </summary>
        private static (List<Models.Change> Files, bool IsUnstaged, Models.Commit Commit) GetSelectedFiles(ViewModels.Repository repo)
        {
            if (repo.IsWorkingCopyVisible)
            {
                if (repo.WorkingCopy.SelectedUnstaged is { Count: > 0 } unstaged)
                    return (unstaged.Changes, true, null);

                if (repo.WorkingCopy.SelectedStaged is { Count: > 0 } staged)
                    return (staged.Changes, false, null);
            }
            else if (repo.IsDashboardVisible && repo.Histories.DetailContext is ViewModels.CommitDetail { ChangeSelection.Count: > 0 } detail)
            {
                return (detail.ChangeSelection.Changes, false, detail.Commit);
            }

            return ([], false, null);
        }

        private static bool IsSelectionEnough(ViewModels.Repository repo, string cmd)
        {
            if (cmd.Equals("repo.createpr", StringComparison.Ordinal))
                return GetPullRequestURL(repo) != null;

            if (!cmd.StartsWith("repo.file.", StringComparison.Ordinal))
                return true;

            // These two act on every file when nothing is selected.
            if (cmd.Equals("repo.file.stage", StringComparison.Ordinal))
                return repo is { IsWorkingCopyVisible: true, WorkingCopy.VisibleUnstaged.Count: > 0 };
            if (cmd.Equals("repo.file.unstage", StringComparison.Ordinal))
                return repo is { IsWorkingCopyVisible: true, WorkingCopy.VisibleStaged.Count: > 0 };

            var (files, isUnstaged, commit) = GetSelectedFiles(repo);
            if (files.Count == 0)
                return false;

            var isSingle = files.Count == 1;
            var isLocal = commit == null;
            var hasConflicts = files.Exists(x => x.IsConflicted);
            return cmd switch
            {
                "repo.file.open" => isSingle && File.Exists(Native.OS.GetAbsPath(repo.FullPath, files[0].Path)),
                "repo.file.reveal" => isSingle && Path.Exists(Native.OS.GetAbsPath(repo.FullPath, files[0].Path)),
                "repo.file.diff" => isSingle && !hasConflicts,
                "repo.file.remove" => isLocal && !hasConflicts,
                "repo.file.untrack" => isLocal && !hasConflicts && files.TrueForAll(IsTracked),
                "repo.file.ignore" => isLocal && isSingle && isUnstaged && files[0].WorkTree == Models.ChangeState.Untracked,
                "repo.file.commit" => isLocal && !hasConflicts,
                "repo.file.log" or "repo.file.blame" => isSingle && (!isLocal || HasHistory(files[0])),
                _ => true,
            };
        }

        private static bool IsTracked(Models.Change change)
        {
            return change.WorkTree != Models.ChangeState.Untracked && change.Index != Models.ChangeState.Deleted;
        }

        private static bool HasHistory(Models.Change change)
        {
            return change.WorkTree is not (Models.ChangeState.Untracked or Models.ChangeState.Added) && change.Index != Models.ChangeState.Added;
        }

        private static string GetPullRequestURL(ViewModels.Repository repo)
        {
            if (repo.CurrentBranch is not { IsDetachedHead: false, Upstream: { Length: > 0 } upstreamName })
                return null;

            var upstream = repo.Branches.Find(x => x.FullName.Equals(upstreamName, StringComparison.Ordinal));
            var remote = upstream == null ? null : repo.Remotes.Find(x => x.Name.Equals(upstream.Remote, StringComparison.Ordinal));
            return remote != null && remote.TryGetCreatePullRequestURL(out var url, upstream.Name) ? url : null;
        }

        private static void CreatePullRequest(ViewModels.Repository repo)
        {
            if (GetPullRequestURL(repo) is { } url)
                Native.OS.OpenBrowser(url);
            else
                repo.SendNotification(App.Text("Shell.Menu.CreatePR.NoRemote"), true);
        }
    }
}
