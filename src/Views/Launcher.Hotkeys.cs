using System;
using System.Collections.Generic;

using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    /// <summary>
    ///     Keyboard shortcuts that run the commands of the main menu. They are handled before the focused control sees them.
    /// </summary>
    public partial class Launcher
    {
        /// <summary>
        ///     Opens the file status page, ready to type the message of the commit.
        /// </summary>
        public void StartCommit(ViewModels.Repository repo)
        {
            repo.OpenPage(ViewModels.RepositoryPage.FileStatus);
            Dispatcher.UIThread.Post(() => this.FindDescendantOfType<WorkingCopy>()?.FocusCommitMessage(), DispatcherPriority.Background);
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            // Both may move the focus to the menu.
            if (e.Key is Key.LeftAlt or Key.F10)
                RememberEditTarget();

            if (DataContext is not ViewModels.Launcher { CommandPalette: null } vm)
                return;

            var modifiers = e.KeyModifiers;
            if (OperatingSystem.IsMacOS() && modifiers.HasFlag(KeyModifiers.Meta))
                modifiers = (modifiers & ~KeyModifiers.Meta) | KeyModifiers.Control;

            if (!_shortcuts.TryGetValue((modifiers, e.Key), out var cmd))
                return;

            // An open dialog keeps the keyboard for itself.
            if (vm.ActivePage.Popup != null)
                return;

            if (cmd.StartsWith("repo.", StringComparison.Ordinal))
            {
                if (vm.ActivePage.Data is not ViewModels.Repository repo)
                    return;

                if (repo.IsBare && _worktreeCommands.Contains(cmd))
                    return;

                // Shortcuts of the selected files are left to the focused control when there's nothing to act on,
                // such as Ctrl+Delete in a text box.
                if (cmd.StartsWith("repo.file.", StringComparison.Ordinal) && (IsTyping(e) || !IsSelectionEnough(repo, cmd)))
                    return;

                if (!IsAvailable(repo, cmd))
                {
                    e.Handled = true;
                    return;
                }
            }

            e.Handled = true;
            RunMenuCommand(cmd);
        }

        /// <summary>
        ///     Ctrl+Delete erases a word in a text box, it can't remove files there.
        /// </summary>
        private static bool IsTyping(KeyEventArgs e)
        {
            return e.Key == Key.Delete && e.Source is Avalonia.Visual source &&
                (source is Avalonia.Controls.TextBox || source.FindAncestorOfType<AvaloniaEdit.TextEditor>(true) != null);
        }

        private const KeyModifiers CTRL = KeyModifiers.Control;
        private const KeyModifiers CTRL_SHIFT = KeyModifiers.Control | KeyModifiers.Shift;
        private const KeyModifiers ALT_SHIFT = KeyModifiers.Alt | KeyModifiers.Shift;

        private static readonly Dictionary<(KeyModifiers, Key), string> _shortcuts = new()
        {
            { (CTRL, Key.N), "tab.clone" },
            { (CTRL, Key.O), "tab.open" },
            { (CTRL, Key.K), "repo.palette" },

            { (CTRL_SHIFT, Key.C), "repo.commit" },
            { (CTRL_SHIFT, Key.P), "repo.push" },
            { (CTRL_SHIFT, Key.L), "repo.pull" },
            { (CTRL_SHIFT, Key.F), "repo.fetch" },
            { (CTRL_SHIFT, Key.B), "repo.branch" },
            { (CTRL_SHIFT, Key.M), "repo.merge" },
            { (CTRL_SHIFT, Key.T), "repo.tag" },
            { (CTRL_SHIFT, Key.S), "repo.stash" },
            { (CTRL_SHIFT, Key.R), "repo.discard" },
            { (CTRL_SHIFT, Key.U), "repo.checkout" },
            { (CTRL_SHIFT, Key.OemComma), "repo.settings" },
            { (CTRL_SHIFT, Key.O), "repo.file.open" },
            { (CTRL, Key.Delete), "repo.file.remove" },
            { (CTRL_SHIFT, Key.OemPlus), "repo.file.stage" },
            { (CTRL_SHIFT, Key.Add), "repo.file.stage" },
            { (CTRL_SHIFT, Key.OemMinus), "repo.file.unstage" },
            { (CTRL_SHIFT, Key.Subtract), "repo.file.unstage" },

            { (ALT_SHIFT, Key.R), "repo.remotestatus" },
            { (ALT_SHIFT, Key.T), "repo.terminal" },
            { (ALT_SHIFT, Key.F), "repo.gitflow" },
            { (ALT_SHIFT, Key.P), "repo.createpr" },
            { (ALT_SHIFT, Key.C), "repo.file.commit" },
            { (ALT_SHIFT, Key.L), "repo.file.log" },
            { (ALT_SHIFT, Key.B), "repo.file.blame" },
        };
    }
}
