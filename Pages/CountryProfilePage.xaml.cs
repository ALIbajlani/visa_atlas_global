using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.UI;
using VisaAtlas.Models;
using VisaAtlas.Services;

namespace VisaAtlas.Pages;

public sealed partial class CountryProfilePage : Page
{
    private List<string> _countries = new();

    public CountryProfilePage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var origins = await AppServices.Filter.GetOriginCountriesAsync();
        var dests = await AppServices.Filter.GetDestCountriesAsync();
        _countries = origins.Concat(dests).Distinct().OrderBy(c => c).ToList();

        // Default to user's saved passport, or fall back to a sensible suggestion.
        var def = AppSettings.Get("DefaultOrigin");
        if (!string.IsNullOrEmpty(def) && _countries.Contains(def))
        {
            CountryBox.Text = def;
            await Generate(def);
        }
    }

    // -- AutoSuggest plumbing --

    private void CountryBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
        var q = sender.Text ?? string.Empty;
        sender.ItemsSource = string.IsNullOrWhiteSpace(q)
            ? _countries.Take(20).ToList()
            : _countries.Where(c => c.Contains(q, StringComparison.OrdinalIgnoreCase))
                        .OrderBy(c => c.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                        .ThenBy(c => c)
                        .Take(20).ToList();
    }

    private async void CountryBox_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        if (args.SelectedItem is string s)
        {
            sender.Text = s;
            await Generate(s);
        }
    }

    private async void CountryBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var s = sender.Text?.Trim();
        if (string.IsNullOrEmpty(s)) return;
        var match = _countries.FirstOrDefault(c => string.Equals(c, s, StringComparison.OrdinalIgnoreCase));
        if (match != null) await Generate(match);
        else ShowStatus(InfoBarSeverity.Warning, "Not found", $"No data for '{s}'.");
    }

    private async void OnGenerate_Click(object sender, RoutedEventArgs e)
    {
        var s = CountryBox.Text?.Trim();
        if (string.IsNullOrEmpty(s)) return;
        var match = _countries.FirstOrDefault(c => string.Equals(c, s, StringComparison.OrdinalIgnoreCase));
        if (match != null) await Generate(match);
        else ShowStatus(InfoBarSeverity.Warning, "Not found", $"No data for '{s}'.");
    }

    private async void OnQuick_Iraq(object sender, RoutedEventArgs e) { CountryBox.Text = "Iraq"; await Generate("Iraq"); }
    private async void OnQuick_UAE(object sender, RoutedEventArgs e) { CountryBox.Text = "United Arab Emirates"; await Generate("United Arab Emirates"); }
    private async void OnQuick_USA(object sender, RoutedEventArgs e) { CountryBox.Text = "United States"; await Generate("United States"); }
    private async void OnQuick_UK(object sender, RoutedEventArgs e) { CountryBox.Text = "United Kingdom"; await Generate("United Kingdom"); }
    private async void OnQuick_EU(object sender, RoutedEventArgs e) { CountryBox.Text = "European Union"; await Generate("European Union"); }

    // -- Profile rendering --

    private async Task Generate(string country)
    {
        ProfilePanel.Children.Clear();
        ProfilePanel.Children.Add(new ProgressRing { IsActive = true, Width = 32, Height = 32 });

        CountryProfile profile;
        try
        {
            profile = await AppServices.Briefings.BuildAsync(country);
        }
        catch (Exception ex)
        {
            ProfilePanel.Children.Clear();
            ProfilePanel.Children.Add(new TextBlock { Text = "Could not generate profile: " + ex.Message });
            return;
        }

        ProfilePanel.Children.Clear();
        ProfilePanel.Children.Add(BuildHeaderCard(profile));

        // Iraq and United Arab Emirates have hand-curated briefings. Every other
        // country renders a polite empty state instead of misleading partial
        // info drawn from generic seed data.
        bool isCurated = string.Equals(profile.Country, "Iraq", StringComparison.OrdinalIgnoreCase)
                      || string.Equals(profile.Country, "United Arab Emirates", StringComparison.OrdinalIgnoreCase);
        if (!isCurated)
        {
            ProfilePanel.Children.Add(BuildEmptyCountryNotice(profile.Country));
            return;
        }

        ProfilePanel.Children.Add(BuildActionRow(profile));
        ProfilePanel.Children.Add(BuildStatsCard("As a passport — visiting other countries", profile.OutTotal,
            profile.OutVisaFree, profile.OutOnArrival, profile.OutEVisa, profile.OutRequired, profile.OutProhibited));
        ProfilePanel.Children.Add(BuildStatsCard("As a destination — incoming travelers", profile.InTotal,
            profile.InVisaFree, profile.InOnArrival, profile.InEVisa, profile.InRequired, profile.InProhibited));

        var lists = new Grid { ColumnSpacing = 16 };
        lists.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        lists.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var leftCard = BuildTopList("Top destinations open to this passport",
            profile.TopVisaFreeDestinations.Select(r => (r.DestCountry, r.RequirementDisplay,
                r.MaxDuration > 0 ? $"{r.MaxDuration} days" : "—")).ToList());
        var rightCard = BuildTopList("Top passports allowed in visa-free",
            profile.TopVisaFreeOrigins.Select(r => (r.OriginCountry, r.RequirementDisplay,
                r.MaxDuration > 0 ? $"{r.MaxDuration} days" : "—")).ToList());
        Grid.SetColumn(leftCard, 0); Grid.SetColumn(rightCard, 1);
        lists.Children.Add(leftCard); lists.Children.Add(rightCard);
        ProfilePanel.Children.Add(lists);

        ProfilePanel.Children.Add(BuildVisaTypesCard(profile));

        if (profile.TransitWarnings.Count > 0)
            ProfilePanel.Children.Add(BuildTransitWarnings(profile.TransitWarnings));

        if (!string.IsNullOrWhiteSpace(profile.CuratedNotes))
            ProfilePanel.Children.Add(BuildBriefingCard(profile));
        else
            ProfilePanel.Children.Add(BuildAutoBriefing(profile));
    }

    /// <summary>
    /// Friendly empty-state card shown when a country other than Iraq is
    /// selected — this build ships curated briefings for Iraq and the UAE only.
    /// </summary>
    private FrameworkElement BuildEmptyCountryNotice(string country)
    {
        var border = NewCard();
        var sp = new StackPanel { Padding = new Thickness(24), Spacing = 12, HorizontalAlignment = HorizontalAlignment.Stretch };

        sp.Children.Add(new FontIcon
        {
            Glyph = "",  // Info / lightbulb
            FontSize = 36,
            Foreground = new SolidColorBrush(ColorFromHex("#D4AF37")),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 4)
        });
        sp.Children.Add(new TextBlock
        {
            Text = $"No curated visa data for {country} yet",
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 20,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        sp.Children.Add(new TextBlock
        {
            Text = "Curated briefings are available for Iraq and the United Arab Emirates. "
                 + "More countries will be added as their visa rules are verified. "
                 + "Type \"Iraq\" in the search above to see a full briefing — "
                 + "three duration buckets and five route cards.",
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            MaxWidth = 540,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 4)
        });

        border.Child = sp;
        return border;
    }

    private FrameworkElement BuildVisaTypesCard(CountryProfile p)
    {
        var border = NewCard();
        var sp = new StackPanel { Padding = new Thickness(20), Spacing = 10 };
        sp.Children.Add(BuildAccentTitle("Visa types on file", "#F77F00"));
        sp.Children.Add(new TextBlock
        {
            Text = "Each category with dedicated rules for this country, with rule counts as passport (outbound) and as destination (inbound). Click a category to see every rule in that visa type.",
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            FontSize = 12, TextWrapping = TextWrapping.Wrap
        });

        int CountFor(VisaCategory c)
        {
            int sum = 0;
            if (p.OutboundByCategory.TryGetValue(c, out var oo)) sum += oo.Count;
            if (p.InboundByCategory.TryGetValue(c, out var ii)) sum += ii.Count;
            return sum;
        }
        var allCats = p.OutboundByCategory.Keys
            .Concat(p.InboundByCategory.Keys)
            .Distinct()
            .OrderByDescending(CountFor)
            .ThenBy(c => c.ToString())
            .ToList();

        if (allCats.Count == 0)
        {
            sp.Children.Add(new TextBlock
            {
                Text = "No visa rules on file for this country yet.",
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
            });
            border.Child = sp;
            return border;
        }

        // Manual 2-column grid: each tile is a clickable Button.
        const int cols = 2;
        var rows = (int)Math.Ceiling(allCats.Count / (double)cols);
        var catGrid = new Grid { ColumnSpacing = 10, RowSpacing = 10 };
        for (int c = 0; c < cols; c++)
            catGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int r = 0; r < rows; r++)
            catGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (int idx = 0; idx < allCats.Count; idx++)
        {
            var cat = allCats[idx];
            var outRules = p.OutboundByCategory.TryGetValue(cat, out var o) ? o : new List<VisaRule>();
            var inRules = p.InboundByCategory.TryGetValue(cat, out var iL) ? iL : new List<VisaRule>();
            var tile = BuildCategoryTile(p.Country, cat, outRules, inRules);
            Grid.SetRow(tile, idx / cols);
            Grid.SetColumn(tile, idx % cols);
            catGrid.Children.Add(tile);
        }
        sp.Children.Add(catGrid);

        border.Child = sp;
        return border;
    }

    private FrameworkElement BuildCategoryTile(string country, VisaCategory cat,
        List<VisaRule> outRules, List<VisaRule> inRules)
    {
        var accent = CategoryAccentColor(cat);
        var btn = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(10),
            Background = (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"],
            BorderBrush = new SolidColorBrush(accent) { Opacity = 0.4 },
            BorderThickness = new Thickness(1)
        };
        btn.Click += async (_, _) => await ShowCategoryDetailDialog(country, cat, outRules, inRules);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Top accent strip with category name in white on the accent color
        var head = new Border
        {
            Background = new SolidColorBrush(accent),
            CornerRadius = new CornerRadius(10, 10, 0, 0),
            Padding = new Thickness(14, 8, 14, 8)
        };
        head.Child = new TextBlock
        {
            Text = HumanCategoryName(cat).ToUpperInvariant(),
            Foreground = new SolidColorBrush(Colors.White),
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            FontSize = 12,
            CharacterSpacing = 60
        };
        Grid.SetRow(head, 0);
        root.Children.Add(head);

        // Body — counts as colored pills + pathway tagline
        var body = new StackPanel { Padding = new Thickness(14, 10, 14, 10), Spacing = 8 };

        var pillRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        pillRow.Children.Add(BuildCountPill("Passport", outRules.Count, "#003049"));
        pillRow.Children.Add(BuildCountPill("Destination", inRules.Count, "#F77F00"));
        body.Children.Add(pillRow);

        var pw = PathwayService.FromCategory(cat);
        if (pw != null)
        {
            body.Children.Add(new TextBlock
            {
                Text = pw.Tagline,
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                FontSize = 11,
                FontStyle = Windows.UI.Text.FontStyle.Italic,
                TextWrapping = TextWrapping.Wrap,
                MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        btn.Content = root;
        return btn;
    }

    private static FrameworkElement BuildCountPill(string label, int count, string hex)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var dot = new Border
        {
            Width = 22, Height = 22,
            CornerRadius = new CornerRadius(11),
            Background = new SolidColorBrush(ColorFromHex(hex)),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = count.ToString(),
                Foreground = new SolidColorBrush(Colors.White),
                FontSize = 11,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center
            }
        };
        sp.Children.Add(dot);
        sp.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            VerticalAlignment = VerticalAlignment.Center
        });
        return sp;
    }

    /// <summary>Builds a left-accent-bar + bold title row for card headers.</summary>
    private static FrameworkElement BuildAccentTitle(string title, string accentHex, string? titleHex = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        row.Children.Add(new Border
        {
            Width = 4, Height = 26,
            Background = new SolidColorBrush(ColorFromHex(accentHex)),
            CornerRadius = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Center
        });
        var text = new TextBlock
        {
            Text = title,
            FontSize = 20,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (!string.IsNullOrEmpty(titleHex))
            text.Foreground = new SolidColorBrush(ColorFromHex(titleHex));
        // Otherwise inherit theme default — readable on both Light and Dark.
        row.Children.Add(text);
        return row;
    }

    /// <summary>Picks an accent color per visa category.</summary>
    private static Color CategoryAccentColor(VisaCategory c) => c switch
    {
        VisaCategory.Tourist => ColorFromHex("#3B7AD9"),
        VisaCategory.Business => ColorFromHex("#003049"),
        VisaCategory.Work => ColorFromHex("#9F6BD4"),
        VisaCategory.Student => ColorFromHex("#1B873B"),
        VisaCategory.Residency => ColorFromHex("#52525B"),
        VisaCategory.Family => ColorFromHex("#D62828"),
        VisaCategory.Investor => ColorFromHex("#F77F00"),
        VisaCategory.Pilgrimage => ColorFromHex("#9F6BD4"),
        VisaCategory.Medical => ColorFromHex("#1B873B"),
        VisaCategory.Diplomatic => ColorFromHex("#003049"),
        VisaCategory.Transit => ColorFromHex("#3B7AD9"),
        VisaCategory.DigitalNomad => ColorFromHex("#F77F00"),
        VisaCategory.HighSkilled => ColorFromHex("#9F6BD4"),
        VisaCategory.Refugee => ColorFromHex("#D62828"),
        _ => ColorFromHex("#52525B")
    };

    private async Task ShowCategoryDetailDialog(string country, VisaCategory cat,
        List<VisaRule> outRules, List<VisaRule> inRules)
    {
        var dialog = new ContentDialog
        {
            Title = $"{country} — {HumanCategoryName(cat)} visa rules",
            CloseButtonText = "Close",
            XamlRoot = this.XamlRoot,
            DefaultButton = ContentDialogButton.Close
        };

        var root = new StackPanel { Spacing = 14, MinWidth = 540 };

        var pw = PathwayService.FromCategory(cat);
        if (pw != null)
        {
            root.Children.Add(new TextBlock
            {
                Text = pw.Hint,
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                TextWrapping = TextWrapping.Wrap
            });
        }

        if (outRules.Count > 0)
        {
            root.Children.Add(new TextBlock
            {
                Text = $"As {country} passport — {outRules.Count} destination(s)",
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            });
            foreach (var r in outRules.OrderBy(x => x.DestCountry))
                root.Children.Add(BuildRuleRow(r, isOutbound: true));
        }
        if (inRules.Count > 0)
        {
            root.Children.Add(new TextBlock
            {
                Text = $"Visiting {country} — {inRules.Count} origin(s)",
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Margin = new Thickness(0, 8, 0, 0)
            });
            foreach (var r in inRules.OrderBy(x => x.OriginCountry))
                root.Children.Add(BuildRuleRow(r, isOutbound: false));
        }

        dialog.Content = new ScrollViewer { Content = root, MaxHeight = 600 };
        await dialog.ShowAsync();
    }

    private FrameworkElement BuildRuleRow(VisaRule r, bool isOutbound)
    {
        var border = new Border
        {
            Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 8, 12, 8)
        };
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var counterParty = isOutbound ? r.DestCountry : r.OriginCountry;
        var img = FlagUi.Build(counterParty, 24, 16);
        if (img != null) { Grid.SetColumn(img, 0); grid.Children.Add(img); }

        var info = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock
        {
            Text = counterParty,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        if (!string.IsNullOrWhiteSpace(r.Notes))
        {
            info.Children.Add(new TextBlock
            {
                Text = r.Notes,
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }
        Grid.SetColumn(info, 1); grid.Children.Add(info);

        var chip = new Border
        {
            Background = ChipColorFor(r.RequirementDisplay),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 1, 8, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = r.RequirementDisplay, Foreground = new SolidColorBrush(Colors.White), FontSize = 11 }
        };
        Grid.SetColumn(chip, 2); grid.Children.Add(chip);

        var days = new TextBlock
        {
            Text = r.MaxDuration > 0 ? $"{r.MaxDuration}d" : "—",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            FontSize = 12,
            Margin = new Thickness(8, 0, 0, 0)
        };
        Grid.SetColumn(days, 3); grid.Children.Add(days);

        border.Child = grid;
        return border;
    }

    private static string HumanCategoryName(VisaCategory c) => c switch
    {
        VisaCategory.DigitalNomad => "Digital Nomad",
        VisaCategory.HighSkilled => "High-Skilled",
        _ => c.ToString()
    };

    private FrameworkElement BuildHeaderCard(CountryProfile p)
    {
        var border = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(28, 22, 28, 22),
            Background = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"]
        };
        var grid = new Grid { ColumnSpacing = 18 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var flagPath = CountryFlags.ImagePath(p.Country);
        if (!string.IsNullOrEmpty(flagPath))
        {
            var img = new Image
            {
                Source = new BitmapImage(new Uri(flagPath)),
                Width = 96, Height = 64, Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(img, 0);
            grid.Children.Add(img);
        }

        var info = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock
        {
            Text = p.Country,
            Foreground = new SolidColorBrush(Colors.White),
            FontSize = 32, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        var meta = string.IsNullOrEmpty(p.Iso)
            ? p.Region
            : (string.IsNullOrEmpty(p.Region) ? $"ISO {p.Iso}" : $"ISO {p.Iso}  ·  {p.Region}");
        if (p.IsSchengen) meta += "  ·  Schengen Area";
        info.Children.Add(new TextBlock
        {
            Text = meta,
            Foreground = new SolidColorBrush(Colors.White), Opacity = 0.85
        });
        info.Children.Add(new TextBlock
        {
            Text = $"Visa-free out: {p.OutVisaFree}  ·  Visa-free in: {p.InVisaFree}",
            Foreground = new SolidColorBrush(Colors.White), Opacity = 0.9, FontSize = 13
        });
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);

        var rankRow = BuildRankTiles(p);
        Grid.SetColumn(rankRow, 2);
        grid.Children.Add(rankRow);

        border.Child = grid;
        return border;
    }

    /// <summary>
    /// Three big-number tiles on the header right side — Mobility Score, Global Rank,
    /// Welcoming Rank — modeled after passportindex.org's hero stats.
    /// </summary>
    private static FrameworkElement BuildRankTiles(CountryProfile p)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (p.TotalCountriesRanked == 0) return row; // No data — render nothing.

        var total = p.TotalCountriesRanked;
        row.Children.Add(MakeRankTile(p.MobilityScore.ToString(), "Mobility Score",
            $"of {total}"));
        if (p.GlobalRank > 0)
            row.Children.Add(MakeRankTile($"#{p.GlobalRank}", "Global Rank",
                $"of {total}"));
        if (p.WelcomingRank > 0)
            row.Children.Add(MakeRankTile($"#{p.WelcomingRank}", "Welcoming",
                $"{p.WelcomingScore} passports"));
        return row;
    }

    private static FrameworkElement MakeRankTile(string big, string label, string sub)
    {
        var tile = new Border
        {
            Background = new SolidColorBrush(Colors.White) { Opacity = 0.16 },
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 8, 14, 10),
            MinWidth = 96
        };
        var sp = new StackPanel { Spacing = 0, HorizontalAlignment = HorizontalAlignment.Center };
        sp.Children.Add(new TextBlock
        {
            Text = big,
            Foreground = new SolidColorBrush(Colors.White),
            FontSize = 26,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        sp.Children.Add(new TextBlock
        {
            Text = label.ToUpperInvariant(),
            Foreground = new SolidColorBrush(Colors.White),
            Opacity = 0.85,
            FontSize = 10,
            CharacterSpacing = 80,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        sp.Children.Add(new TextBlock
        {
            Text = sub,
            Foreground = new SolidColorBrush(Colors.White),
            Opacity = 0.7,
            FontSize = 10,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        tile.Child = sp;
        return tile;
    }

    private FrameworkElement BuildActionRow(CountryProfile p)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var passportBtn = new Button { Content = $"Search as {p.Country} passport →" };
        passportBtn.Click += (_, _) => GoToSearch(origin: p.Country, dest: null);
        var visitBtn = new Button { Content = $"Search visiting {p.Country} →" };
        visitBtn.Click += (_, _) => GoToSearch(origin: null, dest: p.Country);
        var compareBtn = new Button { Content = "Compare with another country →" };
        compareBtn.Click += (_, _) => Navigate("compare");
        sp.Children.Add(passportBtn);
        sp.Children.Add(visitBtn);
        sp.Children.Add(compareBtn);
        return sp;
    }

    private FrameworkElement BuildStatsCard(string title, int total,
        int exempt, int onArr, int evisa, int required, int prohibited)
    {
        var border = NewCard();
        var sp = new StackPanel { Padding = new Thickness(20), Spacing = 10 };
        sp.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.Resources["SubtitleTextBlockStyle"] });
        sp.Children.Add(new TextBlock
        {
            Text = $"{total} country pairs in the dataset",
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            FontSize = 12
        });
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        chips.Children.Add(MakeStatChip("Visa-Free", exempt, "#1B873B"));
        chips.Children.Add(MakeStatChip("On-Arrival", onArr, "#FF9A86"));
        chips.Children.Add(MakeStatChip("E-Visa", evisa, "#B85B00"));
        chips.Children.Add(MakeStatChip("Required", required, "#60B5FF"));
        chips.Children.Add(MakeStatChip("Prohibited", prohibited, "#C0392B"));
        sp.Children.Add(chips);
        border.Child = sp;
        return border;
    }

    private static FrameworkElement MakeStatChip(string label, int count, string hex)
    {
        var color = ColorFromHex(hex);
        return new Border
        {
            Background = new SolidColorBrush(color),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 6, 12, 6),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = count.ToString(), Foreground = new SolidColorBrush(Colors.White),
                                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, FontSize = 16 },
                    new TextBlock { Text = label, Foreground = new SolidColorBrush(Colors.White),
                                    Opacity = 0.9, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }
                }
            }
        };
    }

    private FrameworkElement BuildTopList(string title, List<(string Country, string Req, string Days)> items)
    {
        var border = NewCard();
        var sp = new StackPanel { Padding = new Thickness(20), Spacing = 8 };
        sp.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.Resources["SubtitleTextBlockStyle"] });
        if (items.Count == 0)
        {
            sp.Children.Add(new TextBlock
            {
                Text = "No data — try a different country.",
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
            });
        }
        else
        {
            foreach (var item in items)
            {
                var row = new Grid { ColumnSpacing = 8, Padding = new Thickness(0, 4, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var img = FlagUi.Build(item.Country, 22, 14);
                if (img != null) { Grid.SetColumn(img, 0); row.Children.Add(img); }

                var name = new TextBlock { Text = item.Country, VerticalAlignment = VerticalAlignment.Center, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
                Grid.SetColumn(name, 1); row.Children.Add(name);

                var chip = new Border
                {
                    Background = ChipColorFor(item.Req),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(8, 1, 8, 1),
                    Child = new TextBlock { Text = item.Req, Foreground = new SolidColorBrush(Colors.White), FontSize = 11 }
                };
                Grid.SetColumn(chip, 2); row.Children.Add(chip);

                var days = new TextBlock
                {
                    Text = item.Days,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                    FontSize = 12
                };
                Grid.SetColumn(days, 3); row.Children.Add(days);

                sp.Children.Add(row);
            }
        }
        border.Child = sp;
        return border;
    }

    private FrameworkElement BuildTransitWarnings(List<TransitVisaAdvisor.TransitWarning> warnings)
    {
        var border = NewCard();
        var sp = new StackPanel { Padding = new Thickness(20), Spacing = 10 };
        sp.Children.Add(new TextBlock
        {
            Text = "Airport transit warnings",
            Style = (Style)Application.Current.Resources["SubtitleTextBlockStyle"]
        });
        foreach (var w in warnings)
        {
            sp.Children.Add(new InfoBar
            {
                IsOpen = true, IsClosable = false,
                Severity = InfoBarSeverity.Warning,
                Title = w.TransitCountry, Message = w.Message
            });
        }
        border.Child = sp;
        return border;
    }

    private FrameworkElement BuildBriefingCard(CountryProfile p)
    {
        // Structured renderer for the curated briefing: parses the note into
        // hero / duration-banner / route / generic sections and styles each one.
        var stack = new StackPanel { Spacing = 12 };
        var sections = ParseBriefingSections(p.CuratedNotes ?? string.Empty);

        bool heroRendered = false;
        foreach (var sec in sections)
        {
            switch (sec.Kind)
            {
                case BriefKind.Hero:
                    if (!heroRendered) { stack.Children.Add(BuildBriefingHeroCard(p, sec)); heroRendered = true; }
                    break;
                case BriefKind.DurationBanner:
                    stack.Children.Add(BuildDurationBanner(sec));
                    break;
                case BriefKind.Route:
                    stack.Children.Add(BuildRouteCard(sec));
                    break;
                case BriefKind.Generic:
                    stack.Children.Add(BuildGenericSectionCard(sec));
                    break;
            }
        }
        if (!heroRendered)
        {
            stack.Children.Insert(0, BuildBriefingHeroCard(p, new BriefSection { Kind = BriefKind.Hero }));
        }

        stack.Children.Add(new TextBlock
        {
            Text = "Visa policies change frequently. Verify with the destination's embassy or MoFA portal before travel. Not legal advice.",
            Foreground = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"],
            FontSize = 11, FontStyle = Windows.UI.Text.FontStyle.Italic,
            Margin = new Thickness(0, 12, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });
        return stack;
    }

    // --- briefing parser + renderers ---

    private enum BriefKind { Hero, Route, DurationBanner, Generic }

    private class BriefSection
    {
        public BriefKind Kind;
        public string Title = "";
        public string RouteLetter = "";
        public string RouteName = "";
        public string Price = "";
        public string Body = "";
    }

    private static bool IsMajorSep(string line) => line.TrimEnd().StartsWith("====", StringComparison.Ordinal);
    private static bool IsMinorSep(string line) => line.TrimEnd().StartsWith("----", StringComparison.Ordinal);

    private List<BriefSection> ParseBriefingSections(string text)
    {
        var result = new List<BriefSection>();
        if (string.IsNullOrWhiteSpace(text)) return result;
        var lines = text.Replace("\r\n", "\n").Split('\n');
        int i = 0;
        // Hero — everything before the first separator
        var heroLines = new List<string>();
        while (i < lines.Length && !IsMajorSep(lines[i]) && !IsMinorSep(lines[i]))
        {
            heroLines.Add(lines[i]);
            i++;
        }
        if (heroLines.Count > 0)
            result.Add(new BriefSection { Kind = BriefKind.Hero, Body = string.Join("\n", heroLines).Trim() });

        while (i < lines.Length)
        {
            if (IsMajorSep(lines[i]) || IsMinorSep(lines[i]))
            {
                i++;
                while (i < lines.Length && string.IsNullOrWhiteSpace(lines[i])) i++;
                if (i >= lines.Length) break;
                string title = lines[i].Trim();
                i++;
                while (i < lines.Length && (IsMajorSep(lines[i]) || IsMinorSep(lines[i]))) i++;
                var body = new List<string>();
                while (i < lines.Length && !IsMajorSep(lines[i]) && !IsMinorSep(lines[i]))
                {
                    body.Add(lines[i]);
                    i++;
                }
                result.Add(ClassifySection(title, string.Join("\n", body).Trim()));
            }
            else
            {
                i++;
            }
        }
        return result;
    }

    private static BriefSection ClassifySection(string title, string body)
    {
        var sec = new BriefSection { Title = title, Body = body };
        var m = System.Text.RegularExpressions.Regex.Match(title,
            @"^ROUTE\s+([A-Z])\s*[\u2014\u2013-]\s*(.+?)\s*\(\$(\d+)\)");
        if (m.Success)
        {
            sec.Kind = BriefKind.Route;
            sec.RouteLetter = m.Groups[1].Value;
            sec.RouteName = m.Groups[2].Value;
            sec.Price = m.Groups[3].Value;
            return sec;
        }
        if (title.StartsWith("DURATION:", StringComparison.OrdinalIgnoreCase))
        {
            sec.Kind = BriefKind.DurationBanner;
            return sec;
        }
        sec.Kind = BriefKind.Generic;
        return sec;
    }

    private static (Color top, Color faint) RouteColors(string letter) => letter switch
    {
        "A" => (ColorFromHex("#D62828"), ColorFromHex("#1AD62828")),  // red - emergency
        "B" => (ColorFromHex("#3B7AD9"), ColorFromHex("#1A3B7AD9")),  // blue - visit
        "C" => (ColorFromHex("#1B873B"), ColorFromHex("#1A1B873B")),  // green - VOA
        "D" => (ColorFromHex("#D4AF37"), ColorFromHex("#1AD4AF37")),  // champagne - ordinary
        "E" => (ColorFromHex("#6A4C93"), ColorFromHex("#1A6A4C93")),  // purple - work
        _   => (ColorFromHex("#FCBF49"), ColorFromHex("#1AFCBF49"))
    };

    private FrameworkElement BuildBriefingHeroCard(CountryProfile p, BriefSection hero)
    {
        var border = new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(22, 18, 22, 18),
            Background = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0, 0),
                EndPoint = new Windows.Foundation.Point(1, 1),
                GradientStops = {
                    new GradientStop { Color = ColorFromHex("#0A2533"), Offset = 0 },
                    new GradientStop { Color = ColorFromHex("#2C5F6F"), Offset = 1 }
                }
            }
        };
        var sp = new StackPanel { Spacing = 12 };

        // Title row: flag + heading
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        var flagPath = CountryFlags.ImagePath(p.Country);
        if (!string.IsNullOrEmpty(flagPath))
        {
            titleRow.Children.Add(new Image
            {
                Source = new BitmapImage(new Uri(flagPath)),
                Width = 60, Height = 40, Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center
            });
        }
        var titleStack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = "VISA GUIDE",
            Foreground = new SolidColorBrush(ColorFromHex("#D4AF37")),
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            FontSize = 14,
            CharacterSpacing = 220
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = $"{p.Country} \u00b7 Visa Briefing",
            Foreground = new SolidColorBrush(Colors.White),
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            FontSize = 32
        });
        titleRow.Children.Add(titleStack);
        sp.Children.Add(titleRow);

        // Parse hero body for Region:, Country:, Duration:, Last Updated:
        string region = "", lastUpdated = "", durationSummary = "", intro = "";
        foreach (var raw in (hero.Body ?? string.Empty).Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("Region:", StringComparison.OrdinalIgnoreCase)) region = line.Substring(7).Trim();
            else if (line.StartsWith("Last Updated:", StringComparison.OrdinalIgnoreCase)) lastUpdated = line.Substring(13).Trim();
            else if (line.StartsWith("Duration:", StringComparison.OrdinalIgnoreCase)) durationSummary = line.Substring(9).Trim();
            else if (line.StartsWith("Country:", StringComparison.OrdinalIgnoreCase)) { /* already shown */ }
            else if (line.Equals("VISA GUIDE", StringComparison.OrdinalIgnoreCase)) { /* already shown */ }
            else if (!string.IsNullOrWhiteSpace(line)) intro += line + " ";
        }

        // Info chip row
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (!string.IsNullOrEmpty(region)) chips.Children.Add(BriefingChip("Region", region));
        if (!string.IsNullOrEmpty(durationSummary)) chips.Children.Add(BriefingChip("Coverage", durationSummary));
        if (!string.IsNullOrEmpty(lastUpdated)) chips.Children.Add(BriefingChip("Updated", lastUpdated));
        if (chips.Children.Count > 0) sp.Children.Add(chips);

        if (!string.IsNullOrWhiteSpace(intro))
        {
            sp.Children.Add(new TextBlock
            {
                Text = intro.Trim(),
                Foreground = new SolidColorBrush(Colors.White) { Opacity = 0.92 },
                FontSize = 15,
                LineHeight = 22,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            });
        }
        border.Child = sp;
        return border;
    }

    private static FrameworkElement BriefingChip(string label, string value)
    {
        var b = new Border
        {
            Background = new SolidColorBrush(ColorFromHex("#22FFFFFF")),
            BorderBrush = new SolidColorBrush(ColorFromHex("#55D4AF37")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(10, 4, 12, 4)
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(new TextBlock
        {
            Text = label.ToUpperInvariant(),
            Foreground = new SolidColorBrush(ColorFromHex("#D4AF37")),
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            CharacterSpacing = 120,
            VerticalAlignment = VerticalAlignment.Center
        });
        row.Children.Add(new TextBlock
        {
            Text = value,
            Foreground = new SolidColorBrush(Colors.White),
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center
        });
        b.Child = row;
        return b;
    }

    private FrameworkElement BuildDurationBanner(BriefSection sec)
    {
        var border = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(20, 12, 20, 12),
            Background = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0, 0),
                EndPoint = new Windows.Foundation.Point(1, 0),
                GradientStops = {
                    new GradientStop { Color = ColorFromHex("#D4AF37"), Offset = 0 },
                    new GradientStop { Color = ColorFromHex("#B8941F"), Offset = 1 }
                }
            }
        };
        var sp = new StackPanel { Spacing = 6 };
        sp.Children.Add(new TextBlock
        {
            Text = "DURATION BUCKET",
            Foreground = new SolidColorBrush(Colors.White) { Opacity = 0.85 },
            FontSize = 13,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            CharacterSpacing = 220
        });
        sp.Children.Add(new TextBlock
        {
            Text = sec.Title,
            Foreground = new SolidColorBrush(Colors.White),
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            FontSize = 28
        });
        if (!string.IsNullOrWhiteSpace(sec.Body))
        {
            sp.Children.Add(new TextBlock
            {
                Text = sec.Body.Trim(),
                Foreground = new SolidColorBrush(Colors.White) { Opacity = 0.92 },
                FontSize = 15,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            });
        }
        border.Child = sp;
        return border;
    }

    private FrameworkElement BuildRouteCard(BriefSection sec)
    {
        var (top, faint) = RouteColors(sec.RouteLetter);
        var outer = NewCard();
        outer.BorderBrush = new SolidColorBrush(faint);
        outer.BorderThickness = new Thickness(1.5);

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Top stripe header bar
        var header = new Border
        {
            Background = new SolidColorBrush(top),
            CornerRadius = new CornerRadius(8, 8, 0, 0),
            Padding = new Thickness(18, 12, 18, 12)
        };
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Route-letter pill on left
        var letterPill = new Border
        {
            Background = new SolidColorBrush(Colors.White) { Opacity = 0.22 },
            BorderBrush = new SolidColorBrush(Colors.White) { Opacity = 0.55 },
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(10, 2, 10, 2),
            VerticalAlignment = VerticalAlignment.Center
        };
        letterPill.Child = new TextBlock
        {
            Text = "ROUTE " + sec.RouteLetter,
            Foreground = new SolidColorBrush(Colors.White),
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            FontSize = 14,
            CharacterSpacing = 180
        };
        Grid.SetColumn(letterPill, 0);
        headerGrid.Children.Add(letterPill);

        // Route name in middle
        var nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 14, 0) };
        nameStack.Children.Add(new TextBlock
        {
            Text = sec.RouteName,
            Foreground = new SolidColorBrush(Colors.White),
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            FontSize = 22,
            TextWrapping = TextWrapping.Wrap
        });
        Grid.SetColumn(nameStack, 1);
        headerGrid.Children.Add(nameStack);

        // Price badge on right
        var priceBadge = new Border
        {
            Background = new SolidColorBrush(Colors.White),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 4, 12, 4),
            VerticalAlignment = VerticalAlignment.Center
        };
        priceBadge.Child = new TextBlock
        {
            Text = "$" + sec.Price,
            Foreground = new SolidColorBrush(top),
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            FontSize = 22
        };
        Grid.SetColumn(priceBadge, 2);
        headerGrid.Children.Add(priceBadge);

        header.Child = headerGrid;
        Grid.SetRow(header, 0);
        grid.Children.Add(header);

        // Body — render fields as field-label + value blocks
        var body = new StackPanel { Padding = new Thickness(18, 14, 18, 16), Spacing = 12 };
        RenderFieldBody(body, sec.Body, top);
        Grid.SetRow(body, 1);
        grid.Children.Add(body);

        outer.Child = grid;
        return outer;
    }

    private FrameworkElement BuildGenericSectionCard(BriefSection sec)
    {
        var outer = NewCard();
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Title bar — gold left stripe + title in dark
        var titleBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Padding = new Thickness(18, 14, 18, 6) };
        titleBar.Children.Add(new Border
        {
            Width = 5, Height = 26,
            Background = new SolidColorBrush(ColorFromHex("#D4AF37")),
            CornerRadius = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Center
        });
        titleBar.Children.Add(new TextBlock
        {
            Text = sec.Title,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            FontSize = 22,
            VerticalAlignment = VerticalAlignment.Center
        });
        Grid.SetRow(titleBar, 0);
        grid.Children.Add(titleBar);

        var body = new StackPanel { Padding = new Thickness(18, 8, 18, 16), Spacing = 10 };
        RenderFieldBody(body, sec.Body, ColorFromHex("#D4AF37"));
        Grid.SetRow(body, 1);
        grid.Children.Add(body);

        outer.Child = grid;
        return outer;
    }

    /// <summary>Renders the body of a section: ALLCAPS lines become accented
    /// field labels, the following lines become the value/paragraph. Bullet
    /// lines starting with "- " or "   - " render as indented bullet rows.</summary>
    /// <summary>
    /// Flat renderer: every line becomes its own direct child of <paramref name="target"/>.
    /// ALLCAPS short lines render as accented field labels; "- " lines render as
    /// bulleted rows; everything else is a paragraph TextBlock. The previous
    /// "nested-value-stack" design was throwing 0x800F1000 inside the WinUI
    /// element collection — flat is both simpler and safer.
    /// </summary>
    private static void RenderFieldBody(StackPanel target, string body, Color accent)
    {
        if (string.IsNullOrWhiteSpace(body)) return;
        var accentBrush = new SolidColorBrush(accent);
        var lines = body.Replace("\r\n", "\n").Split('\n');

        bool LineIsFieldLabel(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            if (s.Length > 80) return false;
            int letters = 0, lowers = 0;
            foreach (var c in s)
                if (char.IsLetter(c)) { letters++; if (char.IsLower(c)) lowers++; }
            return letters >= 3 && lowers == 0;
        }

        foreach (var rawLine in lines)
        {
            var line = rawLine.TrimEnd();
            if (string.IsNullOrWhiteSpace(line)) continue;
            var trimmed = line.TrimStart();
            int indent = Math.Min(3, (line.Length - trimmed.Length) / 3);

            if (trimmed.StartsWith("- "))
            {
                var row = new Grid { Margin = new Thickness(8 + indent * 14, 2, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var dot = new Border
                {
                    Width = 5, Height = 5,
                    CornerRadius = new CornerRadius(3),
                    Background = accentBrush,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 7, 8, 0)
                };
                Grid.SetColumn(dot, 0);
                row.Children.Add(dot);

                var bullText = new TextBlock
                {
                    Text = trimmed.Substring(2).Trim(),
                    FontSize = 15,
                    TextWrapping = TextWrapping.Wrap
                };
                Grid.SetColumn(bullText, 1);
                row.Children.Add(bullText);

                target.Children.Add(row);
                continue;
            }

            if (LineIsFieldLabel(line.Trim()))
            {
                target.Children.Add(new TextBlock
                {
                    Text = line.Trim(),
                    Foreground = accentBrush,
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    FontSize = 14,
                    CharacterSpacing = 150,
                    Margin = new Thickness(0, 12, 0, 4)
                });
                continue;
            }

            target.Children.Add(new TextBlock
            {
                Text = line.Trim(),
                FontSize = 15,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 3)
            });
        }
    }


    private FrameworkElement BuildAutoBriefing(CountryProfile p)
    {
        var border = NewCard();
        var sp = new StackPanel { Padding = new Thickness(20), Spacing = 8 };
        sp.Children.Add(BuildAccentTitle($"{p.Country} — at a glance", "#003049"));
        var totalOpen = p.OutVisaFree + p.OutOnArrival + p.OutEVisa;
        var pctOpen = p.OutTotal > 0 ? totalOpen * 100 / p.OutTotal : 0;
        sp.Children.Add(new TextBlock
        {
            Text = $"{p.Country} passport-holders enjoy easy access to {totalOpen} of {p.OutTotal} destinations ({pctOpen}%): "
                 + $"{p.OutVisaFree} visa-free, {p.OutOnArrival} on-arrival, {p.OutEVisa} via e-Visa. "
                 + $"{p.OutRequired} destinations require an embassy visa, "
                 + $"{p.OutProhibited} are off-limits.",
            TextWrapping = TextWrapping.Wrap
        });
        sp.Children.Add(new TextBlock
        {
            Text = $"As a destination, {p.Country} accepts {p.InVisaFree} nationalities visa-free, "
                 + $"{p.InOnArrival} on-arrival, {p.InEVisa} via e-Visa. "
                 + $"{p.InRequired} other passports need a consulate visa to enter.",
            TextWrapping = TextWrapping.Wrap
        });
        if (p.IsSchengen)
        {
            sp.Children.Add(new TextBlock
            {
                Text = "Schengen membership: visa-free entries here count against the 90-in-180-day rolling limit shared by all Schengen countries.",
                TextWrapping = TextWrapping.Wrap
            });
        }
        sp.Children.Add(new TextBlock
        {
            Text = "No detailed briefing on file for this country yet — these stats are derived from the live visa-rule dataset.",
            Foreground = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"],
            FontSize = 11, FontStyle = Windows.UI.Text.FontStyle.Italic,
            Margin = new Thickness(0, 8, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });
        border.Child = sp;
        return border;
    }

    private static Border NewCard() => new()
    {
        Background = (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"],
        BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8)
    };

    private static Brush ChipColorFor(string req) => req switch
    {
        "Visa-Free" => new SolidColorBrush(ColorFromHex("#1B873B")),
        "On-Arrival" => new SolidColorBrush(ColorFromHex("#FF9A86")),
        "E-Visa" => new SolidColorBrush(ColorFromHex("#B85B00")),
        "Required" => new SolidColorBrush(ColorFromHex("#60B5FF")),
        _ => new SolidColorBrush(ColorFromHex("#C0392B"))
    };

    private static Color ColorFromHex(string hex)
    {
        var h = hex.TrimStart('#');
        var r = byte.Parse(h.Substring(0, 2), System.Globalization.NumberStyles.HexNumber);
        var g = byte.Parse(h.Substring(2, 2), System.Globalization.NumberStyles.HexNumber);
        var b = byte.Parse(h.Substring(4, 2), System.Globalization.NumberStyles.HexNumber);
        return Color.FromArgb(0xFF, r, g, b);
    }

    private void GoToSearch(string? origin, string? dest)
    {
        AppSettings.Set("ProfileSearchOrigin", origin ?? string.Empty);
        AppSettings.Set("ProfileSearchDest", dest ?? string.Empty);
        Navigate("search");
    }

    private void Navigate(string tag)
    {
        if (App.Current is App app && app.MainRoot is FrameworkElement root)
        {
            var nav = FindDescendant<NavigationView>(root);
            if (nav?.MenuItems is { Count: > 0 } items)
            {
                foreach (var it in items)
                    if (it is NavigationViewItem nvi && (string?)nvi.Tag == tag)
                    { nav.SelectedItem = nvi; return; }
            }
        }
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T t) return t;
        var n = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < n; i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i);
            var f = FindDescendant<T>(child);
            if (f != null) return f;
        }
        return null;
    }

    private void ShowStatus(InfoBarSeverity sev, string title, string msg)
    {
        StatusBar.Severity = sev;
        StatusBar.Title = title;
        StatusBar.Message = msg;
        StatusBar.IsOpen = true;
    }
}
