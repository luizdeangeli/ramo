using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Avalonia.Collections;

namespace SourceGit.Models
{
    public class RepositorySettings
    {
        public string DefaultRemote
        {
            get;
            set;
        } = string.Empty;

        public int PreferredMergeMode
        {
            get;
            set;
        } = 0;

        public string ConventionalTypesOverride
        {
            get;
            set;
        } = string.Empty;

        public bool EnableRecursiveWhenAutoUpdatingSubmodules
        {
            get;
            set;
        } = true;

        public bool AskBeforeAutoUpdatingSubmodules
        {
            get;
            set;
        } = false;

        public string PreferredOpenAIService
        {
            get;
            set;
        } = "---";

        public string PullRequestRulesPath { get; set; } = string.Empty;

        public AvaloniaList<CommitTemplate> CommitTemplates
        {
            get;
            set;
        } = [];

        public AvaloniaList<CustomAction> CustomActions
        {
            get;
            set;
        } = [];

        public static RepositorySettings Get(string gitCommonDir)
        {
            var fileInfo = new FileInfo(Path.Combine(gitCommonDir, "sourcegit.settings"));
            var fullpath = fileInfo.FullName;
            lock (_cache)
            {
                if (_cache.TryGetValue(fullpath, out var setting))
                    return setting;

                if (!File.Exists(fullpath))
                {
                    setting = new();
                }
                else
                {
                    try
                    {
                        using var stream = File.OpenRead(fullpath);
                        setting = JsonSerializer.Deserialize(stream, JsonCodeGen.Default.RepositorySettings) ?? throw new JsonException();
                    }
                    catch
                    {
                        setting = new() { _canSave = SettingsFile.Preserve(fullpath) };
                    }
                }

                // Serialize setting again to make sure there are no unnecessary whitespaces.
                // It must be done before the settings are handed over. Otherwise, a change made right away would look like already saved.
                setting._orgHash = HashContent(JsonSerializer.Serialize(setting, JsonCodeGen.Default.RepositorySettings));

                setting._file = fullpath;
                _cache.Add(fullpath, setting);
                return setting;
            }
        }

        public void Save()
        {
            if (!_canSave)
                return;

            try
            {
                var content = JsonSerializer.Serialize(this, JsonCodeGen.Default.RepositorySettings);
                var hash = HashContent(content);
                if (!hash.Equals(_orgHash, StringComparison.Ordinal))
                {
                    SettingsFile.Write(_file, content);
                    _orgHash = hash;
                }
            }
            catch
            {
                // Ignore save errors
            }
        }

        public CustomAction AddNewCustomAction()
        {
            var act = new CustomAction() { Name = "Unnamed Action" };
            CustomActions.Add(act);
            return act;
        }

        public void RemoveCustomAction(CustomAction act)
        {
            if (act != null)
                CustomActions.Remove(act);
        }

        public void MoveCustomActionUp(CustomAction act)
        {
            var idx = CustomActions.IndexOf(act);
            if (idx > 0)
                CustomActions.Move(idx - 1, idx);
        }

        public void MoveCustomActionDown(CustomAction act)
        {
            var idx = CustomActions.IndexOf(act);
            if (idx < CustomActions.Count - 1)
                CustomActions.Move(idx + 1, idx);
        }

        private static string HashContent(string source)
        {
            var hash = MD5.HashData(Encoding.Default.GetBytes(source));
            return Convert.ToHexStringLower(hash);
        }

        private static readonly Dictionary<string, RepositorySettings> _cache = new();
        private string _file = string.Empty;
        private bool _canSave = true;
        private string _orgHash = string.Empty;
    }
}
