using System;
using System.Linq;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;

namespace SourceGit.Views
{
    /// <summary>
    ///     Names the buttons for screen readers. Without a name, a button that only has an icon, or an icon and a text, is just
    ///     announced as `button`.
    /// </summary>
    public static class AccessibleName
    {
        public static void Register()
        {
            Control.LoadedEvent.AddClassHandler<Button>((button, _) => Apply(button));
        }

        public static void Apply(Button button)
        {
            // The parts of other controls, such as scroll bars, are not used on their own. A simple text is already the name.
            if (button.TemplatedParent != null || button.Content is string || button.IsSet(AutomationProperties.NameProperty))
                return;

            // The number of a badge says nothing by itself.
            var text = button.GetLogicalDescendants().OfType<TextBlock>().FirstOrDefault(x => HasLetter(x.Text) || HasLetter(x.Inlines?.Text));
            if (text != null && HasLetter(text.Text))
                button.Bind(AutomationProperties.NameProperty, text.GetObservable(TextBlock.TextProperty));
            else if (text != null)
                AutomationProperties.SetName(button, text.Inlines!.Text!.Trim());
            else if (ToolTip.GetTip(button) is string)
                button.Bind(AutomationProperties.NameProperty, button.GetObservable(ToolTip.TipProperty, x => x as string));
        }

        private static bool HasLetter(string text)
        {
            return !string.IsNullOrEmpty(text) && text.Any(char.IsLetter);
        }
    }
}
