using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using VisaAtlas.Models;
using VisaAtlas.Services;

namespace VisaAtlas.Pages;

public sealed partial class HomePage : Page
{
    private bool _mapReady = false;
    private Dictionary<string, string>? _pendingMapPayload;

    public HomePage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    public class StatCard
    {
        public string Label { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public string Sub { get; set; } = string.Empty;
        public Brush Brush { get; set; } = new SolidColorBrush(Colors.Gray);
    }

    public class TopDest
    {
        public string DestCountry { get; set; } = string.Empty;
        public string DestFlagPath => CountryFlags.ImagePath(DestCountry);
        public string RequirementDisplay { get; set; } = string.Empty;
        public string DurationDisplay { get; set; } = string.Empty;
        public Brush ChipBrush { get; set; } = new SolidColorBrush(Colors.Gray);
    }

    public class PersonTile
    {
        public string FullName { get; set; } = string.Empty;
        public string Nationality { get; set; } = string.Empty;
        public string FlagPath => CountryFlags.ImagePath(Nationality);
        public string Detail { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public Brush StatusBrush { get; set; } = new SolidColorBrush(Colors.Gray);
    }

    public class AlertVm
    {
        public string Severity { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string Due { get; set; } = string.Empty;
        public Brush Bg { get; set; } = new SolidColorBrush(Colors.Gray);
        public string MuteKey { get; set; } = string.Empty;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var origins = await AppServices.Filter.GetOriginCountriesAsync();
        QuickPassportCombo.ItemsSource = origins;
        var defaultOrigin = AppSettings.Get("DefaultOrigin");
        if (defaultOrigin != null && origins.Contains(defaultOrigin))
            QuickPassportCombo.SelectedItem = defaultOrigin;
        _ = InitializeMapAsync();
        SearchFrame.Navigate(typeof(SearchPage));
        StartHeroPlaneAnimation();
        BuildPassportTicker(origins);
        await Refresh();

        // Best-effort auto-check (only if user opted in AND last check was >24h ago).
        if (AppSettings.Get("AutoCheckUpdates") == "true")
        {
            var last = AppServices.Updates.LastCheck;
            if (!last.HasValue || (DateTime.UtcNow - last.Value).TotalHours > 24)
            {
                try
                {
                    var outcome = await AppServices.Updates.CheckAndApplyAsync();
                    if (outcome.Success && outcome.Inserted + outcome.Updated > 0)
                        await Refresh();
                }
                catch { /* silent — manual button still available */ }
            }
        }
    }

    private async void QuickPassportCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (QuickPassportCombo.SelectedItem is string s)
        {
            AppSettings.Set("DefaultOrigin", s);
            await Refresh();
        }
    }

    private async Task Refresh()
    {
        var origin = QuickPassportCombo.SelectedItem as string ?? AppSettings.Get("DefaultOrigin");
        if (string.IsNullOrEmpty(origin))
        {
            HeroPassportText.Text = "Pick a default passport in Settings";
            HeroSubtext.Text = "Set your passport to see passport-strength stats and personalised tips.";
            PushMapPayload(string.Empty, new Dictionary<string, string>());
        }
        else
        {
            var rules = await AppServices.Filter.QueryAsync(new VisaFilter
            {
                OriginCountry = origin,
                Category = VisaCategory.Tourist
            });

            // Build map payload — destination -> requirement
            var mapPayload = new Dictionary<string, string>();
            foreach (var r in rules)
                mapPayload[r.DestCountry] = r.Requirement.ToString();
            PushMapPayload(origin, mapPayload);

            var exempt = rules.Count(r => r.Requirement == Requirement.Exempt);
            var voa = rules.Count(r => r.Requirement == Requirement.OnArrival);
            var evisa = rules.Count(r => r.Requirement == Requirement.EVisa);
            var openDoor = exempt + voa + evisa;
            var total = rules.Count;

            HeroPassportText.Text = $"{origin} passport";
            var flagPath = CountryFlags.ImagePath(origin);
            HeroFlag.Source = string.IsNullOrEmpty(flagPath) ? null : new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(flagPath));
            HeroSubtext.Text = total > 0
                ? $"Open access to {openDoor} of {total} destinations ({(openDoor * 100 / Math.Max(1, total))}%)."
                : "No data found for this passport.";
        }
    }

    private static Brush ChipFor(Requirement req) => req switch
    {
        Requirement.Exempt => new SolidColorBrush(Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B)),
        Requirement.OnArrival => new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0x9A, 0x86)),
        Requirement.EVisa => new SolidColorBrush(Color.FromArgb(0xFF, 0xB8, 0x5B, 0x00)),
        Requirement.Required => new SolidColorBrush(Color.FromArgb(0xFF, 0x60, 0xB5, 0xFF)),
        _ => new SolidColorBrush(Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B))
    };

    private static Brush StatusBrushFor(string status) => status switch
    {
        "Valid" => new SolidColorBrush(Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B)),
        "Renew Soon" => new SolidColorBrush(Color.FromArgb(0xFF, 0xC9, 0x91, 0x00)),
        "EXPIRING SOON" or "EXPIRED" => new SolidColorBrush(Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B)),
        _ => new SolidColorBrush(Color.FromArgb(0xFF, 0x6B, 0x6B, 0x6B))
    };

    private static Brush SeverityBrush(AlertSeverity s) => s switch
    {
        AlertSeverity.Critical => new SolidColorBrush(Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B)),
        AlertSeverity.Warning => new SolidColorBrush(Color.FromArgb(0xFF, 0xC9, 0x91, 0x00)),
        _ => new SolidColorBrush(Color.FromArgb(0xFF, 0x3B, 0x7A, 0xD9))
    };

    private async void OnMuteAlert_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string key && !string.IsNullOrEmpty(key))
        {
            await AppServices.People.MuteAlertAsync(key);
            await Refresh();
        }
    }

    // Only GoMap_Click is wired (Open-full-map button). Other navigation
    // handlers were removed when the side panels (KPI strip, traveler list,
    // recent searches) were stripped from the unified Home card.
    private void GoMap_Click(object sender, RoutedEventArgs e) => NavigateTo("map");

    private void NavigateTo(string tag)
    {
        if (App.Current is App app && app.MainRoot is FrameworkElement root)
        {
            var nav = FindDescendant<NavigationView>(root);
            if (nav?.MenuItems is { Count: > 0 } items)
            {
                foreach (var it in items)
                {
                    if (it is NavigationViewItem nvi && (string?)nvi.Tag == tag)
                    {
                        nav.SelectedItem = nvi;
                        return;
                    }
                }
            }
        }
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T t) return t;
        var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i);
            var found = FindDescendant<T>(child);
            if (found != null) return found;
        }
        return null;
    }

    // ---------- World map (WebView2 + Leaflet) ----------

    private async Task InitializeMapAsync()
    {
        try
        {
            await WorldMap.EnsureCoreWebView2Async();
            WorldMap.CoreWebView2.NavigationCompleted += (_, _) =>
            {
                _mapReady = true;
                if (_pendingMapPayload != null)
                {
                    SendMapPayload(_pendingMapPayload);
                    _pendingMapPayload = null;
                }
            };
            var mapPath = Path.Combine(AppContext.BaseDirectory, "Assets", "world-map.html");
            if (File.Exists(mapPath))
            {
                var url = "file:///" + mapPath.Replace('\\', '/');
                WorldMap.Source = new Uri(url);
            }
        }
        catch
        {
            // WebView2 runtime may not be installed — silent fallback (map area stays dark with hint)
        }
    }

    private void PushMapPayload(string origin, Dictionary<string, string> rules)
    {
        var combined = new Dictionary<string, string>(rules) { ["__origin__"] = origin };
        if (!_mapReady)
        {
            _pendingMapPayload = combined;
            return;
        }
        SendMapPayload(combined);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Dictionary<string,string> is trim-safe.")]
    private void SendMapPayload(Dictionary<string, string> rulesAndMeta)
    {
        try
        {
            var origin = rulesAndMeta.TryGetValue("__origin__", out var o) ? o : string.Empty;
            var rules = new Dictionary<string, string>(rulesAndMeta);
            rules.Remove("__origin__");
            var payload = new Dictionary<string, object>
            {
                ["origin"] = origin,
                ["rules"] = rules
            };
            var json = JsonSerializer.Serialize(payload);
            WorldMap.CoreWebView2?.PostWebMessageAsString(json);
        }
        catch { /* best-effort */ }
    }

    // ---------- Hero airplane animation ----------

    private void StartHeroPlaneAnimation()
    {
        var sb = new Microsoft.UI.Xaml.Media.Animation.Storyboard
        {
            RepeatBehavior = new Microsoft.UI.Xaml.Media.Animation.RepeatBehavior(double.PositiveInfinity)
        };

        var xAnim = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
        {
            From = -80,
            To = 2200,
            Duration = new Duration(TimeSpan.FromSeconds(22)),
            EnableDependentAnimation = true
        };
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(xAnim, HeroPlaneTransform);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(xAnim, "TranslateX");

        var yAnim = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimationUsingKeyFrames
        {
            Duration = new Duration(TimeSpan.FromSeconds(22)),
            EnableDependentAnimation = true
        };
        yAnim.KeyFrames.Add(new Microsoft.UI.Xaml.Media.Animation.EasingDoubleKeyFrame
        { KeyTime = Microsoft.UI.Xaml.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.Zero), Value = 0 });
        yAnim.KeyFrames.Add(new Microsoft.UI.Xaml.Media.Animation.EasingDoubleKeyFrame
        { KeyTime = Microsoft.UI.Xaml.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromSeconds(11)), Value = 18 });
        yAnim.KeyFrames.Add(new Microsoft.UI.Xaml.Media.Animation.EasingDoubleKeyFrame
        { KeyTime = Microsoft.UI.Xaml.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromSeconds(22)), Value = 0 });
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(yAnim, HeroPlaneTransform);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(yAnim, "TranslateY");

        sb.Children.Add(xAnim);
        sb.Children.Add(yAnim);
        sb.Begin();
    }

    // ---------- Passport flag ticker ----------

    private void BuildPassportTicker(List<string> countries)
    {
        if (countries == null || countries.Count == 0) return;

        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 24,
            VerticalAlignment = VerticalAlignment.Center
        };

        // Duplicate the list so the scroll loops seamlessly.
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var c in countries)
            {
                var path = CountryFlags.ImagePath(c);
                if (string.IsNullOrEmpty(path)) continue;
                var group = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
                group.Children.Add(new Microsoft.UI.Xaml.Controls.Image
                {
                    Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(path)),
                    Width = 30, Height = 20, Stretch = Stretch.Uniform,
                    VerticalAlignment = VerticalAlignment.Center
                });
                group.Children.Add(new TextBlock
                {
                    Text = c,
                    Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xE0, 0xE8, 0xEE)),
                    FontSize = 12,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center
                });
                panel.Children.Add(group);
            }
        }

        var transform = new CompositeTransform { TranslateX = 0 };
        panel.RenderTransform = transform;
        TickerCanvas.Children.Add(panel);
        Canvas.SetTop(panel, 16);

        bool started = false;
        panel.SizeChanged += (_, ev) =>
        {
            if (started || ev.NewSize.Width <= 0) return;
            started = true;
            StartTickerAnimation(transform, ev.NewSize.Width / 2);
        };
    }

    private void StartTickerAnimation(CompositeTransform transform, double halfWidth)
    {
        var sb = new Microsoft.UI.Xaml.Media.Animation.Storyboard
        {
            RepeatBehavior = new Microsoft.UI.Xaml.Media.Animation.RepeatBehavior(double.PositiveInfinity)
        };
        var anim = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
        {
            From = 0,
            To = -halfWidth,
            Duration = new Duration(TimeSpan.FromSeconds(Math.Max(40, halfWidth / 30))),
            EnableDependentAnimation = true
        };
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(anim, transform);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(anim, "TranslateX");
        sb.Children.Add(anim);
        sb.Begin();
    }
}
