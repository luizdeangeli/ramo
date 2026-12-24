using System;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

using AvaloniaEdit;
using AvaloniaEdit.Editing;

namespace SourceGit.Views
{
    /// <summary>
    ///     The text that had the focus before the main menu was opened, with what was selected in it.
    /// </summary>
    public class MainMenuEditTarget
    {
        public static MainMenuEditTarget From(IInputElement focused)
        {
            return focused switch
            {
                TextBox box => new MainMenuEditTarget(box, box.SelectionStart, box.SelectionEnd, box.IsReadOnly),
                SelectableTextBlock block => new MainMenuEditTarget(block, block.SelectionStart, block.SelectionEnd, true),
                TextArea area => new MainMenuEditTarget(area, 0, area.Selection.Length, area.FindAncestorOfType<TextEditor>() is not { IsReadOnly: false }),
                _ => null,
            };
        }

        public bool CanRun(string cmd)
        {
            if (!_control.IsEffectivelyVisible || !_control.IsEffectivelyEnabled)
                return false;

            var hasSelection = _selectionStart != _selectionEnd;
            return cmd switch
            {
                "edit.cut" => hasSelection && !_isReadOnly && _control is not TextBox { PasswordChar: not default(char) },
                "edit.copy" => hasSelection && _control is not TextBox { PasswordChar: not default(char) },
                "edit.paste" => !_isReadOnly,
                _ => true,
            };
        }

        /// <summary>
        ///     Does the same as the keyboard, because some of the controls have their own way to copy.
        /// </summary>
        public void Run(string cmd)
        {
            _control.Focus();

            if (_control is TextBox box)
            {
                box.SelectionStart = _selectionStart;
                box.SelectionEnd = _selectionEnd;
            }
            else if (_control is SelectableTextBlock block)
            {
                block.SelectionStart = _selectionStart;
                block.SelectionEnd = _selectionEnd;
            }

            _control.RaiseEvent(new KeyEventArgs()
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Source = _control,
                KeyModifiers = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control,
                Key = cmd switch
                {
                    "edit.cut" => Key.X,
                    "edit.copy" => Key.C,
                    "edit.paste" => Key.V,
                    _ => Key.A,
                },
            });
        }

        private MainMenuEditTarget(Control control, int selectionStart, int selectionEnd, bool isReadOnly)
        {
            _control = control;
            _selectionStart = selectionStart;
            _selectionEnd = selectionEnd;
            _isReadOnly = isReadOnly;
        }

        private readonly Control _control;
        private readonly int _selectionStart;
        private readonly int _selectionEnd;
        private readonly bool _isReadOnly;
    }
}
