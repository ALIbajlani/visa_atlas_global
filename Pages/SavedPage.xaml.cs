using System.Text.RegularExpressions;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.UI;
using VisaAtlas.Models;
using VisaAtlas.Services;

namespace VisaAtlas.Pages;

public sealed partial class SavedPage : Page
{
    public SavedPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var origins = await AppServices.Filter.GetOriginCountriesAsync();
        var dests = await AppServices.Filter.GetDestCountriesAsync();
        OriginCombo.ItemsSource = origins;
        DestCombo.ItemsSource = dests;
        CategoryCombo.ItemsSource = Enum.GetNames<VisaCategory>();
        if (origins.Count > 0) OriginCombo.SelectedIndex = 0;
        if (dests.Count > 0) DestCombo.SelectedIndex = 0;
        CategoryCombo.SelectedIndex = 0;
        await ReloadSaved();
        ResetDeadlinePanelToEmpty();
    }

    private async Task ReloadSaved()
    {
        var items = await AppServices.Saved.ListAsync();
        SavedList.ItemsSource = items.Select(BuildSavedRow).ToList();
        SavedCountText.Text = items.Count.ToString();
        SavedSummary.Text = items.Count == 0
            ? "Save your common filter combinations here."
            : $"{items.Count} saved filter{(items.Count == 1 ? string.Empty : "s")} — click one to load it.";
    }

    private FrameworkElement BuildSavedRow(SavedSearch s)
    {
        var border = new Border
        {
            Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 6),
            Tag = s
        };

        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var stack = new StackPanel { Spacing = 4 };

        // Top row: origin → dest with flags
        var routeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        AppendFlagAndCountry(routeRow, s.OriginCountry, s.OriginDisplay);
        routeRow.Children.Add(new TextBlock
        {
            Text = "→",
            FontSize = 13,
            Foreground = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"],
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 2, 0)
        });
        AppendFlagAndCountry(routeRow, s.DestCountry, s.DestDisplay);
        stack.Children.Add(routeRow);

        // Bottom row: category chip + label + created date
        var bottomRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (s.Category.HasValue)
            bottomRow.Children.Add(MakeCategoryChip(s.Category.Value));
        var labelText = string.IsNullOrWhiteSpace(s.Label) ? "Untitled filter" : s.Label;
        bottomRow.Children.Add(new TextBlock
        {
            Text = labelText,
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });
        stack.Children.Add(bottomRow);

        // Created date — small footer line
        stack.Children.Add(new TextBlock
        {
            Text = s.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
            FontSize = 10,
            Foreground = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"]
        });

        Grid.SetColumn(stack, 0);
        grid.Children.Add(stack);

        var deleteBtn = new Button
        {
            Padding = new Thickness(6, 4, 6, 4),
            VerticalAlignment = VerticalAlignment.Top,
            Tag = s.Id
        };
        ToolTipService.SetToolTip(deleteBtn, "Delete this saved filter");
        deleteBtn.Content = new FontIcon { Glyph = "", FontSize = 12 };
        deleteBtn.Click += async (sender, _) =>
        {
            if (sender is Button b && b.Tag is int id)
            {
                await AppServices.Saved.DeleteAsync(id);
                await ReloadSaved();
            }
        };
        Grid.SetColumn(deleteBtn, 1);
        grid.Children.Add(deleteBtn);

        border.Child = grid;
        return border;
    }

    private static void AppendFlagAndCountry(StackPanel host, string? country, string display)
    {
        if (!string.IsNullOrWhiteSpace(country))
        {
            var flagPath = CountryFlags.ImagePath(country);
            if (!string.IsNullOrEmpty(flagPath))
            {
                host.Children.Add(new Image
                {
                    Source = new BitmapImage(new Uri(flagPath)),
                    Width = 22,
                    Height = 14,
                    Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
        }
        host.Children.Add(new TextBlock
        {
            Text = display,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center
        });
    }

    private static FrameworkElement MakeCategoryChip(VisaCategory cat)
    {
        var color = cat switch
        {
            VisaCategory.Tourist => Color.FromArgb(0xFF, 0x2C, 0x5F, 0x6F),
            VisaCategory.Business => Color.FromArgb(0xFF, 0x00, 0x30, 0x49),
            VisaCategory.Work => Color.FromArgb(0xFF, 0xB8, 0x5B, 0x00),
            VisaCategory.Student => Color.FromArgb(0xFF, 0xFC, 0xBF, 0x49),
            VisaCategory.Transit => Color.FromArgb(0xFF, 0xAC, 0xBF, 0xA4),
            _ => Color.FromArgb(0xFF, 0x6B, 0x6B, 0x6B)
        };
        var border = new Border
        {
            Background = new SolidColorBrush(color),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(7, 1, 7, 1),
            VerticalAlignment = VerticalAlignment.Center
        };
        border.Child = new TextBlock
        {
            Text = cat.ToString(),
            FontSize = 10,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = (cat == VisaCategory.Student)
                ? new SolidColorBrush(Color.FromArgb(0xFF, 0x00, 0x30, 0x49))
                : new SolidColorBrush(Colors.White)
        };
        return border;
    }

    private void SavedList_ItemClick(object sender, ItemClickEventArgs e)
    {
        SavedSearch? s = e.ClickedItem switch
        {
            SavedSearch direct => direct,
            FrameworkElement el => el.Tag as SavedSearch,
            _ => null
        };
        if (s == null) return;
        if (!string.IsNullOrEmpty(s.OriginCountry)) OriginCombo.SelectedItem = s.OriginCountry;
        if (!string.IsNullOrEmpty(s.DestCountry)) DestCombo.SelectedItem = s.DestCountry;
        if (s.Category.HasValue) CategoryCombo.SelectedItem = s.Category.Value.ToString();
    }

    private async void OnSaveFilter_Click(object sender, RoutedEventArgs e)
    {
        if (OriginCombo.SelectedItem is not string origin
            || DestCombo.SelectedItem is not string dest
            || CategoryCombo.SelectedItem is not string catName)
        {
            ShowToast("Pick a passport, destination, and intent before saving.", InfoBarSeverity.Warning);
            return;
        }
        var category = Enum.Parse<VisaCategory>(catName);
        var label = $"{origin} → {dest} · {category}";
        await AppServices.Saved.AddAsync(new SavedSearch
        {
            Label = label,
            OriginCountry = origin,
            DestCountry = dest,
            Category = category,
            CreatedAt = DateTime.UtcNow
        });
        await ReloadSaved();
        ShowToast($"Saved \"{label}\".", InfoBarSeverity.Success);
    }

    private void OnClearFilter_Click(object sender, RoutedEventArgs e)
    {
        OriginCombo.SelectedIndex = 0;
        DestCombo.SelectedIndex = 0;
        CategoryCombo.SelectedIndex = 0;
        TravelDatePicker.Date = null;
        ResetDeadlinePanelToEmpty();
    }

    private async void OnCheck_Click(object sender, RoutedEventArgs e)
    {
        if (OriginCombo.SelectedItem is not string origin
            || DestCombo.SelectedItem is not string dest
            || CategoryCombo.SelectedItem is not string catName
            || TravelDatePicker.Date is null)
        {
            DeadlinePanel.Children.Clear();
            DeadlinePanel.Children.Add(new InfoBar
            {
                Severity = InfoBarSeverity.Warning,
                Title = "Pick the four inputs",
                Message = "Choose passport, destination, intent, and a travel date — then click Check Deadline.",
                IsOpen = true
            });
            return;
        }

        var category = Enum.Parse<VisaCategory>(catName);
        var rules = await AppServices.Filter.QueryAsync(new VisaFilter
        { OriginCountry = origin, DestCountry = dest, Category = category });
        var rule = rules.FirstOrDefault();
        if (rule == null)
        {
            DeadlinePanel.Children.Clear();
            DeadlinePanel.Children.Add(new InfoBar
            {
                Severity = InfoBarSeverity.Warning,
                Title = "No rule found",
                Message = "No matching visa rule for that origin / destination / intent. Try another category or check the data.",
                IsOpen = true
            });
            return;
        }

        var travel = TravelDatePicker.Date.Value.Date;
        var today = DateTime.Now.Date;
        var daysUntilTravel = (travel - today).Days;
        var processingDays = EstimateProcessingDays(rule.ProcessingTime);
        var bufferDays = 7;
        var deadline = travel.AddDays(-(processingDays + bufferDays));
        var daysToDeadline = (deadline - today).Days;

        DeadlinePanel.Children.Clear();

        // Hero result card (severity-colored)
        Color heroBg;
        Color heroAccent;
        string heroTitle;
        string heroSubtitle;
        if (rule.Requirement == Requirement.Prohibited)
        {
            heroBg = Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B);
            heroAccent = Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF);
            heroTitle = "Travel prohibited";
            heroSubtitle = "Entry is not permitted on this passport for this destination.";
        }
        else if (rule.Requirement == Requirement.Exempt)
        {
            heroBg = Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B);
            heroAccent = Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF);
            heroTitle = "Visa-free entry";
            heroSubtitle = "No application required — passport-only at the border.";
        }
        else if (daysToDeadline < 0)
        {
            heroBg = Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B);
            heroAccent = Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF);
            heroTitle = $"Overdue by {-daysToDeadline} days";
            heroSubtitle = "Apply immediately — recommended deadline has passed.";
        }
        else if (daysToDeadline <= 14)
        {
            heroBg = Color.FromArgb(0xFF, 0xB8, 0x5B, 0x00);
            heroAccent = Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF);
            heroTitle = $"Urgent — {daysToDeadline} days left";
            heroSubtitle = $"Apply by {deadline:yyyy-MM-dd} to keep the trip on schedule.";
        }
        else
        {
            heroBg = Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B);
            heroAccent = Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF);
            heroTitle = $"On track — {daysToDeadline} days to apply";
            heroSubtitle = $"Recommended apply-by: {deadline:yyyy-MM-dd}.";
        }
        DeadlinePanel.Children.Add(BuildHeroCard(heroTitle, heroSubtitle, heroBg, heroAccent));

        // Trip summary card with flags
        DeadlinePanel.Children.Add(BuildTripSummaryCard(origin, dest, category, rule));

        // Countdown row — three stat tiles
        DeadlinePanel.Children.Add(BuildCountdownTiles(daysUntilTravel, processingDays, daysToDeadline));

        // Reminders
        var reminders = new List<string>();
        if (rule.PayAtAirport)
            reminders.Add("Bring cash or a valid card — visa fee collected on arrival.");
        if (rule.CancellationReq)
            reminders.Add("Formal exit / cancellation required when leaving the country.");
        if (rule.Requirement == Requirement.EVisa || rule.Requirement == Requirement.OnArrival)
            reminders.Add("Photo + passport bio-page upload requirements vary by destination — pre-check on the official portal.");
        if (reminders.Count > 0)
        {
            DeadlinePanel.Children.Add(BuildSectionLabel("Reminders"));
            foreach (var r in reminders)
                DeadlinePanel.Children.Add(BuildReminderRow(r));
        }
    }

    private void ResetDeadlinePanelToEmpty()
    {
        DeadlinePanel.Children.Clear();

        var hero = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(20, 18, 20, 18)
        };
        var lg = new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0),
            EndPoint = new Windows.Foundation.Point(1, 1)
        };
        lg.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0xFF, 0x2C, 0x5F, 0x6F), Offset = 0 });
        lg.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0xFF, 0x00, 0x30, 0x49), Offset = 1 });
        hero.Background = lg;

        var sp = new StackPanel { Spacing = 6 };
        sp.Children.Add(new TextBlock
        {
            Text = "Deadline Calculator",
            Foreground = new SolidColorBrush(Colors.White),
            FontSize = 18,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        sp.Children.Add(new TextBlock
        {
            Text = "Pick origin, destination, intent, and a travel date, then press Check Deadline.",
            Foreground = new SolidColorBrush(Colors.White),
            Opacity = 0.85,
            TextWrapping = TextWrapping.Wrap
        });
        hero.Child = sp;
        DeadlinePanel.Children.Add(hero);
    }

    private static FrameworkElement BuildHeroCard(string title, string subtitle, Color bg, Color accent)
    {
        var border = new Border
        {
            Background = new SolidColorBrush(bg),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(18, 14, 18, 14)
        };
        var sp = new StackPanel { Spacing = 4 };
        sp.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 22,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = new SolidColorBrush(accent)
        });
        sp.Children.Add(new TextBlock
        {
            Text = subtitle,
            FontSize = 13,
            Foreground = new SolidColorBrush(accent),
            Opacity = 0.9,
            TextWrapping = TextWrapping.Wrap
        });
        border.Child = sp;
        return border;
    }

    private static FrameworkElement BuildTripSummaryCard(string origin, string dest, VisaCategory category, VisaRule rule)
    {
        var border = new Border
        {
            Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 12, 14, 12)
        };
        var stack = new StackPanel { Spacing = 8 };

        var routeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        AppendFlagAndCountry(routeRow, origin, origin);
        routeRow.Children.Add(new TextBlock
        {
            Text = "→",
            FontSize = 16,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });
        AppendFlagAndCountry(routeRow, dest, dest);
        stack.Children.Add(routeRow);

        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        chips.Children.Add(MakeCategoryChip(category));
        chips.Children.Add(MakeRequirementChip(rule.Requirement, rule.RequirementDisplay));
        if (rule.MaxDuration > 0)
            chips.Children.Add(MakePill($"Up to {rule.MaxDuration} days", Color.FromArgb(0xFF, 0x6B, 0x6B, 0x6B)));
        if (rule.Cost > 0)
            chips.Children.Add(MakePill($"USD {rule.Cost:0}", Color.FromArgb(0xFF, 0x2C, 0x5F, 0x6F)));
        stack.Children.Add(chips);

        if (!string.IsNullOrWhiteSpace(rule.ProcessingTime))
        {
            stack.Children.Add(new TextBlock
            {
                Text = $"Processing: {rule.ProcessingTime}",
                FontSize = 12,
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
            });
        }

        border.Child = stack;
        return border;
    }

    private static FrameworkElement MakeRequirementChip(Requirement r, string display)
    {
        var color = r switch
        {
            Requirement.Exempt => Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B),
            Requirement.OnArrival => Color.FromArgb(0xFF, 0xFF, 0x9A, 0x86),
            Requirement.EVisa => Color.FromArgb(0xFF, 0xB8, 0x5B, 0x00),
            Requirement.Required => Color.FromArgb(0xFF, 0x60, 0xB5, 0xFF),
            _ => Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B)
        };
        return MakePill(display, color);
    }

    private static FrameworkElement MakePill(string text, Color bg) => new Border
    {
        Background = new SolidColorBrush(bg),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(7, 1, 7, 1),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = text,
            FontSize = 10,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Colors.White)
        }
    };

    private static FrameworkElement BuildCountdownTiles(int daysUntilTravel, int processingDays, int daysToDeadline)
    {
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var tile1 = BuildStatTile(daysUntilTravel.ToString(), "days until travel",
            Color.FromArgb(0xFF, 0x2C, 0x5F, 0x6F));
        var tile2 = BuildStatTile($"~{processingDays}", "processing days",
            Color.FromArgb(0xFF, 0xB8, 0x5B, 0x00));
        var deadlineColor = daysToDeadline < 0
            ? Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B)
            : (daysToDeadline <= 14
                ? Color.FromArgb(0xFF, 0xB8, 0x5B, 0x00)
                : Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B));
        var tile3 = BuildStatTile(daysToDeadline.ToString(), "days to apply", deadlineColor);

        Grid.SetColumn(tile1, 0); Grid.SetColumn(tile2, 1); Grid.SetColumn(tile3, 2);
        grid.Children.Add(tile1); grid.Children.Add(tile2); grid.Children.Add(tile3);
        return grid;
    }

    private static FrameworkElement BuildStatTile(string value, string label, Color bg)
    {
        var border = new Border
        {
            Background = new SolidColorBrush(bg),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 10, 14, 10)
        };
        var sp = new StackPanel { Spacing = 2 };
        sp.Children.Add(new TextBlock
        {
            Text = value,
            FontSize = 24,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Colors.White)
        });
        sp.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11,
            Foreground = new SolidColorBrush(Colors.White),
            Opacity = 0.85
        });
        border.Child = sp;
        return border;
    }

    private static FrameworkElement BuildSectionLabel(string text) => new TextBlock
    {
        Text = text.ToUpperInvariant(),
        FontSize = 11,
        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        CharacterSpacing = 120,
        Foreground = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"],
        Margin = new Thickness(0, 6, 0, 2)
    };

    private static FrameworkElement BuildReminderRow(string text)
    {
        var border = new Border
        {
            Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 8, 12, 8)
        };
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        sp.Children.Add(new FontIcon
        {
            Glyph = "",
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xB8, 0x5B, 0x00)),
            VerticalAlignment = VerticalAlignment.Center
        });
        sp.Children.Add(new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        });
        border.Child = sp;
        return border;
    }

    private static int EstimateProcessingDays(string processing)
    {
        if (string.IsNullOrWhiteSpace(processing)) return 0;
        if (processing.Contains("Immediate", StringComparison.OrdinalIgnoreCase)) return 0;
        if (processing.Contains("Minutes", StringComparison.OrdinalIgnoreCase)) return 0;
        if (processing.Contains("Hours", StringComparison.OrdinalIgnoreCase)) return 1;
        if (processing.Contains("airport", StringComparison.OrdinalIgnoreCase)) return 0;
        if (processing.Contains("N/A")) return 0;
        var matches = Regex.Matches(processing, @"\d+");
        if (matches.Count == 0) return 14;
        var nums = matches.Select(m => int.Parse(m.Value)).ToList();
        var max = nums.Max();
        if (processing.Contains("week", StringComparison.OrdinalIgnoreCase)) max *= 7;
        if (processing.Contains("month", StringComparison.OrdinalIgnoreCase)) max *= 30;
        return max;
    }

    private void ShowToast(string text, InfoBarSeverity sev)
    {
        StatusBar.Severity = sev;
        StatusBar.Title = sev == InfoBarSeverity.Success ? "Saved" : "Heads up";
        StatusBar.Message = text;
        StatusBar.IsOpen = true;
    }
}
