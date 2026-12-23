using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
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

        private static async Task<List<RepositoryCandidate>> FindCandidatesAsync(string folder)
        {
            var outs = await Task.Run(() =>
            {
                var found = new List<RepositoryCandidate>();
                FindNestedRepositories(new DirectoryInfo(folder), found, 0);
                found.Sort((l, r) => Models.NumericSort.Compare(l.Path, r.Path));
                return found;
            });

            var container = await new Commands.QueryRepositoryRootPath(folder).GetResultAsync();
            if (container.IsSuccess && !string.IsNullOrWhiteSpace(container.StdOut))
                outs.Add(new RepositoryCandidate(container.StdOut.Trim(), true));

            return outs;
        }

        private static void FindNestedRepositories(DirectoryInfo dir, List<RepositoryCandidate> outs, int depth)
        {
            // Hidden folders and symbolic links are skipped.
            var opts = new EnumerationOptions() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.ReparsePoint };
            foreach (var sub in dir.EnumerateDirectories("*", opts))
            {
                if (outs.Count >= 50)
                    return;

                if (sub.Name.Equals("node_modules", StringComparison.Ordinal))
                    continue;

                var git = Path.Combine(sub.FullName, ".git");
                if (Directory.Exists(git) || File.Exists(git))
                    outs.Add(new RepositoryCandidate(sub.FullName.Replace('\\', '/'), false));
                else if (depth < 4)
                    FindNestedRepositories(sub, outs, depth + 1);
            }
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

        private string _pageId = string.Empty;
        private string _repoPath = string.Empty;
        private int _selectedGroupIndex = 0;
        private int _bookmark = 0;
        private List<RepositoryCandidate> _candidates = null;
        private RepositoryCandidate _selectedCandidate = null;
    }
}
