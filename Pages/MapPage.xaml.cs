using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using VisaAtlas.Models;
using VisaAtlas.Services;

namespace VisaAtlas.Pages;

public sealed partial class MapPage : Page
{
    public MapPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    public class CountryTile
    {
        public string DestCountry { get; set; } = string.Empty;
        public string FlagPath => CountryFlags.ImagePath(DestCountry);
        public string RequirementDisplay { get; set; } = string.Empty;
        public string DurationDisplay { get; set; } = string.Empty;
        public Brush TileBrush { get; set; } = new SolidColorBrush(Colors.Gray);
        public Brush TextBrush { get; set; } = new SolidColorBrush(Colors.White);
        public Requirement Requirement { get; set; }
    }

    public class RegionGroup
    {
        public string RegionTitle { get; set; } = string.Empty;
        public List<CountryTile> Tiles { get; set; } = new();
    }

    private List<CountryTile> _allTiles = new();
    private string _activeRegion = "All";

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var origins = await AppServices.Filter.GetOriginCountriesAsync();
        OriginCombo.ItemsSource = origins;
        var defaultOrigin = AppSettings.Get("DefaultOrigin");
        OriginCombo.SelectedItem = !string.IsNullOrEmpty(defaultOrigin) && origins.Contains(defaultOrigin)
            ? defaultOrigin
            : origins.FirstOrDefault();

        CategoryCombo.ItemsSource = Enum.GetNames<VisaCategory>();
        CategoryCombo.SelectedIndex = 0;

        BuildRegionChips();
        await Refresh();
    }

    private void BuildRegionChips()
    {
        var items = new List<string> { "All" };
        items.AddRange(CountryRegions.All);
        var navy = new SolidColorBrush(Color.FromArgb(0xFF, 0x00, 0x30, 0x49));
        var sage = new SolidColorBrush(Color.FromArgb(0xFF, 0xE2, 0xE8, 0xCE));
        var ink = new SolidColorBrush(Color.FromArgb(0xFF, 0x26, 0x26, 0x26));
        var white = new SolidColorBrush(Colors.White);
        var buttons = items.Select(name =>
        {
            bool active = name == _activeRegion;
            var btn = new Button
            {
                Content = name,
                Tag = name,
                Background = active ? navy : sage,
                Foreground = active ? white : ink,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(20),
                Padding = new Thickness(14, 6, 14, 6),
                MinHeight = 0,
                FontWeight = active ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal
            };
            btn.Click += async (_, _) =>
            {
                _activeRegion = name;
                BuildRegionChips();
                await Render();
            };
            return btn;
        }).ToList();
        RegionChips.ItemsSource = buttons;
    }

    private async void OnRefresh_Click(object sender, RoutedEventArgs e) => await Refresh();

    private async Task Refresh()
    {
        if (OriginCombo.SelectedItem is not string origin) return;
        if (CategoryCombo.SelectedItem is not string catName) return;
        var category = Enum.Parse<VisaCategory>(catName);

        var rules = await AppServices.Filter.QueryAsync(new VisaFilter
        {
            OriginCountry = origin,
            Category = category
        });

        _allTiles = rules.Select(r => new CountryTile
        {
            DestCountry = r.DestCountry,
            RequirementDisplay = r.RequirementDisplay,
            DurationDisplay = r.MaxDuration > 0 ? $"Up to {r.MaxDuration} days" : "—",
            TileBrush = BrushFor(r.Requirement),
            TextBrush = TextBrushFor(r.Requirement),
            Requirement = r.Requirement
        }).ToList();

        await Render();
    }

    private Task Render()
    {
        var filtered = _activeRegion == "All"
            ? _allTiles
            : _allTiles.Where(t => CountryRegions.For(t.DestCountry) == _activeRegion).ToList();

        var groups = filtered
            .GroupBy(t => CountryRegions.For(t.DestCountry))
            .OrderBy(g => g.Key)
            .Select(g => new RegionGroup
            {
                RegionTitle = $"{g.Key}  ·  {g.Count()} destinations",
                Tiles = g.OrderBy(t => (int)t.Requirement).ThenBy(t => t.DestCountry).ToList()
            })
            .ToList();

        RegionRepeater.ItemsSource = groups;
        return Task.CompletedTask;
    }

    public static SolidColorBrush BrushFor(Requirement req) => req switch
    {
        Requirement.Exempt => new SolidColorBrush(Color.FromArgb(0xFF, 0xAC, 0xBF, 0xA4)),
        Requirement.OnArrival => new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0x9A, 0x86)),
        Requirement.EVisa => new SolidColorBrush(Color.FromArgb(0xFF, 0xF7, 0x7F, 0x00)),
        Requirement.Required => new SolidColorBrush(Color.FromArgb(0xFF, 0x60, 0xB5, 0xFF)),
        Requirement.Prohibited => new SolidColorBrush(Color.FromArgb(0xFF, 0xD6, 0x28, 0x28)),
        _ => new SolidColorBrush(Color.FromArgb(0xFF, 0xAC, 0xBF, 0xA4))
    };

    public static SolidColorBrush TextBrushFor(Requirement req) => req switch
    {
        // Light tile backgrounds → dark ink for AA contrast.
        Requirement.Exempt => new SolidColorBrush(Color.FromArgb(0xFF, 0x26, 0x26, 0x26)),
        Requirement.OnArrival => new SolidColorBrush(Color.FromArgb(0xFF, 0x26, 0x26, 0x26)),
        Requirement.Required => new SolidColorBrush(Color.FromArgb(0xFF, 0x26, 0x26, 0x26)),
        // Saturated / dark backgrounds → white.
        _ => new SolidColorBrush(Colors.White)
    };
}
