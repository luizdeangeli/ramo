using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public record RepositoryCandidate(string Path, bool IsContainer);

    public class OpenLocalRepository : Popup
    {
        [Required(ErrorMessage = "Repository folder is required")]
        [CustomValidation(typeof(OpenLocalRepository), nameof(ValidateRepoPath))]
        public string RepoPath
        {
            get => _repoPath;
            set
            {
                if (SetProperty(ref _repoPath, value, true))
                {
                    Candidates = null;
                    SelectedCandidate = null;
                    IsSearchIncomplete = false;
                }
            }
        }

        /// <summary>
        ///     Filled when the chosen folder is not a repository itself: the repositories inside it and the one that contains it.
        /// </summary>
        public List<RepositoryCandidate> Candidates
        {
            get => _candidates;
            private set => SetProperty(ref _candidates, value);
        }

        public RepositoryCandidate SelectedCandidate
        {
            get => _selectedCandidate;
            set => SetProperty(ref _selectedCandidate, value);
        }

        /// <summary>
        ///     The search stopped before the end, so there may be repositories that are not in the list.
        /// </summary>
        public bool IsSearchIncomplete
        {
            get => _isSearchIncomplete;
            private set => SetProperty(ref _isSearchIncomplete, value);
        }

        public List<TargetGroup> Groups
        {
            get;
        }

        public int SelectedGroupIndex
        {
            get => _selectedGroupIndex;
            set => SetProperty(ref _selectedGroupIndex, value);
        }

        public int Bookmark
        {
            get => _bookmark;
            set => SetProperty(ref _bookmark, value);
        }

        public OpenLocalRepository(string pageId, RepositoryNode group, string path = null)
        {
            _pageId = pageId;
            _repoPath = path ?? string.Empty;

            Groups = new List<TargetGroup>();
            Groups.Add(new TargetGroup(string.Empty, App.Translate("Auto"), App.Translate("Based-on Default Clone Dir")));
            Groups.Add(new TargetGroup(string.Empty, App.Translate("No Group"), App.Translate("Uncategorized")));
            CollectGroups(Groups, Preferences.Instance.RepositoryNodes);

            if (group != null)
                _selectedGroupIndex = Math.Max(0, Groups.FindIndex(x => x.Id.Equals(group.Id, StringComparison.Ordinal)));
        }

        public static ValidationResult ValidateRepoPath(string folder, ValidationContext _)
        {
            if (!Directory.Exists(folder))
                return new ValidationResult("Given path can NOT be found");
            return ValidationResult.Success;
        }

        public override async Task<bool> Sure()
        {
            var target = _selectedCandidate?.Path ?? _repoPath;
            if (_selectedCandidate == null && !await new Commands.IsRepositoryRoot(target).GetResultAsync())
            {
                var candidates = await FindCandidatesAsync(target);
                if (candidates == null) // Canceled
                    return false;

                if (candidates.Count > 0)
                {
                    // Never open a repository other than the chosen folder without asking.
                    Candidates = candidates;
                    SelectedCandidate = candidates[0];
                    return false;
                }
            }

            RepositoryNode parent = null;
            if (_selectedGroupIndex == 0) // Auto (Based-on Default Clone Dir)
            {
                var activeWorkspace = Preferences.Instance.GetActiveWorkspace();
                var defaultCloneDir = activeWorkspace?.DefaultCloneDir;
                if (string.IsNullOrEmpty(defaultCloneDir))
                    defaultCloneDir = Preferences.Instance.GitDefaultCloneDir;

                if (!string.IsNullOrEmpty(defaultCloneDir))
                {
                    var normalizedParentFolder = new DirectoryInfo(target).Parent!.FullName.Replace('\\', '/').TrimEnd('/') + "/";
                    var normalizedDefaultCloneDir = defaultCloneDir.Replace('\\', '/').TrimEnd('/') + "/";
                    if (normalizedParentFolder.Length > normalizedDefaultCloneDir.Length &&
                        normalizedParentFolder.StartsWith(normalizedDefaultCloneDir, StringComparison.Ordinal))
                    {
                        var relativePath = normalizedParentFolder.Substring(normalizedDefaultCloneDir.Length);
                        parent = Preferences.Instance.FindOrCreateGroupRecursive(relativePath.TrimEnd('/'));
                    }
                }
            }
            else if (_selectedGroupIndex > 1 && _selectedGroupIndex < Groups.Count) // Existing group
            {
                parent = Preferences.Instance.FindNode(Groups[_selectedGroupIndex].Id);
            }

            var isBare = await new Commands.IsBareRepository(target).GetResultAsync();
            var repoRoot = target;
            if (!isBare)
            {
                var test = await new Commands.QueryRepositoryRootPath(target).GetResultAsync();
                if (test.IsSuccess && !string.IsNullOrWhiteSpace(test.StdOut))
                {
                    repoRoot = test.StdOut.Trim();
                }
                else
                {
                    var launcher = App.GetLauncher();
                    if (Models.SafeDirectories.IsUntrustedRepository(test.StdErr) &&
                        Models.SafeDirectories.TryGetSafeDirectoryValue(target, test.StdErr, out var safeDirectory))
                    {
                        foreach (var page in launcher.Pages)
                        {
                            if (page.Node.Id.Equals(_pageId, StringComparison.Ordinal))
                            {
                                page.Popup = new TrustRepository(page.Node.Id, target, test.StdErr, safeDirectory, parent, true, true, _bookmark);
                                break;
                            }
                        }
                    }
                    else
                    {
                        foreach (var page in launcher.Pages)
                        {
                            if (page.Node.Id.Equals(_pageId, StringComparison.Ordinal))
                            {
                                page.Popup = new Init(page.Node.Id, target, parent, _bookmark, test.StdErr);
                                break;
                            }
                        }
                    }

                    return false;
                }
            }

            var node = Preferences.Instance.FindOrAddNodeByRepositoryPath(repoRoot, parent, true);
            node.Bookmark = _bookmark;
            await node.UpdateStatusAsync(false, null);
            Welcome.Instance.Refresh();
            node.Open();
            return true;
        }

        public override void Terminate()
        {
            _cancellation?.Cancel();
        }

        /// <summary>
        ///     Lists the repositories inside a folder, the closest ones first when there are too many of them. Hidden folders and
        ///     symbolic links are skipped.
        /// </summary>
        /// <returns>The repositories and if every folder was visited</returns>
        public static (List<string> Found, bool IsComplete) FindNestedRepositories(string folder, int maxFolders, CancellationToken token)
        {
            var opts = new EnumerationOptions() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.ReparsePoint };
            var found = new List<string>();
            var pending = new Queue<(DirectoryInfo Dir, int Depth)>();
            pending.Enqueue((new DirectoryInfo(folder), 0));

            var visited = 0;
            while (pending.TryDequeue(out var current))
            {
                try
                {
                    foreach (var sub in current.Dir.EnumerateDirectories("*", opts))
                    {
                        token.ThrowIfCancellationRequested();

                        if (visited++ >= maxFolders || found.Count >= MAX_CANDIDATES)
                            return (found, false);

                        if (sub.Name.Equals("node_modules", StringComparison.Ordinal))
                            continue;

                        var git = Path.Combine(sub.FullName, ".git");
                        if (Directory.Exists(git) || File.Exists(git))
                            found.Add(sub.FullName.Replace('\\', '/'));
                        else if (current.Depth < MAX_DEPTH)
                            pending.Enqueue((sub, current.Depth + 1));
                    }
                }
                catch (IOException)
                {
                    // Folder removed during the search or in an unavailable drive.
                }
            }

            return (found, true);
        }

        private async Task<List<RepositoryCandidate>> FindCandidatesAsync(string folder)
        {
            using var cancellation = new CancellationTokenSource();
            _cancellation = cancellation;
            CanTerminate = true;
            ProgressDescription = App.Text("OpenLocalRepository.Searching", folder);

            var outs = new List<RepositoryCandidate>();
            try
            {
                var (found, isComplete) = await Task.Run(() => FindNestedRepositories(folder, MAX_FOLDERS, cancellation.Token));
                found.Sort(Models.NumericSort.Compare);
                foreach (var path in found)
                    outs.Add(new RepositoryCandidate(path, false));
                IsSearchIncomplete = !isComplete;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            finally
            {
                _cancellation = null;
                CanTerminate = false;
                ProgressDescription = string.Empty;
            }

            var container = await new Commands.QueryRepositoryRootPath(folder).GetResultAsync();
            if (container.IsSuccess && !string.IsNullOrWhiteSpace(container.StdOut))
                outs.Add(new RepositoryCandidate(container.StdOut.Trim(), true));

            return outs;
        }

        private void CollectGroups(List<TargetGroup> outs, List<RepositoryNode> collections, string prefix = null)
        {
            foreach (var node in collections)
            {
                if (!node.IsRepository)
                {
                    var displayName = prefix != null ? $"{prefix}/{node.Name}" : node.Name;
                    outs.Add(new(node.Id, displayName, string.Empty));
                    CollectGroups(outs, node.SubNodes, displayName);
                }
            }
        }

        private const int MAX_CANDIDATES = 50;
        private const int MAX_FOLDERS = 20000;
        private const int MAX_DEPTH = 4;

        private string _pageId = string.Empty;
        private string _repoPath = string.Empty;
        private int _selectedGroupIndex = 0;
        private int _bookmark = 0;
        private List<RepositoryCandidate> _candidates = null;
        private RepositoryCandidate _selectedCandidate = null;
        private bool _isSearchIncomplete = false;
        private CancellationTokenSource _cancellation = null;
    }
}
