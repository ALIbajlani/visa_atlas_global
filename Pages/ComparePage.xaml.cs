using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using VisaAtlas.Models;
using VisaAtlas.Services;

namespace VisaAtlas.Pages;

public sealed partial class ComparePage : Page
{
    public ComparePage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var origins = await AppServices.Filter.GetOriginCountriesAsync();
        var dests = await AppServices.Filter.GetDestCountriesAsync();
        OriginCombo.ItemsSource = origins;
        DestACombo.ItemsSource = dests;
        DestBCombo.ItemsSource = dests;
        CategoryCombo.ItemsSource = Enum.GetNames<VisaCategory>();
        if (origins.Count > 0) OriginCombo.SelectedIndex = 0;
        if (dests.Count > 0) DestACombo.SelectedIndex = 0;
        if (dests.Count > 1) DestBCombo.SelectedIndex = 1;
        CategoryCombo.SelectedIndex = 0;
    }

    private async void OnCompare_Click(object sender, RoutedEventArgs e)
    {
        if (OriginCombo.SelectedItem is not string origin) return;
        if (DestACombo.SelectedItem is not string destA) return;
        if (DestBCombo.SelectedItem is not string destB) return;
        if (CategoryCombo.SelectedItem is not string catName) return;
        var category = Enum.Parse<VisaCategory>(catName);

        var rulesA = await AppServices.Filter.QueryAsync(new VisaFilter
        { OriginCountry = origin, DestCountry = destA, Category = category });
        var rulesB = await AppServices.Filter.QueryAsync(new VisaFilter
        { OriginCountry = origin, DestCountry = destB, Category = category });

        Render(PanelA, destA, rulesA.FirstOrDefault());
        Render(PanelB, destB, rulesB.FirstOrDefault());
    }

    private static void Render(StackPanel panel, string dest, VisaRule? rule)
    {
        panel.Children.Clear();
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        FlagUi.AppendTo(head, dest, 28, 18);
        head.Children.Add(new TextBlock
        {
            Text = dest,
            Style = (Style)Application.Current.Resources["SubtitleTextBlockStyle"]
        });
        panel.Children.Add(head);

        if (rule == null)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "No rule on file for this combination.",
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
            });
            return;
        }

        var headerBrush = rule.IsProhibited
            ? new SolidColorBrush(Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B))
            : (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"];

        panel.Children.Add(new TextBlock
        {
            Text = rule.RequirementDisplay,
            Style = (Style)Application.Current.Resources["TitleTextBlockStyle"],
            Foreground = headerBrush
        });

        Add(panel, "Max Duration", $"{rule.MaxDuration} days");
        Add(panel, "Entry Type", rule.EntryType.ToString());
        Add(panel, "Sponsor", rule.SponsorType.ToString());
        Add(panel, "Cost", rule.Cost == 0m ? "Free" : $"${rule.Cost:0.00}");
        Add(panel, "Pay at airport", rule.PayAtAirport ? "Yes — bring cash/card" : "No");
        Add(panel, "Processing Time", rule.ProcessingTime);
        Add(panel, "Cancellation Required", rule.CancellationReq ? "Yes" : "No");
        if (!string.IsNullOrWhiteSpace(rule.Notes))
            Add(panel, "Notes", rule.Notes);
    }

    private static void Add(StackPanel panel, string label, string value)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var l = new TextBlock { Text = label, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        var v = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(l, 0);
        Grid.SetColumn(v, 1);
        grid.Children.Add(l);
        grid.Children.Add(v);
        panel.Children.Add(grid);
    }
}
