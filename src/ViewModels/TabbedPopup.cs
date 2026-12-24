using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;

using Avalonia.Controls;
using Avalonia.Media;

namespace SourceGit.ViewModels
{
    public class PopupTab
    {
        public string Title { get; }
        public Geometry Icon { get; }
        public Popup Content { get; }

        public PopupTab(string title, string icon, Popup content)
        {
            Title = title;
            Icon = Avalonia.Application.Current?.FindResource(icon) as Geometry;
            Content = content;
        }
    }

    /// <summary>
    ///     A dialog with tabs, such as "New Branch | Delete Branches". The confirm button runs the selected one.
    /// </summary>
    public class TabbedPopup : Popup
    {
        public string Title
        {
            get;
        }

        public List<PopupTab> Tabs
        {
            get;
        }

        public PopupTab SelectedTab
        {
            get => _selectedTab;
            set
            {
                // `null` is only written by the TabControl while it's being detached.
                if (value != null && SetProperty(ref _selectedTab, value))
                    OnPropertyChanged(nameof(SureLabel));
            }
        }

        public override string SureLabel => _selectedTab.Content.SureLabel;

        public TabbedPopup(string title, params PopupTab[] tabs)
        {
            Title = title;
            Tabs = [.. tabs];
            _selectedTab = tabs[0];

            foreach (var tab in tabs)
            {
                tab.Content.IsTabContent = true;
                tab.Content.PropertyChanged += OnContentPropertyChanged;
            }
        }

        public static TabbedPopup ForBranch(Repository repo, CreateBranch create)
        {
            return new TabbedPopup(App.Text("BranchDialog"),
                new PopupTab(App.Text("BranchDialog.New"), "Icons.Branch", create),
                new PopupTab(App.Text("BranchDialog.Delete"), "Icons.Clear", new RemoveBranches(repo)));
        }

        public static TabbedPopup ForTag(Repository repo, CreateTag create)
        {
            return new TabbedPopup(App.Text("TagDialog"),
                new PopupTab(App.Text("TagDialog.Add"), "Icons.Tag.Add", create),
                new PopupTab(App.Text("TagDialog.Remove"), "Icons.Clear", new RemoveTag(repo)));
        }

        public static TabbedPopup ForDiscard(Repository repo)
        {
            return new TabbedPopup(App.Text("Discard"),
                new PopupTab(App.Text("DiscardDialog.Files"), "Icons.File", new DiscardFiles(repo)),
                new PopupTab(App.Text("DiscardDialog.All"), "Icons.Reset", new Discard(repo)));
        }

        public override bool Check()
        {
            return _selectedTab.Content.Check();
        }

        public override bool CanStartDirectly()
        {
            return false;
        }

        public override Task<bool> Sure()
        {
            CanTerminate = _selectedTab.Content.CanTerminate;
            ProgressDescription = _selectedTab.Content.ProgressDescription;
            return _selectedTab.Content.Sure();
        }

        public override void Terminate()
        {
            _selectedTab.Content.Terminate();
        }

        public override void Cleanup()
        {
            foreach (var tab in Tabs)
            {
                tab.Content.PropertyChanged -= OnContentPropertyChanged;
                tab.Content.Cleanup();
            }
        }

        private void OnContentPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (sender != _selectedTab.Content)
                return;

            if (e.PropertyName == nameof(ProgressDescription))
                ProgressDescription = _selectedTab.Content.ProgressDescription;
            else if (e.PropertyName == nameof(CanTerminate))
                CanTerminate = _selectedTab.Content.CanTerminate;
            else if (e.PropertyName == nameof(SureLabel))
                OnPropertyChanged(nameof(SureLabel));
        }

        private PopupTab _selectedTab = null;
    }
}
