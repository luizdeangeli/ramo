using System;
using System.Collections.Generic;
using System.IO;

namespace SourceGit.Models
{
    public enum PanelAction { Preferences, Locate, Open }

    public class PanelDiagnosis
    {
        public PanelAction Action { get; }
        public string Report { get; }

        // Reports are copied to the clipboard. Use only fixed messages and counters,
        // never paths, ref names, addresses or stderr.
        public PanelDiagnosis(bool gitConfigured, bool accessible, RepositoryStatus status, bool fetchFailed, bool authentication)
        {
            if (!gitConfigured)
            {
                Action = PanelAction.Preferences;
                Report = App.Text("Panel.GitMissing");
                return;
            }
            if (!accessible || status == null)
            {
                Action = PanelAction.Locate;
                Report = App.Text(accessible ? "Panel.Invalid" : "Panel.Missing");
                return;
            }

            Action = PanelAction.Open;
            var lines = new List<string>();
            if (status.IsBare)
                lines.Add(App.Text("Panel.Bare"));
            else
            {
                lines.Add(App.Text("Panel.Counts", status.LocalChanges, status.Conflicts));
                if (status.Operation != null)
                    lines.Add(App.Text("Panel.Pending", status.Operation));
                if (status.IsDetached)
                    lines.Add(App.Text("Panel.Detached"));
                else if (string.IsNullOrEmpty(status.Upstream))
                    lines.Add(App.Text("Panel.Untracked"));
                else if (!status.HasTrackingCounts)
                    lines.Add(App.Text("Panel.Removed"));
                else
                    lines.Add(App.Text("Panel.Distance", status.Ahead, status.Behind));
            }

            if (fetchFailed)
                lines.Add(App.Text(authentication ? "Panel.Authentication" : "Panel.Unreachable"));

            Report = string.Join("\n\n", lines);
        }

        public static bool NeedsAuthentication(string error)
        {
            return error.Contains("Authentication failed", StringComparison.OrdinalIgnoreCase) ||
                error.Contains("could not read Username", StringComparison.OrdinalIgnoreCase) ||
                error.Contains("could not read Password", StringComparison.OrdinalIgnoreCase) ||
                error.Contains("Permission denied (publickey", StringComparison.OrdinalIgnoreCase) ||
                error.Contains("terminal prompts disabled", StringComparison.OrdinalIgnoreCase);
        }

        public static string PendingOperation(string gitDir)
        {
            if (string.IsNullOrEmpty(gitDir))
                return null;

            if (Directory.Exists(Path.Combine(gitDir, "rebase-merge")))
                return "rebase";
            if (Directory.Exists(Path.Combine(gitDir, "rebase-apply")))
                return "rebase / am";
            if (File.Exists(Path.Combine(gitDir, "MERGE_HEAD")))
                return "merge";
            if (File.Exists(Path.Combine(gitDir, "CHERRY_PICK_HEAD")))
                return "cherry-pick";
            if (File.Exists(Path.Combine(gitDir, "REVERT_HEAD")))
                return "revert";
            return null;
        }
    }
}
