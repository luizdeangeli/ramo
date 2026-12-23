using System;
using System.Threading.Tasks;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    public partial class JumpToRevisionBox : UserControl
    {
        public JumpToRevisionBox()
        {
            InitializeComponent();
            TxtRevision.AddHandler(KeyDownEvent, OnTextBoxPreviewKeyDown, RoutingStrategies.Tunnel);
        }

        protected override void OnDataContextChanged(EventArgs e)
        {
            base.OnDataContextChanged(e);
            SetText(string.Empty);
        }

        private async void OnTextBoxPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyModifiers != KeyModifiers.None)
                return;

            var count = SuggestionsPopup.IsOpen ? SuggestionsList.ItemCount : 0;
            switch (e.Key)
            {
                case Key.Enter:
                    e.Handled = true;
                    if (count > 0 && SuggestionsList.SelectedItem is ViewModels.HistoriesJumpTarget target)
                        Accept(target);
                    else
                        await JumpAsync(TxtRevision.Text);
                    break;
                case Key.Down:
                    e.Handled = true;
                    if (count > 0)
                        SelectSuggestion((SuggestionsList.SelectedIndex + 1) % count);
                    else
                        RefreshSuggestions();
                    break;
                case Key.Up:
                    e.Handled = true;
                    if (count > 0)
                        SelectSuggestion(SuggestionsList.SelectedIndex <= 0 ? count - 1 : SuggestionsList.SelectedIndex - 1);
                    break;
                case Key.Escape when SuggestionsPopup.IsOpen:
                    e.Handled = true;
                    SuggestionsPopup.IsOpen = false;
                    break;
            }
        }

        private void OnTextChanged(object sender, TextChangedEventArgs e)
        {
            // This event is raised asynchronously, so check whether the text was changed by us.
            if (TxtRevision.IsFocused && !string.Equals(TxtRevision.Text, _acceptedText, StringComparison.Ordinal))
                RefreshSuggestions();
        }

        private void OnTextBoxGotFocus(object sender, GotFocusEventArgs e)
        {
            TxtRevision.SelectAll();
        }

        private void OnTextBoxLostFocus(object sender, RoutedEventArgs e)
        {
            SuggestionsPopup.IsOpen = false;
        }

        private void OnSuggestionTapped(object sender, TappedEventArgs e)
        {
            e.Handled = true;

            if (sender is Control { DataContext: ViewModels.HistoriesJumpTarget target })
                Accept(target);
        }

        private void RefreshSuggestions()
        {
            _acceptedText = null;

            if (DataContext is not ViewModels.Histories vm)
                return;

            var suggestions = vm.FindJumpTargets(TxtRevision.Text?.Trim() ?? string.Empty, 100);
            SuggestionsList.ItemsSource = suggestions;
            SuggestionsPopup.IsOpen = suggestions.Count > 0;
        }

        private void SelectSuggestion(int index)
        {
            SuggestionsList.SelectedIndex = index;
            SuggestionsList.ScrollIntoView(index);
        }

        private void SetText(string text)
        {
            _acceptedText = text;
            TxtRevision.Text = text;
            TxtRevision.CaretIndex = text.Length;
            SuggestionsPopup.IsOpen = false;
        }

        private void Accept(ViewModels.HistoriesJumpTarget target)
        {
            SetText(target.Name);

            if (DataContext is ViewModels.Histories vm)
            {
                vm.NavigateTo(target.SHA);
                this.FindAncestorOfType<Histories>()?.FocusCommitList();
            }
        }

        private async Task JumpAsync(string text)
        {
            text = text?.Trim() ?? string.Empty;
            SuggestionsPopup.IsOpen = false;

            if (text.Length == 0 || DataContext is not ViewModels.Histories vm)
                return;

            if (await vm.JumpToAsync(text))
                this.FindAncestorOfType<Histories>()?.FocusCommitList();
        }

        private string _acceptedText = string.Empty;
    }
}
