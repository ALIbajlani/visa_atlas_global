using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.WinUI.UI.Controls;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Storage.Pickers;
using Windows.UI;
using WinRT.Interop;
using VisaAtlas.Models;
using VisaAtlas.Services;

namespace VisaAtlas.Pages;

public sealed partial class SearchPage : Page
{
    public ObservableCollection<VisaRule> Results { get; } = new();

    private static readonly SolidColorBrush ProhibitedRowBrush =
        new(Color.FromArgb(0x33, 0xB7, 0x1C, 0x1C));

    private List<string> _origins = new();
    private List<string> _dests = new();
    private int? _durationCap;
    private bool _isCardView;
    private string _sortKey = "dest";

    // Curated popular passports — first 3 are global classics, remainder come from recent-searches.
    private static readonly string[] PopularPassports =
        { "United States", "United Kingdom", "Germany", "Japan", "Canada", "Australia", "Iraq" };
    private const string RecentKey = "RecentPassports";

    public SearchPage()
    {
        InitializeComponent();
        ResultsGrid.ItemsSource = Results;
        Loaded += OnLoaded;

        var exportAccel = new KeyboardAccelerator
        {
            Key = Windows.System.VirtualKey.E,
            Modifiers = Windows.System.VirtualKeyModifiers.Control
        };
        exportAccel.Invoked += async (_, args) => { args.Handled = true; await ExportAsync(); };
        KeyboardAccelerators.Add(exportAccel);

        // Ctrl+F focuses the global search box
        var findAccel = new KeyboardAccelerator
        {
            Key = Windows.System.VirtualKey.F,
            Modifiers = Windows.System.VirtualKeyModifiers.Control
        };
        findAccel.Invoked += (_, args) => { args.Handled = true; OriginBox.Focus(FocusState.Programmatic); };
        KeyboardAccelerators.Add(findAccel);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _origins = await AppServices.Filter.GetOriginCountriesAsync();
        _dests = await AppServices.Filter.GetDestCountriesAsync();

        // Pre-populate the AutoSuggest dropdowns so the country list is
        // visible immediately, even before the user types anything.
        OriginBox.ItemsSource = _origins.Take(20).ToList();
        DestBox.ItemsSource = _dests.Take(20).ToList();

        // Search starts with all filters cleared. The user's saved DefaultOrigin
        // still drives the Home dashboard, but Search is a clean slate every time.
        OriginBox.Text = string.Empty;
        DestBox.Text = string.Empty;

        // The only override is a one-shot deep-link from Country Profile (e.g.
        // 'Search as US passport →'). Consumed and cleared on first read.
        var profOrigin = AppSettings.Get("ProfileSearchOrigin");
        var profDest = AppSettings.Get("ProfileSearchDest");
        if (!string.IsNullOrEmpty(profOrigin) && _origins.Contains(profOrigin))
            OriginBox.Text = profOrigin;
        else if (!string.IsNullOrEmpty(profDest) && _dests.Contains(profDest))
            DestBox.Text = profDest;
        AppSettings.Set("ProfileSearchOrigin", string.Empty);
        AppSettings.Set("ProfileSearchDest", string.Empty);

        SortCombo.SelectedIndex = 0;
        BuildQuickPassportChips();
        UpdateViewToggleVisuals();

        await RunSearchAsync();
    }

    // -------- Quick passport flag chips --------

    private void BuildQuickPassportChips()
    {
        var recent = (AppSettings.Get(RecentKey) ?? string.Empty)
            .Split('|', StringSplitOptions.RemoveEmptyEntries);
        var combined = recent
            .Concat(PopularPassports.Where(p => !recent.Contains(p, StringComparer.OrdinalIgnoreCase)))
            .Where(p => _origins.Contains(p, StringComparer.OrdinalIgnoreCase))
            .Take(8)
            .ToList();

        var items = combined.Select(c =>
        {
            var btn = new Button
            {
                Padding = new Thickness(8, 4, 10, 4),
                CornerRadius = new CornerRadius(20),
                MinHeight = 0,
                Tag = c
            };
            ToolTipService.SetToolTip(btn, $"Quick-set passport to {c}");
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var img = FlagUi.Build(c, 18, 12);
            if (img != null) sp.Children.Add(img);
            sp.Children.Add(new TextBlock { Text = c, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            btn.Content = sp;
            btn.Click += async (_, _) =>
            {
                OriginBox.Text = c;
                RememberPassport(c);
                await RunSearchAsync();
            };
            return btn;
        }).ToList<FrameworkElement>();
        QuickPassportRepeater.ItemsSource = items;
    }

    private void RememberPassport(string country)
    {
        var existing = (AppSettings.Get(RecentKey) ?? string.Empty)
            .Split('|', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !string.Equals(p, country, StringComparison.OrdinalIgnoreCase))
            .Take(7);
        var fresh = new[] { country }.Concat(existing);
        AppSettings.Set(RecentKey, string.Join("|", fresh));
        BuildQuickPassportChips();
    }

    // -------- Active filter pills --------

    private void RebuildActiveFilters()
    {
        var pills = new List<FrameworkElement>();

        void AddPill(string label, string color, Action onClear)
        {
            var btn = new Button
            {
                Padding = new Thickness(10, 3, 8, 3),
                CornerRadius = new CornerRadius(14),
                MinHeight = 0,
                Background = new SolidColorBrush(HexToColor(color)),
                Foreground = new SolidColorBrush(Colors.White),
                BorderThickness = new Thickness(0)
            };
            ToolTipService.SetToolTip(btn, "Click to clear this filter");
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            sp.Children.Add(new TextBlock
            {
                Text = label, Foreground = new SolidColorBrush(Colors.White), FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            sp.Children.Add(new TextBlock
            {
                Text = "✕",
                Foreground = new SolidColorBrush(Colors.White),
                FontSize = 11, Opacity = 0.9,
                VerticalAlignment = VerticalAlignment.Center
            });
            btn.Content = sp;
            btn.Click += async (_, _) => { onClear(); await RunSearchAsync(); };
            pills.Add(btn);
        }

        var origin = ResolveOrigin();
        if (!string.IsNullOrEmpty(origin))
            AddPill($"From {origin}", "#3B7AD9", () => OriginBox.Text = string.Empty);

        var dest = ResolveDest();
        if (!string.IsNullOrEmpty(dest))
            AddPill($"To {dest}", "#3B7AD9", () => DestBox.Text = string.Empty);


        if (_durationCap.HasValue)
            AddPill($"≤ {_durationCap.Value} days", "#D4AF37",
                () =>
                {
                    _durationCap = null;
                    DurationLabel.Text = "Any duration";
                });

        if (pills.Count > 0)
        {
            var clearBtn = new Button
            {
                Padding = new Thickness(10, 3, 10, 3),
                CornerRadius = new CornerRadius(14),
                MinHeight = 0,
                Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
                Content = new TextBlock { Text = "Clear all", FontSize = 12 }
            };
            clearBtn.Click += (_, _) => OnReset_Click(null!, null!);
            pills.Add(clearBtn);
        }

        ActiveFilterRepeater.ItemsSource = pills;
    }

    // -------- View toggle (table vs cards) --------

    private void OnTableView_Click(object sender, RoutedEventArgs e)
    {
        _isCardView = false;
        ResultsGrid.Visibility = Visibility.Visible;
        CardScroller.Visibility = Visibility.Collapsed;
        UpdateViewToggleVisuals();
    }

    private void OnCardView_Click(object sender, RoutedEventArgs e)
    {
        _isCardView = true;
        ResultsGrid.Visibility = Visibility.Collapsed;
        CardScroller.Visibility = Visibility.Visible;
        RenderCardView();
        UpdateViewToggleVisuals();
    }

    private void UpdateViewToggleVisuals()
    {
        var accent = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
        var subtle = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"];
        TableViewBtn.Background = _isCardView ? subtle : accent;
        CardViewBtn.Background = _isCardView ? accent : subtle;
    }

    private void RenderCardView()
    {
        var cards = Results.Select(BuildResultCard).ToList<FrameworkElement>();
        CardRepeater.ItemsSource = cards;
    }

    private FrameworkElement BuildResultCard(VisaRule r)
    {
        var bg = ChipColor(r.Requirement);
        var card = new Button
        {
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        card.Click += (_, _) => { ResultsGrid.SelectedItem = r; ShowDetail(r); };

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Top header band — colored requirement strip
        var head = new Border
        {
            Background = new SolidColorBrush(bg),
            CornerRadius = new CornerRadius(12, 12, 0, 0),
            Padding = new Thickness(14, 10, 14, 10)
        };
        var headStack = new StackPanel { Spacing = 4 };
        var pair = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var oFlag = FlagUi.Build(r.OriginCountry, 22, 14);
        if (oFlag != null) pair.Children.Add(oFlag);
        pair.Children.Add(new TextBlock
        {
            Text = r.OriginCountry,
            Foreground = new SolidColorBrush(Colors.White),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        });
        pair.Children.Add(new TextBlock
        {
            Text = "→", Foreground = new SolidColorBrush(Colors.White),
            VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85
        });
        var dFlag = FlagUi.Build(r.DestCountry, 22, 14);
        if (dFlag != null) pair.Children.Add(dFlag);
        pair.Children.Add(new TextBlock
        {
            Text = r.DestCountry,
            Foreground = new SolidColorBrush(Colors.White),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        });
        headStack.Children.Add(pair);
        headStack.Children.Add(new TextBlock
        {
            Text = string.IsNullOrEmpty(r.RouteCode)
                ? r.RequirementDisplay.ToUpperInvariant()
                : $"ROUTE {r.RouteCode} · {r.RouteName.ToUpperInvariant()} · {r.RequirementDisplay.ToUpperInvariant()}",
            Foreground = new SolidColorBrush(Colors.White),
            Opacity = 0.95, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });
        head.Child = headStack;
        Grid.SetRow(head, 0);
        root.Children.Add(head);

        // Body
        var body = new Border
        {
            Background = (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1, 0, 1, 1),
            CornerRadius = new CornerRadius(0, 0, 12, 12),
            Padding = new Thickness(14, 12, 14, 12)
        };
        var bodyStack = new StackPanel { Spacing = 8 };
        var stats = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        stats.Children.Add(StatTile("Bucket", r.BucketLabel));
        stats.Children.Add(StatTile("Days", r.MaxDuration > 0 ? r.MaxDuration.ToString() : "—"));
        stats.Children.Add(StatTile("Cost", r.Cost == 0m ? "Free" : $"${r.Cost:0}"));
        stats.Children.Add(StatTile("Entry", r.EntryType.ToString()));
        stats.Children.Add(StatTile("Sponsor", r.SponsorType.ToString()));
        stats.Children.Add(StatTile("Pay@Airport", r.PayAtAirport ? "Yes" : "No"));
        bodyStack.Children.Add(stats);

        if (!string.IsNullOrWhiteSpace(r.ProcessingTime))
        {
            bodyStack.Children.Add(new TextBlock
            {
                Text = $"Processing: {r.ProcessingTime}",
                FontSize = 11,
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
            });
        }
        if (!string.IsNullOrWhiteSpace(r.Notes))
        {
            bodyStack.Children.Add(new TextBlock
            {
                Text = r.Notes,
                Foreground = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"],
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
        }
        body.Child = bodyStack;
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        card.Content = root;
        return card;
    }

    private static FrameworkElement StatTile(string label, string value)
    {
        return new StackPanel
        {
            Spacing = 1,
            Children =
            {
                new TextBlock
                {
                    Text = value,
                    FontSize = 16,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
                },
                new TextBlock
                {
                    Text = label,
                    FontSize = 10,
                    Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
                }
            }
        };
    }

    // -------- Sort --------

    private async void SortCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _sortKey = SortCombo.SelectedIndex switch
        {
            1 => "origin",
            2 => "longest",
            3 => "cheapest",
            4 => "fresh",
            _ => "dest"
        };
        await RunSearchAsync();
    }

    private static Color HexToColor(string hex)
    {
        var h = hex.TrimStart('#');
        var r = byte.Parse(h.Substring(0, 2), System.Globalization.NumberStyles.HexNumber);
        var g = byte.Parse(h.Substring(2, 2), System.Globalization.NumberStyles.HexNumber);
        var b = byte.Parse(h.Substring(4, 2), System.Globalization.NumberStyles.HexNumber);
        return Color.FromArgb(0xFF, r, g, b);
    }

    // FreshOnly toggle + scope chips removed in the unified-card redesign;
    // duration filter (30/90/180-day buckets) now drives the result set.

    /// <summary>
    /// One of the colored breakdown chips was clicked — apply (or toggle off) the
    /// matching requirement filter.
    /// </summary>
    private async void OnChipFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;

        Requirement? target = tag switch
        {
            "Exempt"     => Requirement.Exempt,
            "OnArrival"  => Requirement.OnArrival,
            "EVisa"      => Requirement.EVisa,
            "Required"   => Requirement.Required,
            "Prohibited" => Requirement.Prohibited,
            _            => null   // "All" or anything else → clear
        };

        // Toggle off if same chip is clicked while already active.
        if (_activeRequirement == target && target != null)
            target = null;

        _activeRequirement = target;

        await RunSearchAsync();
    }

    /// <summary>
    /// Visually mark the currently active filter chip with a thicker border.
    /// </summary>
    private void HighlightActiveChip()
    {
        var active = _activeRequirement switch
        {
            Requirement.Exempt     => ChipExempt,
            Requirement.OnArrival  => ChipOnArrival,
            Requirement.EVisa      => ChipEVisa,
            Requirement.Required   => ChipRequired,
            Requirement.Prohibited => ChipProhibited,
            _                      => ChipAll
        };
        foreach (var b in new[] { ChipExempt, ChipOnArrival, ChipEVisa, ChipRequired, ChipProhibited, ChipAll })
        {
            b.BorderThickness = ReferenceEquals(b, active) ? new Thickness(2) : new Thickness(0);
            b.BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.White);
        }
    }

    // -- AutoSuggest plumbing --

    private void OriginBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            sender.ItemsSource = Match(_origins, sender.Text);
    }
    private async void OriginBox_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        if (args.SelectedItem is string s) sender.Text = s;
        await RunSearchAsync();
    }
    private async void OriginBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args) => await RunSearchAsync();

    private void DestBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            sender.ItemsSource = Match(_dests, sender.Text);
    }
    private async void DestBox_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        if (args.SelectedItem is string s) sender.Text = s;
        await RunSearchAsync();
    }
    private async void DestBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args) => await RunSearchAsync();

    private static List<string> Match(IEnumerable<string> source, string query) =>
        string.IsNullOrWhiteSpace(query)
            ? source.Take(20).ToList()
            : source.Where(s => s.Contains(query, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(s => s.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(s => s)
                    .Take(20).ToList();

    // -- Filter resolution --

    // Common short-forms users type — mapped to the canonical names used in the seed/database.
    // Add new entries here as users surface them; we do NOT modify visa rules, only how we resolve
    // a typed query to the canonical country name.
    private static readonly Dictionary<string, string> CountryAliases =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["usa"] = "United States",
            ["u.s.a."] = "United States",
            ["u.s."] = "United States",
            ["us"] = "United States",
            ["america"] = "United States",
            ["united states of america"] = "United States",
            ["uk"] = "United Kingdom",
            ["u.k."] = "United Kingdom",
            ["great britain"] = "United Kingdom",
            ["britain"] = "United Kingdom",
            ["england"] = "United Kingdom",
            ["uae"] = "United Arab Emirates",
            ["u.a.e."] = "United Arab Emirates",
            ["emirates"] = "United Arab Emirates",
            ["ksa"] = "Saudi Arabia",
            ["rok"] = "South Korea",
            ["korea"] = "South Korea",
            ["korea, south"] = "South Korea",
            ["republic of korea"] = "South Korea",
            ["dprk"] = "North Korea",
            ["korea, north"] = "North Korea",
            ["dr congo"] = "Democratic Republic of the Congo",
            ["drc"] = "Democratic Republic of the Congo",
            ["congo-kinshasa"] = "Democratic Republic of the Congo",
            ["congo-brazzaville"] = "Republic of the Congo",
            ["czech republic"] = "Czechia",
            ["burma"] = "Myanmar",
            ["holland"] = "Netherlands",
            ["the netherlands"] = "Netherlands",
            ["ivory coast"] = "Cote d'Ivoire",
            ["côte d'ivoire"] = "Cote d'Ivoire",
            ["cape verde"] = "Cabo Verde",
            ["east timor"] = "Timor-Leste",
            ["swaziland"] = "Eswatini",
            ["irak"] = "Iraq",
            ["iran (islamic republic of)"] = "Iran",
            ["russian federation"] = "Russia",
            ["syrian arab republic"] = "Syria",
            ["lao pdr"] = "Laos",
            ["vietnam, socialist republic of"] = "Vietnam",
            ["viet nam"] = "Vietnam",
            ["bolivia (plurinational state of)"] = "Bolivia",
            ["venezuela (bolivarian republic of)"] = "Venezuela",
            ["tanzania, united republic of"] = "Tanzania",
            ["palestine, state of"] = "Palestine",
            ["macedonia"] = "North Macedonia",
            ["vatican"] = "Vatican City",
            ["the gambia"] = "Gambia",
            ["the bahamas"] = "Bahamas",
            ["brunei darussalam"] = "Brunei",
            ["macao"] = "Macau",
            ["hong kong sar"] = "Hong Kong",
        };

    private static string? ResolveCountry(IEnumerable<string> source, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim();

        // 1) Exact (case-insensitive) match against the canonical list.
        var exact = source.FirstOrDefault(c => string.Equals(c, t, StringComparison.OrdinalIgnoreCase));
        if (exact != null) return exact;

        // 2) Alias lookup — common short-forms / official long-forms.
        if (CountryAliases.TryGetValue(t, out var canonical))
        {
            var hit = source.FirstOrDefault(c => string.Equals(c, canonical, StringComparison.OrdinalIgnoreCase));
            if (hit != null) return hit;
        }

        // 3) Single unambiguous prefix match (e.g. "United Sta" -> "United States").
        // Only resolves when exactly one canonical country starts with the typed text,
        // otherwise we return null and let the user disambiguate.
        var prefix = source
            .Where(c => c.StartsWith(t, StringComparison.OrdinalIgnoreCase))
            .Take(2)
            .ToList();
        if (prefix.Count == 1) return prefix[0];

        return null;
    }

    private string? ResolveOrigin() => ResolveCountry(_origins, OriginBox.Text);
    private string? ResolveDest()   => ResolveCountry(_dests,   DestBox.Text);
    // Category / Requirement combos have been removed from the search UI —
    // duration is now the primary refiner. Requirement state is now driven
    // entirely by the colored breakdown chips below the results table,
    // tracked via the _activeRequirement field instead of a ComboBox.
    private Requirement? _activeRequirement;

    private VisaCategory? SelectedCategory() => null;
    private Requirement? SelectedRequirement() => _activeRequirement;
    private SponsorType? SelectedSponsor() => null;

    // -- Buttons --

    private async void OnSearch_Click(object sender, RoutedEventArgs e) => await RunSearchAsync();

    private async void OnReset_Click(object sender, RoutedEventArgs e)
    {
        OriginBox.Text = string.Empty;
        DestBox.Text = string.Empty;
        _durationCap = null;
        DurationLabel.Text = "Any duration";
        await RunSearchAsync();
    }

    private async void OnSave_Click(object sender, RoutedEventArgs e)
    {
        var origin = ResolveOrigin();
        var dest = ResolveDest();
        var cat = SelectedCategory();
        var oLabel = string.IsNullOrEmpty(origin) ? "Any" : CountryFlags.WithName(origin);
        var dLabel = string.IsNullOrEmpty(dest) ? "Any" : CountryFlags.WithName(dest);
        var label = $"{oLabel} → {dLabel} ({(cat?.ToString() ?? "Any")})";
        await AppServices.Saved.AddAsync(new SavedSearch
        {
            Label = label,
            OriginCountry = origin,
            DestCountry = dest,
            Category = cat
        });
        ShowStatus(InfoBarSeverity.Success, "Saved", label);
    }

    private void OnGoToCountryProfile_Click(object sender, RoutedEventArgs e)
    {
        if (App.Current is App app && app.MainRoot is FrameworkElement root)
        {
            var nav = FindDescendant<NavigationView>(root);
            if (nav?.MenuItems is { Count: > 0 } items)
            {
                foreach (var it in items)
                    if (it is NavigationViewItem nvi && (string?)nvi.Tag == "profile")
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

    private async void OnExport_Click(object sender, RoutedEventArgs e) => await ExportAsync();

    private async Task ExportAsync()
    {
        if (Results.Count == 0)
        {
            ShowStatus(InfoBarSeverity.Warning, "Nothing to export", "Run a search first.");
            return;
        }
        var picker = new FileSavePicker
        {
            SuggestedFileName = $"visa-results-{DateTime.Now:yyyyMMdd-HHmmss}",
            DefaultFileExtension = ".csv"
        };
        picker.FileTypeChoices.Add("CSV", new List<string> { ".csv" });
        var hwnd = WindowNative.GetWindowHandle(((App)Application.Current).MainWindow());
        InitializeWithWindow.Initialize(picker, hwnd);
        var file = await picker.PickSaveFileAsync();
        if (file == null) return;

        var sb = new StringBuilder();
        sb.AppendLine("Passport,Destination,Route,Requirement,Bucket,MaxDays,Entry,Sponsor,Cost,PayAtAirport,ProcessingTime,CancellationReq,Notes,Freshness,LastVerifiedDate,Source");
        foreach (var r in Results)
        {
            sb.Append(Esc(r.OriginCountry)).Append(',')
              .Append(Esc(r.DestCountry)).Append(',')
              .Append(Esc(r.RouteLabel)).Append(',')
              .Append(Esc(r.RequirementDisplay)).Append(',')
              .Append(Esc(r.BucketLabel)).Append(',')
              .Append(r.MaxDuration).Append(',')
              .Append(r.EntryType).Append(',')
              .Append(r.SponsorType).Append(',')
              .Append(r.Cost.ToString("0.00")).Append(',')
              .Append(r.PayAtAirport).Append(',')
              .Append(Esc(r.ProcessingTime)).Append(',')
              .Append(r.CancellationReq).Append(',')
              .Append(Esc(r.Notes)).Append(',')
              .Append(Esc(r.FreshnessLabel)).Append(',')
              .Append(r.LastVerifiedDate.ToString("yyyy-MM-dd")).Append(',')
              .Append(Esc(r.SourceUrl)).AppendLine();
        }
        await Windows.Storage.FileIO.WriteTextAsync(file, sb.ToString());
        ShowStatus(InfoBarSeverity.Success, "Exported", $"{Results.Count} rows → {file.Name}");
    }

    private static string Esc(string s) =>
        s.Contains(',') || s.Contains('"') || s.Contains('\n')
            ? "\"" + s.Replace("\"", "\"\"") + "\""
            : s;

    // -- Search & detail --

    private async Task RunSearchAsync()
    {
        var filter = new VisaFilter
        {
            OriginCountry = ResolveOrigin(),
            DestCountry = ResolveDest(),
            Category = SelectedCategory(),
            Requirement = SelectedRequirement(),
            Sponsor = SelectedSponsor(),
            MinDuration = null,
            MaxDuration = _durationCap,
            PayAtAirport = null,
            IncludeProhibited = true,
            GlobalQuery = null
        };

        // Empty-state guard: with NO meaningful filter the dataset is ~40k rows;
        // rendering them all would freeze the UI thread for several seconds.
        // Show a hint instead and let the user narrow first.
        bool hasFilter =
            !string.IsNullOrEmpty(filter.OriginCountry) ||
            !string.IsNullOrEmpty(filter.DestCountry) ||
            filter.Category.HasValue ||
            filter.Requirement.HasValue ||
            filter.Sponsor.HasValue ||
            filter.MinDuration.HasValue ||
            filter.MaxDuration.HasValue ||
            filter.PayAtAirport.HasValue ||
            !string.IsNullOrEmpty(filter.GlobalQuery);

        if (!hasFilter)
        {
            Results.Clear();
            ResultStatus.Text = "Pick a passport, destination, scope, or type a query to begin.";
            ResultCount.Text = string.Empty;
            UpdateBreakdown(new List<VisaRule>());
            UpdateTransitWarning(null);
            HighlightActiveChip();
            RebuildActiveFilters();
            StrengthLabel.Text = string.Empty;
            if (_isCardView) RenderCardView();
            ClearDetailPane();
            return;
        }

        var rows = await AppServices.Filter.QueryAsync(filter);

        rows = _sortKey switch
        {
            "origin" => rows.OrderBy(r => r.OriginCountry).ThenBy(r => r.DestCountry).ToList(),
            "longest" => rows.OrderByDescending(r => r.MaxDuration).ThenBy(r => r.DestCountry).ToList(),
            "cheapest" => rows.OrderBy(r => r.Cost).ThenBy(r => r.DestCountry).ToList(),
            "fresh" => rows.OrderByDescending(r => r.LastVerifiedDate).ToList(),
            _ => rows.OrderBy(r => r.DestCountry).ThenBy(r => r.VisaCategory).ToList()
        };

        // Detach the DataGrid before mutating the bound ObservableCollection.
        // Without this, every Add() fires CollectionChanged and the DataGrid
        // reprocesses each row individually — for ~3k rows this freezes the UI.
        ResultsGrid.ItemsSource = null;
        Results.Clear();
        foreach (var r in rows) Results.Add(r);
        ResultsGrid.ItemsSource = Results;

        ResultStatus.Text = rows.Count == 0 ? "No matching visa rules." : "Visa results";
        ResultCount.Text = $"{rows.Count} record{(rows.Count == 1 ? "" : "s")}";

        UpdateBreakdown(rows);
        UpdateTransitWarning(filter.OriginCountry);
        HighlightActiveChip();
        RebuildActiveFilters();
        UpdatePassportStrength(filter.OriginCountry, rows);
        if (_isCardView) RenderCardView();
        if (!string.IsNullOrEmpty(filter.OriginCountry)) RememberPassport(filter.OriginCountry!);
        ClearDetailPane();
    }

    private void UpdatePassportStrength(string? origin, IList<VisaRule> rows)
    {
        if (string.IsNullOrEmpty(origin))
        {
            StrengthLabel.Text = string.Empty;
            return;
        }
        var open = rows.Count(r => r.Requirement == Requirement.Exempt
                                 || r.Requirement == Requirement.OnArrival
                                 || r.Requirement == Requirement.EVisa);
        var total = rows.Count;
        var rank = open switch
        {
            >= 150 => "★★★★★ Strong",
            >= 100 => "★★★★ Good",
            >= 60 => "★★★ Mid",
            >= 30 => "★★ Restricted",
            _ => "★ Limited"
        };
        StrengthLabel.Text = total == 0 ? string.Empty : $"{rank}  ·  open {open}/{total}";
    }

    private void UpdateBreakdown(IList<VisaRule> rows)
    {
        var byReq = rows
            .GroupBy(r => r.Requirement)
            .ToDictionary(g => g.Key, g => g.Select(r => r.DestCountry).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        int Get(Requirement r) => byReq.TryGetValue(r, out var v) ? v : 0;

        CountExempt.Text     = $"Visa-Free {Get(Requirement.Exempt)}";
        CountOnArrival.Text  = $"On-Arrival {Get(Requirement.OnArrival)}";
        CountEVisa.Text      = $"E-Visa {Get(Requirement.EVisa)}";
        CountRequired.Text   = $"Required {Get(Requirement.Required)}";
        CountProhibited.Text = $"Prohibited {Get(Requirement.Prohibited)}";

        var distinctCountries = rows
            .Select(r => r.DestCountry)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        CountUnique.Text = $"Countries {distinctCountries}";
    }

    private void UpdateTransitWarning(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin))
        {
            TransitBar.IsOpen = false;
            return;
        }
        var warnings = TransitVisaAdvisor.WarningsFor(origin);
        if (warnings.Count == 0)
        {
            TransitBar.IsOpen = false;
            return;
        }
        TransitBar.Title = $"Transit visa warning — {origin} passport";
        TransitBar.Message = string.Join("  ·  ", warnings.Select(w => w.Message));
        TransitBar.Severity = InfoBarSeverity.Warning;
        TransitBar.IsOpen = true;
    }

    private void ResultsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ResultsGrid.SelectedItem is VisaRule r) ShowDetail(r);
    }

    private void ResultsGrid_LoadingRow(object? sender, DataGridRowEventArgs e)
    {
        e.Row.Background = e.Row.DataContext is VisaRule rule && rule.IsProhibited
            ? ProhibitedRowBrush
            : null;
    }

    private void ClearDetailPane()
    {
        DetailPane.Children.Clear();
        DetailPane.Children.Add(new TextBlock
        {
            Text = "Visa Detail",
            Style = (Style)Application.Current.Resources["SubtitleTextBlockStyle"]
        });
        DetailPane.Children.Add(new TextBlock
        {
            Text = "Click a row in the table to see the full visa profile, freshness, document checklist, and pathway hints.",
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap
        });
    }

    private void ShowDetail(VisaRule r)
    {
        DetailPane.Children.Clear();
        DetailPane.Spacing = 14;

        // ---------- HERO CARD ----------
        var routeAccent = RouteAccentColor(r.RouteCode);
        var hero = new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(0)
        };
        var heroGrid = new Grid();
        heroGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(4) });
        heroGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // 4px accent ribbon — same hue as the route badge
        heroGrid.Children.Add(new Border
        {
            Background = new SolidColorBrush(routeAccent),
            CornerRadius = new CornerRadius(14, 14, 0, 0)
        });

        var heroBody = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0, 0),
                EndPoint = new Windows.Foundation.Point(1, 1),
                GradientStops = {
                    new GradientStop { Color = Color.FromArgb(0xFF, 0x2C, 0x5F, 0x6F), Offset = 0 },
                    new GradientStop { Color = Color.FromArgb(0xFF, 0x00, 0x30, 0x49), Offset = 1 },
                }
            },
            CornerRadius = new CornerRadius(0, 0, 14, 14),
            Padding = new Thickness(20, 16, 20, 16)
        };
        var heroContent = new Grid();
        heroContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heroContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titlePanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        FlagUi.AppendTo(titlePanel, r.OriginCountry, 30, 20);
        titlePanel.Children.Add(new TextBlock { Text = r.OriginCountry, FontSize = 22, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = new SolidColorBrush(Colors.White), VerticalAlignment = VerticalAlignment.Center });
        titlePanel.Children.Add(new TextBlock { Text = "➜", FontSize = 32, Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xFC, 0xBF, 0x49)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 2), FontWeight = Microsoft.UI.Text.FontWeights.Bold });
        FlagUi.AppendTo(titlePanel, r.DestCountry, 30, 20);
        titlePanel.Children.Add(new TextBlock { Text = r.DestCountry, FontSize = 22, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = new SolidColorBrush(Colors.White), VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(titlePanel, 0);
        heroContent.Children.Add(titlePanel);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        var editBtn = new Button
        {
            Content = "Edit / Verify",
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            Foreground = new SolidColorBrush(Colors.White),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(12, 6, 12, 6)
        };
        editBtn.Click += async (_, _) => await ShowEditRuleDialog(r);
        actions.Children.Add(editBtn);
        if (r.IsUserEdited)
        {
            var clearBtn = new Button
            {
                Content = "Clear override",
                Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
                Foreground = new SolidColorBrush(Colors.White),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(12, 6, 12, 6)
            };
            clearBtn.Click += async (_, _) =>
            {
                await AppServices.Filter.ClearManualEditAsync(r.Id);
                await RunSearchAsync();
                ShowStatus(InfoBarSeverity.Informational, "Override cleared",
                    "This rule will accept future remote updates.");
            };
            actions.Children.Add(clearBtn);
        }
        Grid.SetColumn(actions, 1);
        heroContent.Children.Add(actions);
        heroBody.Child = heroContent;
        Grid.SetRow(heroBody, 1);
        heroGrid.Children.Add(heroBody);
        hero.Child = heroGrid;
        DetailPane.Children.Add(hero);

        // ---------- CHIP STRIP ----------
        var chipRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        chipRow.Children.Add(BuildChip(r.RequirementDisplay, ChipColor(r.Requirement)));
        chipRow.Children.Add(BuildChip(r.FreshnessLabel, FreshnessColor(r)));
        if (!string.IsNullOrEmpty(r.RouteCode))
            chipRow.Children.Add(BuildChip($"Route {r.RouteCode}", routeAccent));
        chipRow.Children.Add(BuildChip(r.BucketLabel, Color.FromArgb(0xFF, 0x52, 0x52, 0x52)));
        if (r.IsUserEdited)
            chipRow.Children.Add(BuildChip("USER EDIT", Color.FromArgb(0xFF, 0x6A, 0x4C, 0x93)));
        DetailPane.Children.Add(chipRow);

        // ---------- KEY STAT TILES (4-column grid card) ----------
        var statCard = MakeCard();
        var statPanel = new Grid { ColumnSpacing = 14, RowSpacing = 12 };
        for (int i = 0; i < 4; i++)
            statPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        statPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        statPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var stats = new (string label, string value, Color color)[]
        {
            ("MAX STAY",   r.MaxDuration > 0 ? $"{r.MaxDuration} days" : "—", routeAccent),
            ("COST",       r.Cost == 0m ? "Free" : $"${r.Cost:0}", Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B)),
            ("ENTRY",      r.EntryType.ToString(), Color.FromArgb(0xFF, 0x3B, 0x7A, 0xD9)),
            ("SPONSOR",    r.SponsorType.ToString(), Color.FromArgb(0xFF, 0xC9, 0x91, 0x00)),
            ("PAY @ AIRPORT", r.PayAtAirport ? "Yes" : "No", Color.FromArgb(0xFF, 0x6A, 0x4C, 0x93)),
            ("CANCEL",     r.CancellationReq ? "On departure" : "Not required", Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B)),
            ("FRESHNESS",  r.FreshnessLabel, FreshnessColor(r)),
            ("VERIFIED",   r.LastVerifiedDate.ToString("yyyy-MM-dd"), Color.FromArgb(0xFF, 0x52, 0x52, 0x5B)),
        };
        for (int i = 0; i < stats.Length; i++)
        {
            var (label, value, color) = stats[i];
            var tile = BuildDetailStatTile(label, value, color);
            Grid.SetColumn(tile, i % 4);
            Grid.SetRow(tile, i / 4);
            statPanel.Children.Add(tile);
        }
        statCard.Child = statPanel;
        DetailPane.Children.Add(statCard);

        // ---------- PROCESSING CARD (highlighted, has long text) ----------
        if (!string.IsNullOrWhiteSpace(r.ProcessingTime))
        {
            var procCard = MakeCard(accent: Color.FromArgb(0xFF, 0xFC, 0xBF, 0x49));
            var procStack = new StackPanel { Spacing = 4 };
            procStack.Children.Add(new TextBlock { Text = "PROCESSING TIME", FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, CharacterSpacing = 200, Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xB8, 0x86, 0x0B)) });
            procStack.Children.Add(new TextBlock { Text = r.ProcessingTime, FontSize = 14, TextWrapping = TextWrapping.Wrap });
            procCard.Child = procStack;
            DetailPane.Children.Add(procCard);
        }

        // ---------- NOTES CARD ----------
        if (!string.IsNullOrWhiteSpace(r.Notes))
        {
            var notesCard = MakeCard(accent: routeAccent);
            var notesStack = new StackPanel { Spacing = 6 };
            notesStack.Children.Add(new TextBlock { Text = "ROUTE NOTES", FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, CharacterSpacing = 200, Foreground = new SolidColorBrush(routeAccent) });
            notesStack.Children.Add(new TextBlock { Text = r.Notes, FontSize = 13, TextWrapping = TextWrapping.Wrap });
            notesCard.Child = notesStack;
            DetailPane.Children.Add(notesCard);
        }

        // ---------- DOCUMENT CHECKLIST CARD ----------
        var docCard = MakeCard(accent: Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B));
        var docStack = new StackPanel { Spacing = 4 };
        docStack.Children.Add(new TextBlock { Text = "DOCUMENT CHECKLIST", FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, CharacterSpacing = 200, Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B)), Margin = new Thickness(0, 0, 0, 4) });
        foreach (var item in DocumentChecklist.Build(r))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            row.Children.Add(new TextBlock { Text = "✓", Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B)), FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Top });
            row.Children.Add(new TextBlock { Text = item, FontSize = 13, TextWrapping = TextWrapping.Wrap });
            docStack.Children.Add(row);
        }
        docCard.Child = docStack;
        DetailPane.Children.Add(docCard);

        // ---------- TRANSIT WARNINGS ----------
        var warns = TransitVisaAdvisor.WarningsFor(r.OriginCountry);
        if (warns.Count > 0)
        {
            foreach (var w in warns)
            {
                DetailPane.Children.Add(new InfoBar
                {
                    IsOpen = true,
                    IsClosable = false,
                    Severity = InfoBarSeverity.Warning,
                    Title = $"Airport transit — {w.TransitCountry}",
                    Message = w.Message
                });
            }
        }

        // ---------- SOURCE FOOTER ----------
        if (!string.IsNullOrWhiteSpace(r.SourceUrl))
        {
            var srcCard = new Border
            {
                Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8, 12, 8)
            };
            var srcStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            srcStack.Children.Add(new FontIcon { Glyph = "", FontSize = 13, Foreground = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"], VerticalAlignment = VerticalAlignment.Center });
            srcStack.Children.Add(new TextBlock { Text = "Source: " + r.SourceUrl, FontSize = 11, Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"], VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            srcCard.Child = srcStack;
            DetailPane.Children.Add(srcCard);
        }
    }

    private static Color RouteAccentColor(string routeCode) => routeCode switch
    {
        "A" => Color.FromArgb(0xFF, 0xD6, 0x28, 0x28),  // emergency red
        "B" => Color.FromArgb(0xFF, 0x3B, 0x7A, 0xD9),  // visit blue
        "C" => Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B),  // VOA green
        "D" => Color.FromArgb(0xFF, 0xC9, 0x91, 0x00),  // ordinary gold
        "E" => Color.FromArgb(0xFF, 0x6A, 0x4C, 0x93),  // work purple
        "K1" => Color.FromArgb(0xFF, 0xFC, 0xBF, 0x49),
        "K2" => Color.FromArgb(0xFF, 0xF7, 0x7F, 0x00),
        _   => Color.FromArgb(0xFF, 0x52, 0x52, 0x5B),
    };

    private static Border MakeCard(Color? accent = null)
    {
        var border = new Border
        {
            Background = (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"],
            BorderBrush = accent.HasValue
                ? new SolidColorBrush(Color.FromArgb(0x55, accent.Value.R, accent.Value.G, accent.Value.B))
                : (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 14, 16, 14)
        };
        return border;
    }

    private static FrameworkElement BuildDetailStatTile(string label, string value, Color accent)
    {
        var sp = new StackPanel { Spacing = 2 };
        sp.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 10,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            CharacterSpacing = 200,
            Foreground = new SolidColorBrush(Color.FromArgb(0xFF, accent.R, accent.G, accent.B))
        });
        sp.Children.Add(new TextBlock
        {
            Text = value,
            FontSize = 17,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });
        return sp;
    }

    private async void OnAddRule_Click(object sender, RoutedEventArgs e) => await ShowAddRuleDialog();

    private async Task ShowAddRuleDialog()
    {
        var dialog = new ContentDialog
        {
            Title = "Add visa rule — full detail",
            PrimaryButtonText = "Save rule",
            SecondaryButtonText = "Cancel",
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = this.XamlRoot,
            RequestedTheme = (this.XamlRoot?.Content as FrameworkElement)?.ActualTheme ?? this.ActualTheme
        };

        // ----- helpers -----
        TextBox MkText(string header, string? placeholder = null, bool multi = false, int minH = 0)
        {
            var tb = new TextBox
            {
                Header = header,
                PlaceholderText = placeholder ?? string.Empty,
                AcceptsReturn = multi,
                TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            if (multi && minH > 0) tb.MinHeight = minH;
            return tb;
        }
        ComboBox MkYesNo(string header, string defaultVal = "No")
        {
            return new ComboBox
            {
                Header = header,
                ItemsSource = new[] { "Yes", "No", "N/A" },
                SelectedItem = defaultVal,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
        }
        Expander MkExpander(string header, bool open, FrameworkElement content)
        {
            var inner = new StackPanel { Spacing = 10, Padding = new Thickness(4, 4, 4, 8) };
            inner.Children.Add(content);

            var accent = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"];
            var accentSecondary = (Brush)Application.Current.Resources["AccentTextFillColorSecondaryBrush"];
            var headerPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center
            };

            string numPart = header;
            string titlePart = string.Empty;
            int dotIdx = header.IndexOf('.');
            if (dotIdx > 0 && dotIdx < header.Length - 1)
            {
                numPart = header.Substring(0, dotIdx + 1);
                titlePart = header.Substring(dotIdx + 1).TrimStart();
            }

            headerPanel.Children.Add(new TextBlock
            {
                Text = numPart,
                Foreground = accent,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                FontSize = 15,
                VerticalAlignment = VerticalAlignment.Center
            });
            if (!string.IsNullOrEmpty(titlePart))
            {
                headerPanel.Children.Add(new TextBlock
                {
                    Text = titlePart,
                    Foreground = accentSecondary,
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    FontSize = 15,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            return new Expander
            {
                Header = headerPanel,
                IsExpanded = open,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = inner
            };
        }
        Grid TwoCol(FrameworkElement a, FrameworkElement b)
        {
            var g = new Grid { ColumnSpacing = 12 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(a, 0); Grid.SetColumn(b, 1);
            g.Children.Add(a); g.Children.Add(b);
            return g;
        }

        // ----- 1. IDENTIFICATION -----
        var allCountries = _origins.Concat(_dests).Distinct().OrderBy(c => c).ToList();
        AutoSuggestBox MkCountryBox(string header, string seed)
        {
            var box = new AutoSuggestBox
            {
                Header = header,
                PlaceholderText = "Type a country",
                QueryIcon = new SymbolIcon(Symbol.Find),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Text = seed
            };
            box.TextChanged += (s, args) =>
            {
                if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
                s.ItemsSource = string.IsNullOrWhiteSpace(s.Text)
                    ? allCountries.Take(20).ToList()
                    : allCountries.Where(c => c.Contains(s.Text, StringComparison.OrdinalIgnoreCase)).Take(20).ToList();
            };
            box.SuggestionChosen += (s, args) => { if (args.SelectedItem is string c) s.Text = c; };
            return box;
        }
        var originBox = MkCountryBox("Passport", ResolveOrigin() ?? string.Empty);
        var destBox   = MkCountryBox("Destination",       ResolveDest() ?? string.Empty);
        // Legacy enum field — kept for DB compat; the user-facing route is the
        // "Route letter / name" pair below. Default Tourist; auto-mapped to
        // Work/Business/HighSkilled/Residency by route selection (see handler).
        var catCombo  = new ComboBox { Header = "Category (DB key)", ItemsSource = Enum.GetNames<VisaCategory>(), SelectedItem = VisaCategory.Tourist.ToString(), HorizontalAlignment = HorizontalAlignment.Stretch };
        var reqCombo  = new ComboBox { Header = "Requirement",   ItemsSource = Enum.GetNames<Requirement>(),  SelectedItem = Requirement.Required.ToString(),  HorizontalAlignment = HorizontalAlignment.Stretch };
        var idStack = new StackPanel { Spacing = 10 };
        idStack.Children.Add(TwoCol(originBox, destBox));
        idStack.Children.Add(TwoCol(catCombo, reqCombo));

        // ----- 2. ROUTE TAG -----
        var routeLetter = new ComboBox { Header = "Route letter (optional)", ItemsSource = new[] { "(none)", "A", "B", "C", "D", "E", "F" }, SelectedItem = "(none)", HorizontalAlignment = HorizontalAlignment.Stretch };
        var routeName   = MkText("Route name / visa label",
            "e.g. ELECTRONIC EMERGENCY VISA");
        // When user picks a route letter, auto-select the matching legacy
        // VisaCategory so DB keys stay aligned without a second click.
        routeLetter.SelectionChanged += (_, _) =>
        {
            var mapped = (routeLetter.SelectedItem as string) switch
            {
                "A" => VisaCategory.Work,
                "B" => VisaCategory.Business,
                "C" => VisaCategory.Tourist,
                "D" => VisaCategory.HighSkilled,
                "E" => VisaCategory.Residency,
                _   => (VisaCategory?)null
            };
            if (mapped.HasValue) catCombo.SelectedItem = mapped.Value.ToString();
        };
        var routeStack = new StackPanel { Spacing = 10 };
        routeStack.Children.Add(TwoCol(routeLetter, routeName));

        // ----- 3. DURATION & VALIDITY -----
        var durBox   = new NumberBox { Header = "Time allowed per visit (days)", Value = 30, Minimum = 0, Maximum = 3650, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, HorizontalAlignment = HorizontalAlignment.Stretch };
        var entryCombo = new ComboBox { Header = "Number of entries", ItemsSource = Enum.GetNames<EntryType>(), SelectedItem = EntryType.Single.ToString(), HorizontalAlignment = HorizontalAlignment.Stretch };
        var validityBox = MkText("Max duration / validity (free text)",
            "e.g. 'Visa approval letter must be used within 60 days from date of issue. Stay 60 days from entry.'", multi: true, minH: 60);
        var canExt   = MkYesNo("Can visa/WP be extended?");
        var canExtIn = MkYesNo("Can visa/WP be extended IN-COUNTRY?");
        var maxAmount = MkText("Max amount requested in 12-month / calendar year", "e.g. Unlimited / 4 per year");
        var durStack = new StackPanel { Spacing = 10 };
        durStack.Children.Add(TwoCol(durBox, entryCombo));
        durStack.Children.Add(validityBox);
        durStack.Children.Add(TwoCol(canExt, canExtIn));
        durStack.Children.Add(maxAmount);

        // ----- 4. ACTIVITIES + SPONSOR -----
        var actLabels = new[] {
            "Hands-on Work", "Receive Classroom Training", "OJT", "Provide Training",
            "Attend Business Meetings", "Technical Advice"
        };
        var actChecks = actLabels.Select(l => new CheckBox { Content = l }).ToArray();
        var actGrid = new Grid { ColumnSpacing = 8, RowSpacing = 4 };
        actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int k = 0; k < actChecks.Length; k++)
        {
            if (actGrid.RowDefinitions.Count <= k / 2)
                actGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(actChecks[k], k / 2);
            Grid.SetColumn(actChecks[k], k % 2);
            actGrid.Children.Add(actChecks[k]);
        }
        var sponCombo = new ComboBox { Header = "Sponsor type (enum)", ItemsSource = Enum.GetNames<SponsorType>(), SelectedItem = SponsorType.Self.ToString(), HorizontalAlignment = HorizontalAlignment.Stretch };
        var sponDesc  = MkText("Sponsor description (free text)",
            "e.g. 'Employer or End Customer', 'No sponsorship required'");
        var actStack = new StackPanel { Spacing = 10 };
        actStack.Children.Add(new TextBlock
        {
            Text = "Allowed activities",
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 13,
            Foreground = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"]
        });
        actStack.Children.Add(actGrid);
        actStack.Children.Add(TwoCol(sponCombo, sponDesc));

        // ----- 5. LOGISTICS -----
        var procBox  = MkText("Processing time", "e.g. '2-3 weeks' or '1 business day'");
        var costBox  = new NumberBox { Header = "Cost (USD)", Value = 0, Minimum = 0, Maximum = 100000, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, HorizontalAlignment = HorizontalAlignment.Stretch };
        var postMob  = MkText("How to apply / on arrival",
            "e.g. 'Travel with the approval letter and present it at the airport...'", multi: true, minH: 80);
        var payCheck = new CheckBox { Content = "Pay at airport" };
        var logStack = new StackPanel { Spacing = 10 };
        logStack.Children.Add(TwoCol(procBox, costBox));
        logStack.Children.Add(postMob);
        logStack.Children.Add(payCheck);

        // ----- 6. CAVEATS -----
        var caveatsBox = MkText("Caveats", "e.g. 'Passport must NOT contain Israeli stamp/visa. Kurdistan Region requires a separate KRG visa.'", multi: true, minH: 80);

        // ----- 7. RESOURCE CONSIDERATIONS (NATIONALITIES) -----
        var voaList   = MkText("VOA / exempt citizens",      "e.g. 'None' or list of nationalities", multi: true, minH: 60);
        var hostList  = MkText("Can be processed in host country", "e.g. 'All non-VOA countries' or specifics", multi: true, minH: 60);
        var consBox   = MkText("Consular visa required",     "e.g. 'None'");
        var restrBox  = MkText("Restricted citizenships",    "e.g. 'Afghanistan, Bangladesh — longer processing'");
        var prohBox   = MkText("Prohibited citizenships",    "e.g. 'Israel'");
        var nationsStack = new StackPanel { Spacing = 10 };
        nationsStack.Children.Add(voaList);
        nationsStack.Children.Add(hostList);
        nationsStack.Children.Add(TwoCol(consBox, restrBox));
        nationsStack.Children.Add(prohBox);

        // ----- 8. EMPLOYER REQUIREMENTS -----
        var quotaBox       = MkText("Quota",        "e.g. 'Yes' / 'None'");
        var ratioBox       = MkText("Ratio",        "e.g. '4 Iraqi : 1 Expat' / 'None'");
        var contractualBox = MkText("Contractual",  "e.g. 'Local labour contract required'");
        var otherPlanBox   = MkText("Other planning notes", "e.g. 'None'");
        var entStack = new StackPanel { Spacing = 10 };
        entStack.Children.Add(TwoCol(quotaBox, ratioBox));
        entStack.Children.Add(TwoCol(contractualBox, otherPlanBox));

        // ----- 9. DOCUMENT CHECKLIST -----
        var empDocs  = MkText("Traveler documents",
            "List one per line — e.g.\n1. Passport copy (6+ months validity, 2 blank pages)\n2. Photo white background", multi: true, minH: 100);
        var corpDocs = MkText("Sponsor documents",
            "e.g.\n1. Invitation letter\n2. Company registration copy", multi: true, minH: 80);
        var docStack = new StackPanel { Spacing = 10 };
        docStack.Children.Add(empDocs);
        docStack.Children.Add(corpDocs);

        // ----- 10. WP/VISA CANCELLATION -----
        var cancelCheck = new CheckBox { Content = "Cancellation / exit visa required" };
        var cancCircums = MkText("Circumstances for cancellation",
            "e.g. 'Only on overstay. Exit visa allows 10 days to depart.'", multi: true, minH: 60);
        var cancSteps   = MkText("Steps to be taken",
            "e.g.\n1. Original passport\n2. Customer support letter\n3. Apply to Immigration", multi: true, minH: 80);
        var cancStack = new StackPanel { Spacing = 10 };
        cancStack.Children.Add(cancelCheck);
        cancStack.Children.Add(cancCircums);
        cancStack.Children.Add(cancSteps);

        // ----- 11. METADATA -----
        var sourceBox = MkText("Source URL (optional)", "e.g. official MoFA page");
        var updatedPicker = new CalendarDatePicker { Header = "Date last updated", Date = DateTimeOffset.UtcNow, HorizontalAlignment = HorizontalAlignment.Stretch };
        var metaStack = new StackPanel { Spacing = 10 };
        metaStack.Children.Add(sourceBox);
        metaStack.Children.Add(updatedPicker);

        // ----- assemble -----
        var sp = new StackPanel { Spacing = 10, Width = 760 };
        sp.Children.Add(MkExpander("1. Identification",                  true,  idStack));
        sp.Children.Add(MkExpander("2. Route tag (optional letter + name)", false, routeStack));
        sp.Children.Add(MkExpander("3. Duration & validity",             true,  durStack));
        sp.Children.Add(MkExpander("4. Allowed activities + sponsor",    true,  actStack));
        sp.Children.Add(MkExpander("5. Logistics — processing, cost, arrival", true, logStack));
        sp.Children.Add(MkExpander("6. Caveats",                         false, caveatsBox));
        sp.Children.Add(MkExpander("7. Resource considerations (nationalities)", false, nationsStack));
        sp.Children.Add(MkExpander("8. Employer requirements (quota, ratio, contract)", false, entStack));
        sp.Children.Add(MkExpander("9. Document checklist",              false, docStack));
        sp.Children.Add(MkExpander("10. Cancellation / overstay",        false, cancStack));
        sp.Children.Add(MkExpander("11. Metadata",                       false, metaStack));
        sp.Children.Add(new TextBlock
        {
            Text = "This rule is saved as your manual edit and won't be overwritten by remote updates. Fields you leave blank are omitted from the briefing. The visa Notes are composed automatically from every section you fill in.",
            FontSize = 11, Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0)
        });

        dialog.Resources["ContentDialogMinWidth"] = 800.0;
        dialog.Resources["ContentDialogMaxWidth"] = 880.0;
        dialog.Content = new ScrollViewer
        {
            Content = sp,
            MaxHeight = 720,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary) return;

        var origin = (originBox.Text ?? string.Empty).Trim();
        var dest   = (destBox.Text   ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(origin) || string.IsNullOrEmpty(dest))
        {
            ShowStatus(InfoBarSeverity.Warning, "Missing fields", "Passport and Destination are required.");
            return;
        }
        if (string.Equals(origin, dest, StringComparison.OrdinalIgnoreCase))
        {
            ShowStatus(InfoBarSeverity.Warning, "Same origin and destination", "Pick different countries.");
            return;
        }

        // ----- compose Notes in matrix-section format -----
        var n = new System.Text.StringBuilder();
        void Section(string label, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            if (n.Length > 0) n.AppendLine();
            n.AppendLine(label);
            n.AppendLine(value.Trim());
        }

        // Optional route tag header line
        var letter = (string)routeLetter.SelectedItem;
        var rname  = routeName.Text?.Trim() ?? string.Empty;
        var costVal = double.IsNaN(costBox.Value) ? 0m : (decimal)costBox.Value;
        if (letter != "(none)" || !string.IsNullOrWhiteSpace(rname))
        {
            string header;
            if (letter != "(none)" && !string.IsNullOrWhiteSpace(rname))
                header = $"ROUTE {letter}  —  {rname.ToUpperInvariant()}  (${costVal:0})";
            else if (letter != "(none)")
                header = $"ROUTE {letter}  (${costVal:0})";
            else
                header = $"{rname.ToUpperInvariant()}  (${costVal:0})";
            n.AppendLine("==============================================");
            n.AppendLine(header);
            n.AppendLine("==============================================");
        }

        Section("SPONSOR", string.IsNullOrWhiteSpace(sponDesc.Text) ? sponCombo.SelectedItem?.ToString() : sponDesc.Text);
        var pickedActs = actChecks.Where(c => c.IsChecked == true).Select(c => (string)c.Content).ToArray();
        if (pickedActs.Length > 0) Section("ALLOWED ACTIVITIES", string.Join(", ", pickedActs) + ".");

        Section("MAX DURATION / VALIDITY", validityBox.Text);
        var durVal = double.IsNaN(durBox.Value) ? 0 : (int)durBox.Value;
        if (durVal > 0) Section("TIME ALLOWED PER VISIT", $"{durVal} days.");
        Section("PROCESSING TIME", procBox.Text);
        Section("NUMBER OF ENTRIES", entryCombo.SelectedItem?.ToString());
        Section("CAN VISA/WP BE EXTENDED?", (string)canExt.SelectedItem);
        Section("CAN VISA/WP BE EXTENDED IN COUNTRY?", (string)canExtIn.SelectedItem);
        Section("MAX AMOUNT REQUESTED IN 12-MONTH PERIOD OR CALENDAR YEAR", maxAmount.Text);
        Section("HOW TO APPLY / ON ARRIVAL", postMob.Text);
        if (costVal > 0) Section("COST", $"USD {costVal:0}.");
        Section("CAVEATS", caveatsBox.Text);

        Section("VOA / EXEMPT CITIZENS", voaList.Text);
        Section("CAN BE PROCESSED IN HOST COUNTRY", hostList.Text);
        Section("CONSULAR VISA REQUIRED", consBox.Text);
        Section("RESTRICTED CITIZENSHIPS", restrBox.Text);
        Section("PROHIBITED CITIZENSHIPS", prohBox.Text);

        Section("QUOTA", quotaBox.Text);
        Section("RATIO", ratioBox.Text);
        Section("CONTRACTUAL", contractualBox.Text);
        Section("OTHER PLANNING", otherPlanBox.Text);

        Section("DOCUMENT CHECKLIST — TRAVELER", empDocs.Text);
        Section("DOCUMENT CHECKLIST — SPONSOR", corpDocs.Text);

        if (cancelCheck.IsChecked == true || !string.IsNullOrWhiteSpace(cancCircums.Text) || !string.IsNullOrWhiteSpace(cancSteps.Text))
        {
            Section("WP/VISA CANCELLATION", cancelCheck.IsChecked == true ? "Required." : "Not required by default.");
            Section("CIRCUMSTANCES FOR CANCELLATION", cancCircums.Text);
            Section("STEPS TO BE TAKEN", cancSteps.Text);
        }

        if (updatedPicker.Date.HasValue)
            Section("DATE LAST UPDATED", updatedPicker.Date.Value.ToString("yyyy-MM-dd"));

        var composedNotes = n.ToString().TrimEnd();

        var rule = new VisaRule
        {
            OriginCountry = origin,
            DestCountry = dest,
            VisaCategory = ParseEnumOr(catCombo.SelectedItem, VisaCategory.Tourist),
            Requirement  = ParseEnumOr(reqCombo.SelectedItem, Requirement.EVisa),
            MaxDuration  = durVal,
            EntryType    = ParseEnumOr(entryCombo.SelectedItem, EntryType.Single),
            SponsorType  = ParseEnumOr(sponCombo.SelectedItem, SponsorType.None),
            Cost         = costVal,
            PayAtAirport = payCheck.IsChecked == true,
            CancellationReq = cancelCheck.IsChecked == true,
            ProcessingTime  = procBox.Text?.Trim() ?? string.Empty,
            SourceUrl       = sourceBox.Text?.Trim() ?? string.Empty,
            Notes           = composedNotes,
            LastVerifiedDate = updatedPicker.Date.HasValue ? updatedPicker.Date.Value.UtcDateTime : DateTime.UtcNow,
            IsUserEdited = true
        };

        try
        {
            var newId = await AppServices.Filter.InsertRuleAsync(rule);
            _origins = await AppServices.Filter.GetOriginCountriesAsync();
            _dests   = await AppServices.Filter.GetDestCountriesAsync();
            ShowStatus(InfoBarSeverity.Success, "Rule added",
                $"#{newId}: {origin} → {dest} ({rule.VisaCategory}, {rule.RequirementDisplay}). Saved with full detail.");
            OriginBox.Text = origin;
            DestBox.Text   = dest;
            await RunSearchAsync();
        }
        catch (InvalidOperationException ex)
        {
            ShowStatus(InfoBarSeverity.Error, "Duplicate", ex.Message);
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, "Insert failed", ex.Message);
        }
    }

    private async Task ShowEditRuleDialog(VisaRule rule)
    {
        var dialog = new ContentDialog
        {
            Title = $"Edit rule — {rule.OriginCountry} → {rule.DestCountry}",
            PrimaryButtonText = "Save (mark verified)",
            SecondaryButtonText = "Cancel",
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = this.XamlRoot,
            RequestedTheme = (this.XamlRoot?.Content as FrameworkElement)?.ActualTheme ?? this.ActualTheme
        };

        var reqCombo = new ComboBox
        {
            Header = "Requirement",
            ItemsSource = Enum.GetNames<Requirement>(),
            SelectedItem = rule.Requirement.ToString(),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var durBox = new NumberBox
        {
            Header = "Max duration (days)",
            Value = rule.MaxDuration,
            Minimum = 0,
            Maximum = 3650,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact
        };
        var entryCombo = new ComboBox
        {
            Header = "Entry type",
            ItemsSource = Enum.GetNames<EntryType>(),
            SelectedItem = rule.EntryType.ToString(),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var sponCombo = new ComboBox
        {
            Header = "Sponsor type",
            ItemsSource = Enum.GetNames<SponsorType>(),
            SelectedItem = rule.SponsorType.ToString(),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var costBox = new NumberBox
        {
            Header = "Cost (USD, 0 if unknown)",
            Value = (double)rule.Cost,
            Minimum = 0,
            Maximum = 100000,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact
        };
        var procBox = new TextBox { Header = "Processing time (e.g. '5 working days')", Text = rule.ProcessingTime };
        var payCheck = new CheckBox { Content = "Pay at airport", IsChecked = rule.PayAtAirport };
        var cancelCheck = new CheckBox { Content = "Cancellation/exit clearance required", IsChecked = rule.CancellationReq };
        var sourceBox = new TextBox { Header = "Source URL (optional)", Text = rule.SourceUrl };
        var notesBox = new TextBox
        {
            Header = "Notes",
            Text = rule.Notes,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 80
        };
        var hint = new TextBlock
        {
            Text = "Saving marks this rule as user-edited. Future auto-updates will skip it. Use 'Clear override' on the detail pane to release it back to remote.",
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap
        };

        var sp = new StackPanel { Spacing = 10, MinWidth = 420 };
        sp.Children.Add(reqCombo);
        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(durBox, 0); Grid.SetColumn(entryCombo, 1);
        row.Children.Add(durBox); row.Children.Add(entryCombo);
        sp.Children.Add(row);
        var row2 = new Grid { ColumnSpacing = 10 };
        row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(sponCombo, 0); Grid.SetColumn(costBox, 1);
        row2.Children.Add(sponCombo); row2.Children.Add(costBox);
        sp.Children.Add(row2);
        sp.Children.Add(procBox);
        var checks = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        checks.Children.Add(payCheck);
        checks.Children.Add(cancelCheck);
        sp.Children.Add(checks);
        sp.Children.Add(sourceBox);
        sp.Children.Add(notesBox);
        sp.Children.Add(hint);
        dialog.Content = new ScrollViewer { Content = sp, MaxHeight = 540 };

        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary) return;

        rule.Requirement = ParseEnumOr(reqCombo.SelectedItem, rule.Requirement);
        rule.MaxDuration = double.IsNaN(durBox.Value) ? 0 : (int)durBox.Value;
        rule.EntryType = ParseEnumOr(entryCombo.SelectedItem, rule.EntryType);
        rule.SponsorType = ParseEnumOr(sponCombo.SelectedItem, rule.SponsorType);
        rule.Cost = double.IsNaN(costBox.Value) ? 0m : (decimal)costBox.Value;
        rule.PayAtAirport = payCheck.IsChecked == true;
        rule.CancellationReq = cancelCheck.IsChecked == true;
        rule.ProcessingTime = procBox.Text?.Trim() ?? string.Empty;
        rule.SourceUrl = sourceBox.Text?.Trim() ?? string.Empty;
        rule.Notes = notesBox.Text?.Trim() ?? string.Empty;
        rule.LastVerifiedDate = DateTime.UtcNow;
        rule.IsUserEdited = true;

        try
        {
            await AppServices.Filter.SaveManualEditAsync(rule);
            ShowStatus(InfoBarSeverity.Success, "Rule saved",
                $"Marked as user-edit and stamped {DateTime.UtcNow:yyyy-MM-dd}.");
            await RunSearchAsync();
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, "Save failed", ex.Message);
        }
    }

    private static Border BuildChip(string text, Color bg) => new()
    {
        Background = new SolidColorBrush(bg),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(10, 4, 10, 4),
        HorizontalAlignment = HorizontalAlignment.Left,
        Child = new TextBlock { Text = text, Foreground = new SolidColorBrush(Colors.White), FontSize = 11 }
    };

    private static Color ChipColor(Requirement req) => req switch
    {
        Requirement.Exempt => Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B),
        Requirement.OnArrival => Color.FromArgb(0xFF, 0xFF, 0x9A, 0x86),
        Requirement.EVisa => Color.FromArgb(0xFF, 0xB8, 0x5B, 0x00),
        Requirement.Required => Color.FromArgb(0xFF, 0x60, 0xB5, 0xFF),
        _ => Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B)
    };

    private static Color FreshnessColor(VisaRule r) => r.FreshnessLabel switch
    {
        "Fresh" => Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B),
        "Recent" => Color.FromArgb(0xFF, 0x3B, 0x7A, 0xD9),
        "Aging" => Color.FromArgb(0xFF, 0xC9, 0x91, 0x00),
        "Stale" => Color.FromArgb(0xFF, 0xCB, 0x6A, 0x2A),
        _ => Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B)
    };

    private static Grid KV(string label, string value)
    {
        var g = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var l = new TextBlock
        {
            Text = label,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 13,
            Foreground = (Brush)Application.Current.Resources["AccentTextFillColorSecondaryBrush"]
        };
        var v = new TextBlock
        {
            Text = value,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13,
            Foreground = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"]
        };
        Grid.SetColumn(l, 0); Grid.SetColumn(v, 1);
        g.Children.Add(l); g.Children.Add(v);
        return g;
    }

    // Defensive enum parse — ComboBox.SelectedItem can be null or an unexpected
    // type when the dialog re-opens with stale state; fall back rather than crash.
    private static T ParseEnumOr<T>(object? selected, T fallback) where T : struct, Enum
    {
        if (selected is string s && Enum.TryParse<T>(s, out var v)) return v;
        return fallback;
    }

    private void ShowStatus(InfoBarSeverity sev, string title, string message)
    {
        StatusBar.Severity = sev;
        StatusBar.Title = title;
        StatusBar.Message = message;
        StatusBar.IsOpen = true;
    }

    // -------- Duration dropdown --------

    private async void OnDurationAny_Click(object sender, RoutedEventArgs e) { await ApplyDurationAsync(null); }
    private async void OnDuration30_Click(object sender, RoutedEventArgs e)  { await ApplyDurationAsync(30); }
    private async void OnDuration90_Click(object sender, RoutedEventArgs e)  { await ApplyDurationAsync(90); }
    private async void OnDuration180_Click(object sender, RoutedEventArgs e) { await ApplyDurationAsync(180); }

    private async Task ApplyDurationAsync(int? cap)
    {
        _durationCap = cap;
        DurationLabel.Text = cap.HasValue ? $"≤ {cap.Value} days" : "Any duration";
        await RunSearchAsync();
    }

}
