using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using VisaAtlas.Models;
using VisaAtlas.Services;

namespace VisaAtlas.Pages;

public sealed partial class TimelinePage : Page
{
    public TimelinePage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await Refresh();
    }

    private class TimelineEvent
    {
        public DateTime When { get; set; }
        public string Country { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;
        public Color Dot { get; set; }
    }

    private class TravelerGroup
    {
        public Person Person { get; set; } = new();
        public List<Alert> Alerts { get; set; } = new();
        public List<TimelineEvent> Events { get; set; } = new();
        public int CriticalCount => Alerts.Count(a => a.Severity == AlertSeverity.Critical);
        public int WarningCount => Alerts.Count(a => a.Severity == AlertSeverity.Warning);
        public int InfoCount => Alerts.Count(a => a.Severity == AlertSeverity.Info);
        public DateTime? NextDue =>
            Alerts.Where(a => a.DueDate.HasValue).Select(a => a.DueDate!.Value).Concat(
                Events.Select(e => e.When)).OrderBy(d => d).Cast<DateTime?>().FirstOrDefault();
    }

    private List<TravelerGroup> _groups = new();

    private async void OnRefresh_Click(object sender, RoutedEventArgs e) => await Refresh();
    private void OnExpandAll_Click(object sender, RoutedEventArgs e) => SetAllExpanded(true);
    private void OnCollapseAll_Click(object sender, RoutedEventArgs e) => SetAllExpanded(false);

    private void SetAllExpanded(bool expanded)
    {
        foreach (var child in GroupsPanel.Children)
            if (child is Expander ex) ex.IsExpanded = expanded;
    }

    private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
        Render(sender.Text);
    }

    private async Task Refresh()
    {
        var alerts = await AppServices.Notifications.BuildAlertsAsync();
        var apps = await AppServices.People.ListApplicationsAsync();
        var people = await AppServices.People.ListPersonsAsync();

        // Build a person-keyed map.
        var byName = new Dictionary<string, TravelerGroup>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in people)
            byName[p.FullName] = new TravelerGroup { Person = p };

        // Synthesise an "Unassigned" group for any alert not tied to a known person name.
        TravelerGroup Unassigned()
        {
            const string key = "_unassigned_";
            if (!byName.TryGetValue(key, out var g))
            {
                g = new TravelerGroup { Person = new Person { FullName = "Unassigned alerts" } };
                byName[key] = g;
            }
            return g;
        }

        foreach (var a in alerts)
        {
            if (!string.IsNullOrEmpty(a.PersonName) && byName.TryGetValue(a.PersonName, out var g))
                g.Alerts.Add(a);
            else
                Unassigned().Alerts.Add(a);
        }

        // Build timeline events per traveler.
        foreach (var p in people)
        {
            var grp = byName[p.FullName];
            if (p.PassportExpiry is DateTime exp)
            {
                grp.Events.Add(new TimelineEvent
                {
                    When = exp,
                    Country = p.Nationality,
                    Title = "Passport expires",
                    Detail = $"{p.PassportNumber}",
                    Dot = Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B)
                });
            }
        }
        foreach (var a in apps)
        {
            var p = people.FirstOrDefault(x => x.Id == a.PersonId);
            if (p == null || !byName.TryGetValue(p.FullName, out var grp)) continue;
            void Add(DateTime? when, string title, string detail, Color color)
            {
                if (when is DateTime t)
                    grp.Events.Add(new TimelineEvent { When = t, Country = a.DestinationCountry, Title = title, Detail = detail, Dot = color });
            }
            Add(a.PlannedTravelDate, $"Travel: {a.DestinationCountry}", $"{a.VisaCategory} · {a.StageDisplay}",
                Color.FromArgb(0xFF, 0x2C, 0x5F, 0x6F));
            Add(a.AppointmentDate, $"Appointment: {a.DestinationCountry}", $"{a.VisaCategory} · ref {a.ReferenceNumber}",
                Color.FromArgb(0xFF, 0xB8, 0x5B, 0x00));
            Add(a.SubmittedDate, $"Submitted: {a.DestinationCountry}", a.VisaCategory.ToString(),
                Color.FromArgb(0xFF, 0x6B, 0x6B, 0x6B));
            Add(a.DecisionDate, $"Decision: {a.DestinationCountry}", a.StageDisplay,
                Color.FromArgb(0xFF, 0x00, 0x30, 0x49));
            Add(a.IssuedDate, $"Visa issued: {a.DestinationCountry}", a.VisaCategory.ToString(),
                Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B));
            Add(a.VisaExpiryDate, $"Visa expires: {a.DestinationCountry}", a.VisaCategory.ToString(),
                Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B));
        }

        // Drop empty groups except keep the at-least-one-event ones.
        _groups = byName.Values
            .Where(g => g.Alerts.Count > 0 || g.Events.Count > 0)
            .OrderByDescending(g => g.CriticalCount)
            .ThenByDescending(g => g.WarningCount)
            .ThenBy(g => g.NextDue ?? DateTime.MaxValue)
            .ThenBy(g => g.Person.FullName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Stats bar.
        StatsRow.Children.Clear();
        StatsRow.Children.Add(MakeStatChip("Travelers", _groups.Count(g => g.Person.Id != 0).ToString(),
            Color.FromArgb(0xFF, 0x2C, 0x5F, 0x6F)));
        StatsRow.Children.Add(MakeStatChip("Total alerts", alerts.Count.ToString(),
            Color.FromArgb(0xFF, 0x6B, 0x6B, 0x6B)));
        StatsRow.Children.Add(MakeStatChip("Critical",
            alerts.Count(a => a.Severity == AlertSeverity.Critical).ToString(),
            Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B)));
        StatsRow.Children.Add(MakeStatChip("Warning",
            alerts.Count(a => a.Severity == AlertSeverity.Warning).ToString(),
            Color.FromArgb(0xFF, 0xB8, 0x5B, 0x00)));
        StatsRow.Children.Add(MakeStatChip("Info",
            alerts.Count(a => a.Severity == AlertSeverity.Info).ToString(),
            Color.FromArgb(0xFF, 0x2C, 0x5F, 0x6F)));

        Render(SearchBox?.Text ?? string.Empty);
    }

    private void Render(string? filter)
    {
        GroupsPanel.Children.Clear();
        var q = (filter ?? string.Empty).Trim();
        var visible = string.IsNullOrEmpty(q)
            ? _groups
            : _groups.Where(g =>
                (g.Person.FullName?.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                || (g.Person.PassportNumber?.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
            ).ToList();

        if (visible.Count == 0)
        {
            GroupsPanel.Children.Add(new TextBlock
            {
                Text = _groups.Count == 0
                    ? "All clear — no upcoming alerts or events. Add a traveler with a passport, planned trip, or visa application to populate this timeline."
                    : $"No travelers match \"{q}\".",
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                Margin = new Thickness(4, 8, 4, 8)
            });
            return;
        }

        foreach (var g in visible)
            GroupsPanel.Children.Add(BuildTravelerCard(g));
    }

    private FrameworkElement BuildTravelerCard(TravelerGroup g)
    {
        var ex = new Expander
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            IsExpanded = false
        };

        // Header — flag + name + chip pills + next-due
        var headerGrid = new Grid { ColumnSpacing = 10 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var flagPath = string.IsNullOrEmpty(g.Person.Nationality) ? null : CountryFlags.ImagePath(g.Person.Nationality);
        var flagImg = new Image { Width = 30, Height = 20, Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform };
        if (!string.IsNullOrEmpty(flagPath)) flagImg.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(flagPath));
        Grid.SetColumn(flagImg, 0);
        headerGrid.Children.Add(flagImg);

        var nameStack = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        nameStack.Children.Add(new TextBlock
        {
            Text = g.Person.FullName,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 14
        });
        var subtitle = string.IsNullOrEmpty(g.Person.PassportNumber)
            ? (g.Person.Nationality ?? string.Empty)
            : $"{g.Person.Nationality} · Passport {g.Person.PassportNumber}";
        nameStack.Children.Add(new TextBlock
        {
            Text = subtitle,
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });
        Grid.SetColumn(nameStack, 1);
        headerGrid.Children.Add(nameStack);

        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        if (g.CriticalCount > 0)
            chips.Children.Add(MakeCountPill(g.CriticalCount.ToString() + " critical", Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B)));
        if (g.WarningCount > 0)
            chips.Children.Add(MakeCountPill(g.WarningCount.ToString() + " warning", Color.FromArgb(0xFF, 0xB8, 0x5B, 0x00)));
        if (g.InfoCount > 0)
            chips.Children.Add(MakeCountPill(g.InfoCount.ToString() + " info", Color.FromArgb(0xFF, 0x2C, 0x5F, 0x6F)));
        if (g.Events.Count > 0)
            chips.Children.Add(MakeCountPill(g.Events.Count + " events", Color.FromArgb(0xFF, 0x6B, 0x6B, 0x6B)));
        Grid.SetColumn(chips, 2);
        headerGrid.Children.Add(chips);

        ex.Header = headerGrid;

        // Body
        var body = new StackPanel { Spacing = 8 };
        if (g.Alerts.Count > 0)
        {
            body.Children.Add(MakeSectionLabel("Alerts"));
            var sortedAlerts = g.Alerts
                .OrderBy(a => (int)a.Severity)
                .ThenBy(a => a.DueDate ?? DateTime.MaxValue)
                .ToList();
            foreach (var a in sortedAlerts)
                body.Children.Add(BuildAlertRow(a));
        }
        if (g.Events.Count > 0)
        {
            body.Children.Add(MakeSectionLabel("Upcoming events"));
            var sortedEvents = g.Events.OrderBy(e => e.When).ToList();
            DateTime? lastMonth = null;
            foreach (var e in sortedEvents)
            {
                var monthKey = new DateTime(e.When.Year, e.When.Month, 1);
                if (lastMonth != monthKey)
                {
                    body.Children.Add(new TextBlock
                    {
                        Text = e.When.ToString("yyyy MMMM"),
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                        Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                        FontSize = 11,
                        Margin = new Thickness(2, 6, 0, 2)
                    });
                    lastMonth = monthKey;
                }
                body.Children.Add(BuildEventRow(e));
            }
        }
        if (g.Alerts.Count == 0 && g.Events.Count == 0)
        {
            body.Children.Add(new TextBlock
            {
                Text = "No alerts or upcoming events.",
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                FontSize = 12
            });
        }
        ex.Content = body;

        return ex;
    }

    private static FrameworkElement MakeStatChip(string label, string value, Color bg)
    {
        var border = new Border
        {
            Background = new SolidColorBrush(bg),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 6, 12, 6)
        };
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        sp.Children.Add(new TextBlock
        {
            Text = value,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 16,
            Foreground = new SolidColorBrush(Colors.White)
        });
        sp.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11,
            Foreground = new SolidColorBrush(Colors.White),
            Opacity = 0.85,
            VerticalAlignment = VerticalAlignment.Center
        });
        border.Child = sp;
        return border;
    }

    private static FrameworkElement MakeCountPill(string text, Color bg)
    {
        var border = new Border
        {
            Background = new SolidColorBrush(bg),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 2, 8, 2)
        };
        border.Child = new TextBlock
        {
            Text = text,
            FontSize = 10,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Colors.White)
        };
        return border;
    }

    private static FrameworkElement MakeSectionLabel(string text) => new TextBlock
    {
        Text = text.ToUpperInvariant(),
        FontSize = 11,
        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        CharacterSpacing = 120,
        Foreground = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"],
        Margin = new Thickness(0, 4, 0, 2)
    };

    private static FrameworkElement BuildAlertRow(Alert a)
    {
        var color = a.Severity switch
        {
            AlertSeverity.Critical => Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B),
            AlertSeverity.Warning => Color.FromArgb(0xFF, 0xB8, 0x5B, 0x00),
            _ => Color.FromArgb(0xFF, 0x2C, 0x5F, 0x6F)
        };
        var border = new Border
        {
            Background = new SolidColorBrush(color),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 8, 12, 8)
        };
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var sevPill = new Border
        {
            Background = new SolidColorBrush(Colors.White),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(6, 2, 6, 2),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 1, 0, 0)
        };
        sevPill.Child = new TextBlock
        {
            Text = a.SeverityChip,
            FontSize = 10,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = new SolidColorBrush(color)
        };
        Grid.SetColumn(sevPill, 0);
        grid.Children.Add(sevPill);

        var info = new StackPanel { Spacing = 2 };
        info.Children.Add(new TextBlock
        {
            Text = a.Title,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Colors.White)
        });
        info.Children.Add(new TextBlock
        {
            Text = a.Message,
            Foreground = new SolidColorBrush(Colors.White),
            Opacity = 0.9,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        });
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);

        if (!string.IsNullOrEmpty(a.DueDisplay))
        {
            var due = new TextBlock
            {
                Text = a.DueDisplay,
                FontSize = 11,
                Foreground = new SolidColorBrush(Colors.White),
                Opacity = 0.85,
                VerticalAlignment = VerticalAlignment.Top
            };
            Grid.SetColumn(due, 2);
            grid.Children.Add(due);
        }
        border.Child = grid;
        return border;
    }

    private static FrameworkElement BuildEventRow(TimelineEvent e)
    {
        var border = new Border
        {
            Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 6, 12, 6)
        };
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(54) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var dateBlock = new StackPanel();
        dateBlock.Children.Add(new TextBlock
        {
            Text = e.When.ToString("dd"),
            FontSize = 18,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        dateBlock.Children.Add(new TextBlock
        {
            Text = e.When.ToString("ddd"),
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            FontSize = 10
        });
        Grid.SetColumn(dateBlock, 0);
        grid.Children.Add(dateBlock);

        var dot = new Border
        {
            Background = new SolidColorBrush(e.Dot),
            Width = 6,
            CornerRadius = new CornerRadius(2)
        };
        Grid.SetColumn(dot, 1);
        grid.Children.Add(dot);

        var info = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        FlagUi.AppendTo(titleRow, e.Country, 20, 13);
        titleRow.Children.Add(new TextBlock
        {
            Text = e.Title,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 13
        });
        info.Children.Add(titleRow);
        if (!string.IsNullOrEmpty(e.Detail))
        {
            info.Children.Add(new TextBlock
            {
                Text = e.Detail,
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                FontSize = 11
            });
        }
        Grid.SetColumn(info, 2);
        grid.Children.Add(info);

        border.Child = grid;
        return border;
    }
}
