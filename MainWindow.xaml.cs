using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using VisaAtlas.Pages;

namespace VisaAtlas;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        try
        {
            AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        }
        catch { }

        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "visa.ico");
            if (File.Exists(iconPath))
                AppWindow.SetIcon(iconPath);
        }
        catch { }

        try
        {
            AppWindow.Resize(new Windows.Graphics.SizeInt32(1320, 1000));
        }
        catch { }

        NavFrame.Navigate(typeof(HomePage));

        // Tag matches sidebar NavigationViewItem.Tag. "search" and "saved"
        // entries were removed from the sidebar so their accelerators are
        // dropped here too — search is embedded in Home now.
        AddNavAccelerator(VirtualKey.Number1, "home");
        AddNavAccelerator(VirtualKey.Number3, "map");
        AddNavAccelerator(VirtualKey.Number4, "compare");
        AddNavAccelerator(VirtualKey.Number5, "profile");
        AddNavAccelerator(VirtualKey.Number6, "people");
        AddNavAccelerator(VirtualKey.Number7, "timeline");
        AddNavAccelerator(VirtualKey.Number9, "features");
        AddNavAccelerator(VirtualKey.Number0, "assistant");
    }

    private void AddNavAccelerator(VirtualKey key, string tag)
    {
        var accel = new KeyboardAccelerator { Key = key, Modifiers = VirtualKeyModifiers.Control };
        accel.Invoked += (_, args) =>
        {
            args.Handled = true;
            foreach (var item in NavView.MenuItems)
            {
                if (item is NavigationViewItem nvi && (string?)nvi.Tag == tag)
                {
                    NavView.SelectedItem = nvi;
                    return;
                }
            }
        };
        if (Content is FrameworkElement fe) fe.KeyboardAccelerators.Add(accel);
    }

    private void TitleBar_PaneToggleRequested(TitleBar sender, object args)
    {
        NavView.IsPaneOpen = !NavView.IsPaneOpen;
    }

    private void TitleBar_BackRequested(TitleBar sender, object args)
    {
        if (NavFrame.CanGoBack) NavFrame.GoBack();
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.IsSettingsSelected)
        {
            NavFrame.Navigate(typeof(SettingsPage));
        }
        else if (args.SelectedItem is NavigationViewItem item)
        {
            switch (item.Tag)
            {
                case "home":
                    NavFrame.Navigate(typeof(HomePage));
                    break;
                case "search":
                    NavFrame.Navigate(typeof(SearchPage));
                    break;
                case "map":
                    NavFrame.Navigate(typeof(MapPage));
                    break;
                case "compare":
                    NavFrame.Navigate(typeof(ComparePage));
                    break;
                case "profile":
                    NavFrame.Navigate(typeof(CountryProfilePage));
                    break;
                case "people":
                    NavFrame.Navigate(typeof(PeoplePage));
                    break;
                case "timeline":
                    NavFrame.Navigate(typeof(TimelinePage));
                    break;
                case "features":
                    NavFrame.Navigate(typeof(AppFeaturesPage));
                    break;
                case "assistant":
                    NavFrame.Navigate(typeof(AssistantPage));
                    break;
                case "settings":
                    NavFrame.Navigate(typeof(SettingsPage));
                    break;
            }
        }
    }
}
