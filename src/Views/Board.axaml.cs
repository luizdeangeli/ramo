using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class Board : UserControl
    {
        public Board()
        {
            InitializeComponent();
        }

        private void OnRefresh(object sender, RoutedEventArgs e)
        {
            (DataContext as ViewModels.Board)?.Refresh(true);
            e.Handled = true;
        }

        private void OnCardTapped(object sender, TappedEventArgs e)
        {
            if (sender is Control { DataContext: Models.BoardCard card } && DataContext is ViewModels.Board board)
                board.ShowInHistory(card);

            e.Handled = true;
        }

        private void OnCardContextRequested(object sender, ContextRequestedEventArgs e)
        {
            if (sender is not Control { DataContext: Models.BoardCard card } control || DataContext is not ViewModels.Board board)
                return;

            var history = new MenuItem() { Header = App.Text("Board.ShowInHistory") };
            history.Click += (_, ev) =>
            {
                board.ShowInHistory(card);
                ev.Handled = true;
            };

            var checkout = new MenuItem() { Header = App.Text("BranchCM.Checkout", card.Name), IsEnabled = !card.IsCurrent };
            checkout.Click += async (_, ev) =>
            {
                ev.Handled = true;
                await board.CheckoutAsync(card);
            };

            var copy = new MenuItem() { Header = App.Text("BranchCM.CopyName") };
            copy.Click += async (_, ev) =>
            {
                ev.Handled = true;
                await this.CopyTextAsync(card.Name);
            };

            var menu = new ContextMenu();
            if (card.Request != null)
            {
                var browser = new MenuItem() { Header = App.Text("Board.OpenRequest", card.Request.Label) };
                browser.Click += (_, ev) =>
                {
                    board.OpenRequest(card);
                    ev.Handled = true;
                };
                menu.Items.Add(browser);
            }

            menu.Items.Add(history);
            menu.Items.Add(checkout);
            menu.Items.Add(new MenuItem() { Header = "-" });
            menu.Items.Add(copy);
            menu.Open(control);
            e.Handled = true;
        }
    }
}
