using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using VisaAtlas.Models;
using VisaAtlas.Services;

namespace VisaAtlas.Pages;

public sealed partial class PeoplePage : Page
{
    private List<Person> _people = new();
    private List<PersonRow> _allRows = new();
    private List<string> _countries = new();

    public PeoplePage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    public class PersonRow
    {
        public Person Source { get; set; } = new();
        public bool IsArchived { get; set; }                // true when EVERY application is in a terminal stage
        public string FullName => Source.FullName;
        public string FlagPath => Source.NationalityFlagPath;
        public string DisplayLine => string.IsNullOrWhiteSpace(Source.Nationality)
            ? (string.IsNullOrWhiteSpace(Source.PassportNumber) ? "—" : "Passport " + Source.PassportNumber)
            : Source.Nationality;
        public string StatusText => IsArchived ? "CLOSED" : Source.PassportStatus;
        public Brush StatusBrush => IsArchived
            ? new SolidColorBrush(Color.FromArgb(0xFF, 0x6A, 0x4C, 0x93))   // purple = archived
            : Source.PassportStatus switch
            {
                "EXPIRED" or "EXPIRING SOON" => new SolidColorBrush(Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B)),
                "Renew Soon" => new SolidColorBrush(Color.FromArgb(0xFF, 0xC9, 0x91, 0x00)),
                "Valid" => new SolidColorBrush(Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B)),
                _ => new SolidColorBrush(Color.FromArgb(0xFF, 0x6B, 0x6B, 0x6B))
            };
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Union of origins + destinations gives maximum nationality coverage
        // (origins = passport-issuing countries, dests adds territories like
        // Greenland that don't issue their own passports but may still appear
        // as a meaningful nationality). Deduplicated case-insensitively.
        var origins = await AppServices.Filter.GetOriginCountriesAsync();
        var dests = await AppServices.Filter.GetDestCountriesAsync();
        _countries = origins.Concat(dests)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c)
            .ToList();

        // Best-effort: expire applications that have been stuck in Planning > 180
        // days. Failures shouldn't block the page load.
        try { await AppServices.Applications.AutoExpireStalePlanningAsync(); } catch { }

        await Refresh();
    }

    private async Task Refresh(int? selectId = null)
    {
        _people = await AppServices.People.ListPersonsAsync();

        // A traveler is "archived" when they have at least one application AND
        // every application is in a terminal stage. Travelers with no apps are
        // never archived — they may be brand new.
        var apps = await AppServices.People.ListApplicationsAsync();
        var terminal = new HashSet<ApplicationStage>
        {
            ApplicationStage.Closed, ApplicationStage.Cancelled, ApplicationStage.Rejected
        };
        var archivedIds = apps.GroupBy(a => a.PersonId)
            .Where(g => g.All(a => terminal.Contains(a.Stage)))
            .Select(g => g.Key)
            .ToHashSet();

        _allRows = _people.Select(p => new PersonRow
        {
            Source = p,
            IsArchived = archivedIds.Contains(p.Id)
        }).ToList();
        ApplyPeopleFilter(PeopleSearchBox?.Text ?? string.Empty, selectId);
        if (_allRows.Count == 0)
        {
            DetailPanel.Children.Clear();
            DetailPanel.Children.Add(new TextBlock
            {
                Text = "No travelers yet. Click 'Add Person' to start tracking.",
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
            });
        }
    }

    private void ApplyPeopleFilter(string query, int? selectId = null)
    {
        var q = (query ?? string.Empty).Trim();
        bool showClosed = ShowClosedTravelersCheck?.IsChecked == true;

        IEnumerable<PersonRow> baseSet = showClosed ? _allRows : _allRows.Where(r => !r.IsArchived);

        List<PersonRow> filtered;
        if (string.IsNullOrEmpty(q))
        {
            filtered = baseSet.ToList();
        }
        else
        {
            filtered = baseSet.Where(r =>
                (r.Source.FullName?.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                || (r.Source.PassportNumber?.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
            ).ToList();
        }
        PeopleList.ItemsSource = filtered;

        if (PeopleSearchEmpty != null)
        {
            int hiddenArchived = _allRows.Count(r => r.IsArchived);
            if (_allRows.Count > 0 && filtered.Count == 0 && !string.IsNullOrEmpty(q))
            {
                PeopleSearchEmpty.Text = $"No travelers match \"{q}\".";
                PeopleSearchEmpty.Visibility = Visibility.Visible;
            }
            else if (!showClosed && hiddenArchived > 0)
            {
                PeopleSearchEmpty.Text = $"{hiddenArchived} closed traveler(s) hidden";
                PeopleSearchEmpty.Visibility = Visibility.Visible;
            }
            else
            {
                PeopleSearchEmpty.Visibility = Visibility.Collapsed;
            }
        }

        if (selectId.HasValue)
        {
            var match = filtered.FirstOrDefault(r => r.Source.Id == selectId.Value);
            if (match != null) PeopleList.SelectedItem = match;
        }
        else if (filtered.Count > 0 && PeopleList.SelectedItem == null)
        {
            PeopleList.SelectedIndex = 0;
        }
    }

    private void PeopleSearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
        ApplyPeopleFilter(sender.Text);
    }

    private void OnShowClosedChanged(object sender, RoutedEventArgs e)
    {
        // The CheckBox can fire during InitializeComponent before _allRows is built;
        // in that case there's nothing to refresh yet.
        if (_allRows == null) return;
        ApplyPeopleFilter(PeopleSearchBox?.Text ?? string.Empty);
    }

    private async void PeopleList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PeopleList.SelectedItem is PersonRow r)
            await ShowPerson(r.Source);
    }

    private void OnAddPerson_Click(object sender, RoutedEventArgs e)
    {
        var p = new Person
        {
            FullName = string.Empty,
            CreatedAt = DateTime.UtcNow
        };
        _ = ShowEditor(p, isNew: true);
    }

    private async void OnClosedCases_Click(object sender, RoutedEventArgs e) =>
        await ShowClosedCasesAsync();

    private async Task ShowClosedCasesAsync()
    {
        // Pull everyone + every application, keep only terminal-stage rows.
        var people = await AppServices.People.ListPersonsAsync();
        var apps = await AppServices.People.ListApplicationsAsync();
        var terminal = new HashSet<ApplicationStage>
        {
            ApplicationStage.Closed, ApplicationStage.Cancelled, ApplicationStage.Rejected
        };
        var closed = apps.Where(a => terminal.Contains(a.Stage))
                         .OrderByDescending(a => a.UpdatedAt)
                         .ToList();

        var dialog = new ContentDialog
        {
            Title = "Closed cases archive",
            CloseButtonText = "Close",
            XamlRoot = this.XamlRoot,
            DefaultButton = ContentDialogButton.Close,
            RequestedTheme = (this.XamlRoot?.Content as FrameworkElement)?.ActualTheme ?? this.ActualTheme
        };
        dialog.Resources["ContentDialogMinWidth"] = 820.0;
        dialog.Resources["ContentDialogMaxWidth"] = 820.0;

        var root = new StackPanel { Spacing = 14, Width = 760 };

        // Summary line: how many of each terminal kind
        var byStage = closed.GroupBy(a => a.Stage)
                            .ToDictionary(g => g.Key, g => g.Count());
        var summary = new TextBlock
        {
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        };
        summary.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
        {
            Text = $"{closed.Count} closed case(s)  ·  ",
            Foreground = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        summary.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
        {
            Text = $"Closed: {byStage.GetValueOrDefault(ApplicationStage.Closed, 0)}    Cancelled: {byStage.GetValueOrDefault(ApplicationStage.Cancelled, 0)}    Rejected: {byStage.GetValueOrDefault(ApplicationStage.Rejected, 0)}"
        });
        root.Children.Add(summary);

        if (closed.Count == 0)
        {
            root.Children.Add(new TextBlock
            {
                Text = "No applications have reached a terminal state yet. Applications appear here when they are Closed, Cancelled, or Rejected.",
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                Margin = new Thickness(0, 8, 0, 0)
            });
        }
        else
        {
            // Group by traveler so the user can scan archive per-person.
            var grouped = closed.GroupBy(a => a.PersonId)
                                .OrderBy(g => people.FirstOrDefault(p => p.Id == g.Key)?.FullName ?? "");
            foreach (var grp in grouped)
            {
                var person = people.FirstOrDefault(p => p.Id == grp.Key);
                if (person == null) continue;

                root.Children.Add(BuildClosedTravelerHeader(person, grp.Count()));
                foreach (var a in grp.OrderByDescending(x => x.UpdatedAt))
                    root.Children.Add(BuildClosedCaseRow(person, a, dialog));
            }
        }

        dialog.Content = new ScrollViewer
        {
            Content = root,
            MaxHeight = 640,
            Width = 780,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        await dialog.ShowAsync();
    }

    private static FrameworkElement BuildClosedTravelerHeader(Person p, int caseCount)
    {
        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Margin = new Thickness(0, 12, 0, 4)
        };
        FlagUi.AppendTo(header, p.Nationality, 24, 16);
        header.Children.Add(new TextBlock
        {
            Text = p.FullName,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            FontSize = 14,
            Foreground = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"],
            VerticalAlignment = VerticalAlignment.Center
        });
        header.Children.Add(new TextBlock
        {
            Text = $"·  {caseCount} closed case(s)",
            FontSize = 12,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            VerticalAlignment = VerticalAlignment.Center
        });
        return header;
    }

    private FrameworkElement BuildClosedCaseRow(Person person, ApplicationTracker app, ContentDialog parent)
    {
        var stageColor = app.Stage switch
        {
            ApplicationStage.Rejected => Microsoft.UI.Colors.OrangeRed,
            ApplicationStage.Cancelled => Microsoft.UI.Colors.Goldenrod,
            ApplicationStage.Closed => Microsoft.UI.Colors.MediumSeaGreen,
            _ => Microsoft.UI.Colors.Gray
        };

        var border = new Border
        {
            Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 4, 0, 0)
        };
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Destination flag
        var destFlag = FlagUi.Build(app.DestinationCountry, 24, 16);
        if (destFlag != null)
        {
            destFlag.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(destFlag, 0);
            grid.Children.Add(destFlag);
        }

        // Main info
        var info = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock
        {
            Text = $"{app.DestinationCountry}  ·  {app.VisaCategory}" +
                   (string.IsNullOrWhiteSpace(app.RouteLetter) ? "" : $"  ·  Route {app.RouteLetter}"),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 13
        });
        var sub = new TextBlock
        {
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap
        };
        var dateLabel = app.IssuedDate?.ToString("yyyy-MM-dd")
                        ?? app.DecisionDate?.ToString("yyyy-MM-dd")
                        ?? app.UpdatedAt.ToString("yyyy-MM-dd");
        sub.Text = $"Closed {dateLabel}" +
                   (string.IsNullOrWhiteSpace(app.ReferenceNumber) ? "" : $"  ·  Ref {app.ReferenceNumber}");
        info.Children.Add(sub);
        if (!string.IsNullOrWhiteSpace(app.RefusalReason) && app.Stage == ApplicationStage.Rejected)
        {
            info.Children.Add(new TextBlock
            {
                Text = $"Reason: {app.RefusalReason}",
                FontSize = 11,
                Foreground = new SolidColorBrush(Microsoft.UI.Colors.OrangeRed),
                TextWrapping = TextWrapping.Wrap
            });
        }
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);

        // Stage chip
        var chip = new Border
        {
            Background = new SolidColorBrush(stageColor),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 2, 8, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = app.StageDisplay.ToUpperInvariant(),
                Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
                FontSize = 10,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            }
        };
        Grid.SetColumn(chip, 2);
        grid.Children.Add(chip);

        // Open-detail button
        var openBtn = new Button
        {
            Content = "Open",
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center
        };
        openBtn.Click += async (_, _) =>
        {
            parent.Hide();
            await ShowApplicationDetailAsync(person, app);
        };
        Grid.SetColumn(openBtn, 3);
        grid.Children.Add(openBtn);

        border.Child = grid;
        return border;
    }

    private async Task ShowPerson(Person p)
    {
        DetailPanel.Children.Clear();

        // Header
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titleStack = new StackPanel { Spacing = 2 };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        FlagUi.AppendTo(titleRow, p.Nationality, 32, 22);
        titleRow.Children.Add(new TextBlock
        {
            Text = p.FullName,
            Style = (Style)Application.Current.Resources["TitleTextBlockStyle"]
        });
        titleStack.Children.Add(titleRow);
        var sub = string.IsNullOrWhiteSpace(p.Nationality)
            ? "Passport details below"
            : $"{p.Nationality} passport";
        titleStack.Children.Add(new TextBlock
        {
            Text = sub,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });
        Grid.SetColumn(titleStack, 0);
        headerGrid.Children.Add(titleStack);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var editBtn = new Button { Content = "Edit" };
        editBtn.Click += async (_, _) => await ShowEditor(p, isNew: false);
        var addLogBtn = new Button { Content = "+ Travel" };
        addLogBtn.Click += async (_, _) => await ShowTravelEditor(p, null);
        var addAppBtn = new Button { Content = "+ Application" };
        addAppBtn.Click += async (_, _) => await ShowApplicationEditor(p, null);
        var deleteBtn = new Button { Content = "Delete" };
        deleteBtn.Click += async (_, _) => await DeletePerson(p);
        actions.Children.Add(addLogBtn);
        actions.Children.Add(addAppBtn);
        actions.Children.Add(editBtn);
        actions.Children.Add(deleteBtn);
        Grid.SetColumn(actions, 1);
        headerGrid.Children.Add(actions);
        DetailPanel.Children.Add(headerGrid);

        // Compact 4-column quick-facts strip — replaces 6+ stacked KV rows
        DetailPanel.Children.Add(BuildQuickFactsStrip(p));
        if (!string.IsNullOrWhiteSpace(p.Notes))
            DetailPanel.Children.Add(new TextBlock
            {
                Text = p.Notes,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
            });

        // Schengen compliance
        var logs = await AppServices.People.ListTravelLogsAsync(p.Id);
        var schengen = AppServices.Compliance.SchengenReport(logs);
        if (schengen.DaysUsed > 0)
        {
            var color = schengen.IsBreach
                ? Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B)
                : (schengen.DaysRemaining < 14
                    ? Color.FromArgb(0xFF, 0xC9, 0x91, 0x00)
                    : Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B));
            DetailPanel.Children.Add(new TextBlock
            {
                Text = "Schengen 90/180 compliance",
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Margin = new Thickness(0, 12, 0, 0)
            });
            var bar = new Border
            {
                Background = new SolidColorBrush(color),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8, 12, 8),
                Child = new TextBlock
                {
                    Text = schengen.Verdict,
                    Foreground = new SolidColorBrush(Colors.White),
                    TextWrapping = TextWrapping.Wrap
                }
            };
            DetailPanel.Children.Add(bar);
            var barInfo = new TextBlock
            {
                Text = $"Used {schengen.DaysUsed} of 90 days · {schengen.DaysRemaining} remaining" +
                       (schengen.MustExitBy.HasValue ? $" · Must exit by {schengen.MustExitBy:yyyy-MM-dd}" : string.Empty),
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                FontSize = 12
            };
            DetailPanel.Children.Add(barInfo);
        }

        // ===== Collapsible Expander sections — fit-without-scroll =====

        // Passports
        var passports = await AppServices.People.ListPassportsAsync(p.Id);
        var passportsBody = new StackPanel { Spacing = 4 };
        if (passports.Count == 0)
        {
            passportsBody.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(p.PassportNumber)
                    ? "No additional passports on file. (The person's primary passport is shown above.)"
                    : $"Currently using single passport: {p.Nationality} · {p.PassportNumber}. Add a row here to track more.",
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                FontSize = 11, TextWrapping = TextWrapping.Wrap
            });
        }
        else
        {
            foreach (var pp in passports) passportsBody.Children.Add(BuildPassportRow(p, pp));
        }
        var addPpBtn = new Button { Content = "+ Add passport", FontSize = 11, Margin = new Thickness(0, 6, 0, 0) };
        addPpBtn.Click += async (_, _) => await ShowPassportEditor(p, null);
        passportsBody.Children.Add(addPpBtn);
        DetailPanel.Children.Add(BuildSectionExpander(
            $"🛂 Passports ({passports.Count})", passportsBody, isOpen: false));

        // Evergreen documents
        var personDocs = await AppServices.People.ListPersonDocumentsAsync(p.Id);
        var docsBody = new StackPanel { Spacing = 4 };
        if (personDocs.Count == 0)
        {
            docsBody.Children.Add(new TextBlock
            {
                Text = "Save passport scans, birth certificates, vaccination records here once — then 'Reuse evergreen' from any visa application's detail dialog.",
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                FontSize = 11, TextWrapping = TextWrapping.Wrap
            });
        }
        else
        {
            foreach (var d in personDocs) docsBody.Children.Add(BuildPersonDocumentRow(p, d));
        }
        var addPdocBtn = new Button { Content = "+ Add document", FontSize = 11, Margin = new Thickness(0, 6, 0, 0) };
        addPdocBtn.Click += async (_, _) =>
        {
            await AttachPersonDocumentsAsync(p);
            await ShowPerson(p);
        };
        docsBody.Children.Add(addPdocBtn);
        DetailPanel.Children.Add(BuildSectionExpander(
            $"📂 Evergreen documents ({personDocs.Count})", docsBody, isOpen: false));

        // Travel history
        var travelBody = new StackPanel { Spacing = 4 };
        if (logs.Count == 0)
        {
            travelBody.Children.Add(new TextBlock
            {
                Text = "No travel logged yet.",
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
            });
        }
        else
        {
            for (int i = 0; i < logs.Count; i++)
            {
                var log = logs[i];
                travelBody.Children.Add(BuildLogRow(p, log));
                if (i < logs.Count - 1)
                {
                    var older = logs[i + 1];
                    var olderEnd = older.ExitDate ?? older.EntryDate;
                    var thisStart = log.EntryDate;
                    var gapDays = (int)(thisStart.Date - olderEnd.Date).TotalDays;
                    if (gapDays > 180)
                        travelBody.Children.Add(BuildGapChip(gapDays, olderEnd, thisStart));
                }
            }
        }
        DetailPanel.Children.Add(BuildSectionExpander(
            $"🌐 Travel history ({logs.Count})", travelBody, isOpen: true));

        // Visa applications
        var apps = await AppServices.People.ListApplicationsAsync(p.Id);
        var appsBody = new StackPanel { Spacing = 4 };
        if (apps.Count == 0)
        {
            appsBody.Children.Add(new TextBlock
            {
                Text = "No applications tracked yet.",
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
            });
        }
        else
        {
            foreach (var a in apps) appsBody.Children.Add(BuildApplicationCard(p, a));
        }
        DetailPanel.Children.Add(BuildSectionExpander(
            $"📝 Visa applications ({apps.Count})", appsBody, isOpen: true));
    }

    /// <summary>
    /// Compact 4-column quick-facts strip showing the most-used passport fields.
    /// Replaces 6 stacked KV rows with a single dense card.
    /// </summary>
    private static FrameworkElement BuildQuickFactsStrip(Person p)
    {
        var border = new Border
        {
            Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 8, 12, 8)
        };
        var grid = new Grid { ColumnSpacing = 14 };
        for (int c = 0; c < 4; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        Tile(grid, 0, "Passport",
            string.IsNullOrWhiteSpace(p.PassportNumber) ? "—" : p.PassportNumber);
        Tile(grid, 1, "Expires",
            p.PassportExpiry?.ToString("yyyy-MM-dd") ?? "—");
        Tile(grid, 2, "Days left",
            p.PassportDaysRemaining.HasValue ? p.PassportDaysRemaining.Value.ToString() : "—");
        Tile(grid, 3, "DOB",
            p.DateOfBirth?.ToString("yyyy-MM-dd") ?? "—");

        border.Child = grid;
        return border;

        static void Tile(Grid host, int col, string label, string value)
        {
            var sp = new StackPanel { Spacing = 0 };
            sp.Children.Add(new TextBlock
            {
                Text = label, FontSize = 10,
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
            });
            sp.Children.Add(new TextBlock
            {
                Text = value, FontSize = 14,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(sp, col);
            host.Children.Add(sp);
        }
    }

    /// <summary>Wraps a body StackPanel in a WinUI Expander used as a collapsible section.</summary>
    private static Expander BuildSectionExpander(string headerText, FrameworkElement body, bool isOpen)
    {
        return new Expander
        {
            Header = new TextBlock
            {
                Text = headerText,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                FontSize = 14
            },
            Content = body,
            IsExpanded = isOpen,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 4, 0, 0)
        };
    }

    private static Grid TwoCol(FrameworkElement left, FrameworkElement right)
    {
        var g = new Grid { ColumnSpacing = 10 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(left, 0);
        Grid.SetColumn(right, 1);
        g.Children.Add(left);
        g.Children.Add(right);
        return g;
    }

    private static FrameworkElement BuildGapChip(int gapDays, DateTime gapStart, DateTime gapEnd)
    {
        var months = gapDays / 30;
        var label = months >= 12 ? $"{months / 12}y {months % 12}m gap" : $"{months}m gap";
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xFF, 0xFC, 0xBF, 0x49)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(10, 4, 10, 4),
            Margin = new Thickness(40, 4, 0, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock
            {
                Text = $"⏳ {label} between {gapStart:yyyy-MM-dd} and {gapEnd:yyyy-MM-dd} — possibly a missing entry?",
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x26, 0x26, 0x26)),
                FontSize = 11,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            }
        };
    }

    private FrameworkElement BuildLogRow(Person p, TravelLog log)
    {
        var border = new Border
        {
            Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 4, 0, 0)
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var flag = FlagUi.Build(log.DestinationCountry, 26, 18);
        if (flag != null)
        {
            flag.Margin = new Thickness(0, 0, 10, 0);
            Grid.SetColumn(flag, 0);
            grid.Children.Add(flag);
        }
        var sp = new StackPanel { Spacing = 2 };
        sp.Children.Add(new TextBlock
        {
            Text = $"{log.DestinationCountry} · {log.VisaType}",
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        sp.Children.Add(new TextBlock
        {
            Text = $"{log.Range} · {log.DaysSpent} day(s){(log.IsOpen ? " · OPEN" : string.Empty)}{(string.IsNullOrEmpty(log.PortDisplay) ? "" : "  ·  " + log.PortDisplay)}",
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            FontSize = 12
        });
        if (!string.IsNullOrWhiteSpace(log.Notes))
            sp.Children.Add(new TextBlock { Text = log.Notes, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(sp, 1);
        grid.Children.Add(sp);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        var edit = new Button { Content = "Edit", FontSize = 11 };
        edit.Click += async (_, _) => await ShowTravelEditor(p, log);
        var del = new Button { Content = "Delete", FontSize = 11 };
        del.Click += async (_, _) =>
        {
            await AppServices.People.DeleteTravelLogAsync(log.Id);
            await ShowPerson(p);
        };
        actions.Children.Add(edit);
        actions.Children.Add(del);
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        border.Child = grid;
        return border;
    }

    private FrameworkElement BuildApplicationCard(Person p, ApplicationTracker a)
    {
        // Use a Button so the entire card is clickable (and gets keyboard focus / hover).
        var btn = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 4, 0, 0),
            Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6)
        };
        btn.Click += async (_, _) => await ShowApplicationDetailAsync(p, a);
        var sp = new StackPanel { Spacing = 6 };
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var headFlag = FlagUi.Build(a.DestinationCountry, 26, 18);
        if (headFlag != null)
        {
            headFlag.Margin = new Thickness(0, 0, 10, 0);
            Grid.SetColumn(headFlag, 0);
            head.Children.Add(headFlag);
        }
        var titleStack = new StackPanel();
        titleStack.Children.Add(new TextBlock
        {
            Text = $"{a.DestinationCountry} · {a.VisaCategory}",
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = $"Stage: {a.StageDisplay}" +
                   (a.PlannedTravelDate.HasValue ? $" · Travel {a.PlannedTravelDate:yyyy-MM-dd}" : string.Empty),
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });
        Grid.SetColumn(titleStack, 1);
        head.Children.Add(titleStack);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        var edit = new Button { Content = "Edit", FontSize = 11 };
        edit.Click += async (_, _) => await ShowApplicationEditor(p, a);
        var del = new Button { Content = "Delete", FontSize = 11 };
        del.Click += async (_, _) =>
        {
            await AppServices.People.DeleteApplicationAsync(a.Id);
            // Refresh rebuilds the LEFT list so the archived chip recomputes
            // (deleting the last open application may flip the traveler back
            // to "active" — ShowPerson alone wouldn't update the chip).
            await Refresh(p.Id);
        };
        actions.Children.Add(edit);
        actions.Children.Add(del);
        Grid.SetColumn(actions, 2);
        head.Children.Add(actions);
        sp.Children.Add(head);

        var pb = new ProgressBar
        {
            Minimum = 0,
            Maximum = 100,
            Value = a.ProgressPercent,
            ShowError = a.Stage == ApplicationStage.Rejected,
            ShowPaused = a.Stage == ApplicationStage.Cancelled
        };
        sp.Children.Add(pb);

        if (!string.IsNullOrWhiteSpace(a.ReferenceNumber))
            sp.Children.Add(new TextBlock { Text = "Ref: " + a.ReferenceNumber, FontSize = 11 });
        if (!string.IsNullOrWhiteSpace(a.Notes))
            sp.Children.Add(new TextBlock
            {
                Text = a.Notes, FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

        sp.Children.Add(new TextBlock
        {
            Foreground = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"],
            FontSize = 10,
            Text = "Click to view full details and attach documents"
        });

        btn.Content = sp;
        return btn;
    }

    // ---------- styled Expander used by the Add/Edit Traveler dialog ----------
    private static Expander MkSectionExpander(string header, bool open, FrameworkElement content)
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

    private async Task ShowEditor(Person p, bool isNew)
    {
        var dialog = new ContentDialog
        {
            Title = isNew ? "Add Traveler" : "Edit Traveler",
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = this.XamlRoot,
            RequestedTheme = (this.XamlRoot?.Content as FrameworkElement)?.ActualTheme ?? this.ActualTheme
        };
        var nameBox = new TextBox
        {
            Header = "Full name",
            Text = p.FullName,
            PlaceholderText = "e.g. Jane Smith",
            MinWidth = 460
        };
        nameBox.GotFocus += (_, _) => nameBox.SelectAll();
        if (isNew) nameBox.Loaded += (_, _) => nameBox.Focus(FocusState.Programmatic);

        var ocrBtn = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 4, 0, 0),
            Padding = new Thickness(12, 6, 14, 6)
        };
        ocrBtn.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new FontIcon
                {
                    Glyph = "",
                    FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe Fluent Icons"),
                    FontSize = 16,
                    VerticalAlignment = VerticalAlignment.Center
                },
                new TextBlock
                {
                    Text = "Scan passport (OCR)",
                    VerticalAlignment = VerticalAlignment.Center
                }
            }
        };
        var ocrResultText = new TextBlock
        {
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap
        };

        var passportBox = new TextBox
        {
            Header = "Passport number",
            Text = p.PassportNumber,
            PlaceholderText = "e.g. P12345678",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        passportBox.GotFocus += (_, _) => passportBox.SelectAll();
        var natCombo = new AutoSuggestBox
        {
            Header = "Nationality",
            Text = p.Nationality,
            ItemsSource = _countries,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        natCombo.TextChanged += (s, args) =>
        {
            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
            // No Take cap — with ~200 countries the AutoSuggest can scroll the
            // full filtered set. Capping at 20 hid valid matches when the user
            // typed a less-common letter or substring.
            var q = s.Text ?? string.Empty;
            s.ItemsSource = string.IsNullOrWhiteSpace(q)
                ? _countries.OrderBy(c => c).ToList()
                : _countries
                    .Where(c => c.Contains(q, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(c => c.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(c => c)
                    .ToList();
        };
        natCombo.SuggestionChosen += (s, a) => { if (a.SelectedItem is string str) s.Text = str; };
        var issBox = new CalendarDatePicker { Header = "Passport issued", Date = p.PassportIssued, HorizontalAlignment = HorizontalAlignment.Stretch };
        var expBox = new CalendarDatePicker { Header = "Passport expiry", Date = p.PassportExpiry, HorizontalAlignment = HorizontalAlignment.Stretch };
        var dobBox = new CalendarDatePicker { Header = "Date of birth", Date = p.DateOfBirth, HorizontalAlignment = HorizontalAlignment.Stretch };
        var notesBox = new TextBox
        {
            Header = "Notes",
            Text = p.Notes,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 70,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        nameBox.MinWidth = 0;
        nameBox.HorizontalAlignment = HorizontalAlignment.Stretch;

        // -------- Identity extras --------
        var sexCombo = new ComboBox
        {
            Header = "Sex",
            ItemsSource = new[] { "(unspecified)", "Male", "Female", "Other" },
            SelectedItem = string.IsNullOrWhiteSpace(p.Sex) ? "(unspecified)" : p.Sex,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var pobBox = new TextBox { Header = "Place of birth", Text = p.PlaceOfBirth, PlaceholderText = "City, Country", HorizontalAlignment = HorizontalAlignment.Stretch };
        var maritalCombo = new ComboBox
        {
            Header = "Marital status",
            ItemsSource = new[] { "(unspecified)", "Single", "Married", "Divorced", "Widowed" },
            SelectedItem = string.IsNullOrWhiteSpace(p.MaritalStatus) ? "(unspecified)" : p.MaritalStatus,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var fatherBox = new TextBox { Header = "Father's name", Text = p.FatherName, HorizontalAlignment = HorizontalAlignment.Stretch };
        var motherBox = new TextBox { Header = "Mother's name", Text = p.MotherName, HorizontalAlignment = HorizontalAlignment.Stretch };
        var religionBox = new TextBox { Header = "Religion", Text = p.Religion, PlaceholderText = "as stated on application", HorizontalAlignment = HorizontalAlignment.Stretch };
        var otherNatsBox = new TextBox { Header = "Other nationalities held (comma-separated)", Text = p.OtherNationalities, PlaceholderText = "leave blank if none", HorizontalAlignment = HorizontalAlignment.Stretch };
        var identityStack = new StackPanel { Spacing = 10 };
        identityStack.Children.Add(nameBox);
        identityStack.Children.Add(TwoCol(sexCombo, dobBox));
        identityStack.Children.Add(TwoCol(pobBox, maritalCombo));
        identityStack.Children.Add(TwoCol(fatherBox, motherBox));
        identityStack.Children.Add(TwoCol(religionBox, otherNatsBox));
        identityStack.Children.Add(TwoCol(passportBox, natCombo));

        // -------- Passport extras --------
        var passIssPlaceBox = new TextBox { Header = "Passport issued at (authority / city)", Text = p.PassportIssuePlace, HorizontalAlignment = HorizontalAlignment.Stretch };
        var blankPagesBox = new NumberBox
        {
            Header = "Blank pages remaining (Iraq requires 2+)",
            Value = p.PassportBlankPages ?? double.NaN,
            Minimum = 0,
            Maximum = 50,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var passportStack = new StackPanel { Spacing = 10 };
        passportStack.Children.Add(TwoCol(issBox, expBox));
        passportStack.Children.Add(TwoCol(passIssPlaceBox, blankPagesBox));

        // -------- Contact --------
        var emailBox = new TextBox { Header = "Email", Text = p.EmailAddress, PlaceholderText = "name@example.com", HorizontalAlignment = HorizontalAlignment.Stretch };
        var phoneBox = new TextBox { Header = "Phone", Text = p.PhoneNumber, PlaceholderText = "+1 555 0100", HorizontalAlignment = HorizontalAlignment.Stretch };
        var homeBox = new TextBox { Header = "Home address", Text = p.HomeAddress, PlaceholderText = "Street, postal code", HorizontalAlignment = HorizontalAlignment.Stretch };
        var cityBox = new TextBox { Header = "City of residence", Text = p.CityOfResidence, HorizontalAlignment = HorizontalAlignment.Stretch };
        var resCountryBox = new AutoSuggestBox
        {
            Header = "Country of residence",
            Text = p.CountryOfResidence,
            ItemsSource = _countries,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        resCountryBox.TextChanged += (s, args) =>
        {
            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
            var q = s.Text ?? string.Empty;
            s.ItemsSource = string.IsNullOrWhiteSpace(q)
                ? _countries.OrderBy(c => c).ToList()
                : _countries
                    .Where(c => c.Contains(q, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(c => c.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(c => c)
                    .ToList();
        };
        resCountryBox.SuggestionChosen += (s, a) => { if (a.SelectedItem is string str) s.Text = str; };
        var emergNameBox = new TextBox { Header = "Emergency contact — name", Text = p.EmergencyContactName, HorizontalAlignment = HorizontalAlignment.Stretch };
        var emergPhoneBox = new TextBox { Header = "Emergency contact — phone", Text = p.EmergencyContactPhone, PlaceholderText = "+1 555 0100", HorizontalAlignment = HorizontalAlignment.Stretch };
        var contactStack = new StackPanel { Spacing = 10 };
        contactStack.Children.Add(TwoCol(emailBox, phoneBox));
        contactStack.Children.Add(homeBox);
        contactStack.Children.Add(TwoCol(cityBox, resCountryBox));
        contactStack.Children.Add(TwoCol(emergNameBox, emergPhoneBox));

        // -------- Employment & purpose (drives Iraqi visa category match) --------
        var professionBox = new TextBox { Header = "Profession / job title", Text = p.Profession, PlaceholderText = "e.g. Field Engineer", HorizontalAlignment = HorizontalAlignment.Stretch };
        var employerBox = new TextBox { Header = "Employer", Text = p.EmployerName, PlaceholderText = "e.g. Acme Engineering", HorizontalAlignment = HorizontalAlignment.Stretch };
        var sponsorBox = new TextBox { Header = "Sponsor in Iraq", Text = p.SponsorInIraq, PlaceholderText = "e.g. Employer / End Customer / Self", HorizontalAlignment = HorizontalAlignment.Stretch };
        // Iraq electronic-visa routes (4 e-Visa routes,
        // excluding Route C VOA which is issued at arrival, not applied for).
        var iraqRouteNames = new[]
        {
            "(unspecified)",
            "ELECTRONIC EMERGENCY VISA",
            "ELECTRONIC VISIT VISA",
            "ELECTRONIC ORDINARY VISA",
            "ELECTRONIC WORK VISA",
        };
        string IraqRouteFor(VisaCategory? c) => c switch
        {
            VisaCategory.Work        => "ELECTRONIC EMERGENCY VISA",
            VisaCategory.Business    => "ELECTRONIC VISIT VISA",
            VisaCategory.HighSkilled => "ELECTRONIC ORDINARY VISA",
            VisaCategory.Residency   => "ELECTRONIC WORK VISA",
            _                        => "(unspecified)"
        };
        var intendedCatCombo = new ComboBox
        {
            Header = "Intended visa category",
            ItemsSource = iraqRouteNames,
            SelectedItem = IraqRouteFor(p.IntendedVisaCategory),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var purposeBox = new TextBox
        {
            Header = "Purpose of visit",
            Text = p.PurposeOfVisit,
            PlaceholderText = "e.g. Site commissioning for a client",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 60,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        // Curated list of Iraqi electric-power sector destinations (thermal,
        // gas, hydro, substations + company offices). Users can
        // still type a site that isn't in the list — the AutoSuggestBox is editable.
        var iraqPowerSites = new[]
        {
            // Baghdad area
            "Daura Power Plant — Baghdad",
            "Baghdad South Power Plant",
            "Al-Quds Power Plant — Baghdad",
            "Al-Sadr Thermal Power Plant — Baghdad",
            "Al-Mansuriya Gas Power Plant — Diyala",
            // Basra & southern Iraq
            "Hartha Power Plant — Basra",
            "Al-Najibiya Power Plant — Basra",
            "Khor Al-Zubair Power Plant — Basra",
            "Rumaila Power Plant — Basra",
            "Rumaila Oil Field (power island) — Basra",
            "Shatt Al-Basrah Power Plant — Basra",
            "West Qurna Power Plant — Basra",
            "Zubair Field Power Island — Basra",
            // Central / Anbar / Salahuddin
            "Mussayib Thermal Power Plant — Babil",
            "Karbala Combined-Cycle Power Plant",
            "Najaf Power Plant",
            "Samarra Gas Power Plant — Salahuddin",
            "Bayji Thermal Power Plant — Salahuddin",
            "Haditha Hydroelectric Dam — Anbar",
            "Al-Anbar Gas Power Plant",
            // Northern Iraq (federal)
            "Kirkuk Gas Power Plant",
            "Mosul Gas Power Plant — Nineveh",
            "Mosul Dam Hydroelectric — Nineveh",
            // Kurdistan Region (KRG)
            "Erbil Gas Power Plant (Khabat) — KRG",
            "Bazian Power Plant — Sulaymaniyah, KRG",
            "Tasluja Power Plant — Sulaymaniyah, KRG",
            "Dukan Dam Hydroelectric — Sulaymaniyah, KRG",
            "Darbandikhan Dam Hydroelectric — Sulaymaniyah, KRG",
            "Dohuk Gas Power Plant — KRG",
            "Chamchamal Power Plant — KRG",
            // Substations / transmission
            "Baghdad East 400kV Substation",
            "Mussayib 400kV Substation",
            "Basra North 400kV Substation",
            "Kirkuk 400kV Substation",
            // Office / corporate
            "Company office — Baghdad",
            "Company office — Basra",
            "Company office — Erbil",
            "End-customer site (specify in notes)",
            "Other"
        };
        var destSiteBox = new AutoSuggestBox
        {
            Header = "Destination site",
            Text = p.DestinationSite,
            PlaceholderText = "Pick a site or type your own",
            ItemsSource = iraqPowerSites,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        destSiteBox.GotFocus += (s, _) =>
        {
            // Show the full list on focus when empty so users see what's available.
            if (string.IsNullOrWhiteSpace(((AutoSuggestBox)s).Text))
                ((AutoSuggestBox)s).ItemsSource = iraqPowerSites;
        };
        destSiteBox.TextChanged += (s, args) =>
        {
            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
            var q = s.Text ?? string.Empty;
            s.ItemsSource = string.IsNullOrWhiteSpace(q)
                ? iraqPowerSites
                : iraqPowerSites
                    .Where(x => x.Contains(q, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(x => x.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(x => x)
                    .ToArray();
        };
        destSiteBox.SuggestionChosen += (s, a) => { if (a.SelectedItem is string str) s.Text = str; };
        var addrIqBox = new TextBox
        {
            Header = "Address in Iraq (hotel / sponsor address while in country)",
            Text = p.AddressInIraq,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 50,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var invNameBox = new TextBox { Header = "Inviter / reference in Iraq — name", Text = p.InviterName, HorizontalAlignment = HorizontalAlignment.Stretch };
        var invPhoneBox = new TextBox { Header = "Inviter / reference — phone", Text = p.InviterPhone, HorizontalAlignment = HorizontalAlignment.Stretch };
        var portOptions = new[] { "(unspecified)", "Baghdad (BGW)", "Basra (BSR)", "Erbil (EBL)", "Sulaymaniyah (ISU)", "Najaf (NJF)", "Mosul (OSM)", "Land border", "Other" };
        var portCombo = new ComboBox
        {
            Header = "Arrival airport / port of entry",
            ItemsSource = portOptions,
            SelectedItem = string.IsNullOrWhiteSpace(p.ArrivalPortOfEntry)
                ? "(unspecified)"
                : (portOptions.Contains(p.ArrivalPortOfEntry) ? p.ArrivalPortOfEntry : "Other"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var portCustomBox = new TextBox
        {
            Header = "Port of entry (if Other)",
            Text = portOptions.Contains(p.ArrivalPortOfEntry) ? string.Empty : p.ArrivalPortOfEntry,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var meansOptions = new[] { "(unspecified)", "Self", "Employer", "Sponsor", "Family", "Other" };
        var meansCombo = new ComboBox
        {
            Header = "Means of support during visit",
            ItemsSource = meansOptions,
            SelectedItem = string.IsNullOrWhiteSpace(p.MeansOfSupport)
                ? "(unspecified)"
                : (meansOptions.Contains(p.MeansOfSupport) ? p.MeansOfSupport : "Other"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var travelStartPicker = new CalendarDatePicker
        {
            Header = "Planned travel start",
            Date = p.PlannedTravelStart,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var durDaysBox = new NumberBox
        {
            Header = "Planned duration (days)",
            Value = p.PlannedDurationDays ?? double.NaN,
            Minimum = 0,
            Maximum = 3650,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var employmentStack = new StackPanel { Spacing = 10 };
        employmentStack.Children.Add(TwoCol(professionBox, employerBox));
        employmentStack.Children.Add(TwoCol(sponsorBox, intendedCatCombo));
        employmentStack.Children.Add(purposeBox);
        employmentStack.Children.Add(destSiteBox);
        employmentStack.Children.Add(addrIqBox);
        employmentStack.Children.Add(TwoCol(invNameBox, invPhoneBox));
        employmentStack.Children.Add(TwoCol(portCombo, portCustomBox));
        employmentStack.Children.Add(TwoCol(meansCombo, travelStartPicker));
        employmentStack.Children.Add(durDaysBox);

        // -------- Iraq-specific risk flags --------
        var isrCheck = new CheckBox { Content = "Passport contains Israeli stamp or visa (Iraq refuses)", IsChecked = p.HasIsraeliStamp };
        var krgCheck = new CheckBox { Content = "Traveling to Kurdistan Region (KRG) — separate KRG visa applies", IsChecked = p.TravelingToKurdistan };
        var priorCheck = new CheckBox { Content = "Holds (or held) a prior Iraq visa / has prior overstay", IsChecked = p.PriorIraqVisa };
        var prevVisitsBox = new TextBox
        {
            Header = "Previous Iraq visits — dates / refusals (free text)",
            Text = p.PreviousIraqVisitDates,
            PlaceholderText = "e.g. 2023-04 to 2023-06 (Business); 2024-09 refused",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 50,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var flagsStack = new StackPanel { Spacing = 6 };
        flagsStack.Children.Add(isrCheck);
        flagsStack.Children.Add(krgCheck);
        flagsStack.Children.Add(priorCheck);
        flagsStack.Children.Add(prevVisitsBox);

        // -------- Storage / notes --------
        var storageStack = new StackPanel { Spacing = 10 };
        storageStack.Children.Add(notesBox);

        var stack = new StackPanel { Spacing = 10, Width = 720 };
        stack.Children.Add(ocrBtn);
        stack.Children.Add(ocrResultText);
        stack.Children.Add(MkSectionExpander("1. Identity",                         true,  identityStack));
        stack.Children.Add(MkSectionExpander("2. Passport detail",                  true,  passportStack));
        stack.Children.Add(MkSectionExpander("3. Contact",                          false, contactStack));
        stack.Children.Add(MkSectionExpander("4. Employment & purpose of visit",    true,  employmentStack));
        stack.Children.Add(MkSectionExpander("5. Iraq-specific risk flags",         true,  flagsStack));
        stack.Children.Add(MkSectionExpander("6. Storage & notes",                  false, storageStack));

        ocrBtn.Click += async (_, _) =>
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker
            {
                ViewMode = Windows.Storage.Pickers.PickerViewMode.Thumbnail,
                SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.PicturesLibrary
            };
            picker.FileTypeFilter.Add(".jpg");
            picker.FileTypeFilter.Add(".jpeg");
            picker.FileTypeFilter.Add(".png");
            picker.FileTypeFilter.Add(".bmp");
            picker.FileTypeFilter.Add(".webp");
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(((App)Application.Current).MainWindow());
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
            var file = await picker.PickSingleFileAsync();
            if (file == null) return;
            ocrResultText.Text = "Scanning…";
            try
            {
                var scan = await PassportOcrService.ScanAsync(file);
                int filled = 0;
                if (!string.IsNullOrEmpty(scan.FullName)
                    && string.IsNullOrEmpty(nameBox.Text)) { nameBox.Text = scan.FullName!; filled++; }
                if (!string.IsNullOrEmpty(scan.PassportNumber)
                    && string.IsNullOrEmpty(passportBox.Text)) { passportBox.Text = scan.PassportNumber!; filled++; }
                if (!string.IsNullOrEmpty(scan.Nationality)
                    && string.IsNullOrEmpty(natCombo.Text)) { natCombo.Text = scan.Nationality!; filled++; }
                if (scan.DateOfBirth.HasValue && dobBox.Date == null) { dobBox.Date = scan.DateOfBirth; filled++; }
                if (scan.Expiry.HasValue && expBox.Date == null) { expBox.Date = scan.Expiry; filled++; }
                ocrResultText.Text = filled > 0
                    ? $"Filled {filled} field(s) from scan. Verify before saving."
                    : "Scan completed but no MRZ found. Try a clearer photo of the bottom 2 lines of the passport.";
            }
            catch (Exception ex)
            {
                ocrResultText.Text = "OCR failed: " + ex.Message;
            }
        };
        dialog.Resources["ContentDialogMinWidth"] = 760.0;
        dialog.Resources["ContentDialogMaxWidth"] = 840.0;
        var sv = new ScrollViewer
        {
            Content = stack,
            MaxHeight = 760,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollMode = ScrollMode.Enabled
        };
        dialog.Content = sv;

        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary) return;

        static string CleanCombo(object? selected) =>
            selected is string s && s != "(unspecified)" ? s : string.Empty;

        p.FullName = string.IsNullOrWhiteSpace(nameBox.Text) ? "Unnamed" : nameBox.Text.Trim();
        p.PassportNumber = passportBox.Text?.Trim() ?? "";
        p.Nationality = natCombo.Text?.Trim() ?? "";
        p.PassportIssued = issBox.Date?.DateTime;
        p.PassportExpiry = expBox.Date?.DateTime;
        p.DateOfBirth = dobBox.Date?.DateTime;
        p.Notes = notesBox.Text?.Trim() ?? "";

        p.Sex = CleanCombo(sexCombo.SelectedItem);
        p.PlaceOfBirth = pobBox.Text?.Trim() ?? "";
        p.MaritalStatus = CleanCombo(maritalCombo.SelectedItem);

        p.PassportIssuePlace = passIssPlaceBox.Text?.Trim() ?? "";
        p.PassportBlankPages = double.IsNaN(blankPagesBox.Value) ? (int?)null : (int)blankPagesBox.Value;

        p.EmailAddress = emailBox.Text?.Trim() ?? "";
        p.PhoneNumber = phoneBox.Text?.Trim() ?? "";
        p.HomeAddress = homeBox.Text?.Trim() ?? "";
        p.CityOfResidence = cityBox.Text?.Trim() ?? "";
        p.CountryOfResidence = resCountryBox.Text?.Trim() ?? "";

        p.Profession = professionBox.Text?.Trim() ?? "";
        p.EmployerName = employerBox.Text?.Trim() ?? "";
        p.SponsorInIraq = sponsorBox.Text?.Trim() ?? "";
        var intendedSel = intendedCatCombo.SelectedItem as string;
        p.IntendedVisaCategory = intendedSel switch
        {
            "ELECTRONIC EMERGENCY VISA" => VisaCategory.Work,
            "ELECTRONIC VISIT VISA"     => VisaCategory.Business,
            "ELECTRONIC ORDINARY VISA"  => VisaCategory.HighSkilled,
            "ELECTRONIC WORK VISA"      => VisaCategory.Residency,
            _                           => (VisaCategory?)null
        };
        p.PurposeOfVisit = purposeBox.Text?.Trim() ?? "";
        p.DestinationSite = destSiteBox.Text?.Trim() ?? "";
        p.PlannedTravelStart = travelStartPicker.Date?.DateTime;
        p.PlannedDurationDays = double.IsNaN(durDaysBox.Value) ? (int?)null : (int)durDaysBox.Value;

        p.HasIsraeliStamp = isrCheck.IsChecked == true;
        p.TravelingToKurdistan = krgCheck.IsChecked == true;
        p.PriorIraqVisa = priorCheck.IsChecked == true;

        p.FatherName = fatherBox.Text?.Trim() ?? "";
        p.MotherName = motherBox.Text?.Trim() ?? "";
        p.Religion = religionBox.Text?.Trim() ?? "";
        p.OtherNationalities = otherNatsBox.Text?.Trim() ?? "";

        p.AddressInIraq = addrIqBox.Text?.Trim() ?? "";
        p.InviterName = invNameBox.Text?.Trim() ?? "";
        p.InviterPhone = invPhoneBox.Text?.Trim() ?? "";

        var portSel = CleanCombo(portCombo.SelectedItem);
        p.ArrivalPortOfEntry = portSel == "Other"
            ? (portCustomBox.Text?.Trim() ?? "")
            : portSel;

        p.MeansOfSupport = CleanCombo(meansCombo.SelectedItem);
        p.EmergencyContactName = emergNameBox.Text?.Trim() ?? "";
        p.EmergencyContactPhone = emergPhoneBox.Text?.Trim() ?? "";
        p.PreviousIraqVisitDates = prevVisitsBox.Text?.Trim() ?? "";

        int id = p.Id;
        if (isNew)
            id = await AppServices.People.AddPersonAsync(p);
        else
            await AppServices.People.UpdatePersonAsync(p);

        ShowStatus(InfoBarSeverity.Success, isNew ? "Traveler added" : "Traveler updated", p.FullName);
        await Refresh(id);
    }

    private async Task DeletePerson(Person p)
    {
        var confirm = new ContentDialog
        {
            Title = $"Delete {p.FullName}?",
            Content = "This removes the traveler, their travel history, and any tracked applications.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = this.XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;
        await AppServices.People.DeletePersonAsync(p.Id);
        ShowStatus(InfoBarSeverity.Informational, "Removed", p.FullName);
        await Refresh();
    }

    private async Task ShowTravelEditor(Person person, TravelLog? existing)
    {
        var log = existing ?? new TravelLog
        {
            PersonId = person.Id,
            EntryDate = DateTime.UtcNow.Date,
            VisaType = VisaCategory.Tourist
        };
        var dialog = new ContentDialog
        {
            Title = existing == null ? "Add travel log" : "Edit travel log",
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = this.XamlRoot
        };
        var destBox = new AutoSuggestBox { Header = "Destination country", Text = log.DestinationCountry, MinWidth = 460, ItemsSource = _countries };
        destBox.TextChanged += (s, args) =>
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
                s.ItemsSource = string.IsNullOrWhiteSpace(s.Text)
                    ? _countries.Take(20).ToList()
                    : _countries.Where(c => c.Contains(s.Text, StringComparison.OrdinalIgnoreCase)).Take(20).ToList();
        };
        destBox.SuggestionChosen += (s, a) => { if (a.SelectedItem is string str) s.Text = str; };
        var entryPicker = new CalendarDatePicker { Header = "Entry date", Date = log.EntryDate };
        var exitPicker = new CalendarDatePicker { Header = "Exit date (leave blank if currently there)", Date = log.ExitDate };
        var visaCombo = new ComboBox
        {
            Header = "Visa type",
            ItemsSource = Enum.GetNames<VisaCategory>(),
            SelectedItem = log.VisaType.ToString()
        };
        var entryPortBox = new TextBox
        {
            Header = "Entry port (e.g. Paris CDG, Dubai DXB)",
            Text = log.EntryPort,
            PlaceholderText = "City + airport code"
        };
        var exitPortBox = new TextBox
        {
            Header = "Exit port",
            Text = log.ExitPort,
            PlaceholderText = "(blank if same)"
        };

        // Optional link to a tracked application
        var apps = await AppServices.People.ListApplicationsAsync(person.Id);
        var appCombo = new ComboBox
        {
            Header = "Used visa application (optional — for multi-entry tracking)",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = "None"
        };
        appCombo.Items.Add(new ComboBoxItem { Content = "(none)", Tag = (int?)null });
        foreach (var a in apps)
        {
            appCombo.Items.Add(new ComboBoxItem
            {
                Content = $"{a.DestinationCountry} · {a.VisaCategory} · {a.StageDisplay}",
                Tag = (int?)a.Id
            });
        }
        appCombo.SelectedIndex = 0;
        if (log.ApplicationTrackerId.HasValue)
        {
            for (int i = 0; i < appCombo.Items.Count; i++)
            {
                if (appCombo.Items[i] is ComboBoxItem ci && (int?)ci.Tag == log.ApplicationTrackerId)
                {
                    appCombo.SelectedIndex = i;
                    break;
                }
            }
        }

        var refBox = new TextBox { Header = "Reference / notes", Text = log.VisaReference, MinWidth = 460 };
        var notesBox = new TextBox { Header = "Notes", Text = log.Notes, AcceptsReturn = true, MinHeight = 60, MinWidth = 460 };
        // stretch the inline pickers to fill the wider canvas
        entryPicker.HorizontalAlignment = HorizontalAlignment.Stretch;
        exitPicker.HorizontalAlignment = HorizontalAlignment.Stretch;
        visaCombo.HorizontalAlignment = HorizontalAlignment.Stretch;
        appCombo.HorizontalAlignment = HorizontalAlignment.Stretch;
        var sp = new StackPanel { Spacing = 8, MinWidth = 480 };
        sp.Children.Add(destBox);
        sp.Children.Add(TwoCol(entryPicker, exitPicker));
        sp.Children.Add(TwoCol(entryPortBox, exitPortBox));
        sp.Children.Add(TwoCol(visaCombo, appCombo));
        sp.Children.Add(refBox);
        sp.Children.Add(notesBox);
        dialog.Content = new ScrollViewer
        {
            Content = sp,
            MaxHeight = 540,
            MinWidth = 500,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        log.DestinationCountry = destBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(log.DestinationCountry)) return;
        log.EntryDate = entryPicker.Date?.DateTime ?? DateTime.UtcNow.Date;
        log.ExitDate = exitPicker.Date?.DateTime;
        log.VisaType = Enum.Parse<VisaCategory>((string)visaCombo.SelectedItem);
        log.VisaReference = refBox.Text?.Trim() ?? "";
        log.Notes = notesBox.Text?.Trim() ?? "";
        log.EntryPort = entryPortBox.Text?.Trim() ?? "";
        log.ExitPort = exitPortBox.Text?.Trim() ?? "";
        log.ApplicationTrackerId = (appCombo.SelectedItem as ComboBoxItem)?.Tag as int?;
        if (existing == null)
            await AppServices.People.AddTravelLogAsync(log);
        else
            await AppServices.People.UpdateTravelLogAsync(log);
        await ShowPerson(person);
    }

    /// <summary>Maps a stage to the section number (1-11) of the editor dialog it belongs to.
    /// Each click lands on a section with its own fields, so adjacent stages
    /// (Letter req vs Letter ok, Decision vs Issued) require distinct filling steps.</summary>
    private static int SectionForStage(ApplicationStage s) => s switch
    {
        ApplicationStage.Planning => 7,                  // Submission timeline
        ApplicationStage.DocumentGathering => 11,        // Supporting documents
        ApplicationStage.ApprovalLetterRequested => 4,   // Letter request (date + ref)
        ApplicationStage.ApprovalLetterReceived => 5,    // Letter received (number + dates)
        ApplicationStage.Submitted => 7,                 // Submission timeline (Submitted date)
        ApplicationStage.Biometrics => 7,
        ApplicationStage.InterviewScheduled => 7,
        ApplicationStage.AwaitingDecision => 8,          // Decision step
        ApplicationStage.Approved => 8,                  // Decision step
        ApplicationStage.Rejected => 8,                  // Decision step (refusal reason)
        ApplicationStage.Issued => 9,                    // Issuance step (visa sticker)
        ApplicationStage.PostArrivalRegistration => 10,  // Post-arrival & exit
        ApplicationStage.Closed => 7,
        ApplicationStage.Cancelled => 7,
        _ => 1
    };

    private async Task ShowApplicationEditor(Person person, ApplicationTracker? existing,
                                              ApplicationStage? focusStage = null)
    {
        var app = existing ?? new ApplicationTracker
        {
            PersonId = person.Id,
            DestinationCountry = string.Empty,
            Stage = ApplicationStage.Planning
        };
        var dialog = new ContentDialog
        {
            Title = existing == null ? "Track new application" : "Edit application",
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = this.XamlRoot,
            RequestedTheme = (this.XamlRoot?.Content as FrameworkElement)?.ActualTheme ?? this.ActualTheme
        };

        static string CleanCombo(object? selected) =>
            selected is string s && s != "(unspecified)" ? s : string.Empty;

        // ----- 1. Identification -----
        var destBox = new AutoSuggestBox { Header = "Destination country", Text = app.DestinationCountry, ItemsSource = _countries, HorizontalAlignment = HorizontalAlignment.Stretch };
        destBox.TextChanged += (s, args) =>
        {
            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
            var q = s.Text ?? string.Empty;
            s.ItemsSource = string.IsNullOrWhiteSpace(q)
                ? _countries.OrderBy(c => c).ToList()
                : _countries
                    .Where(c => c.Contains(q, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(c => c.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(c => c)
                    .ToList();
        };
        destBox.SuggestionChosen += (s, a) => { if (a.SelectedItem is string str) s.Text = str; };
        var catCombo = new ComboBox
        {
            Header = "Visa category",
            ItemsSource = Enum.GetNames<VisaCategory>(),
            SelectedItem = app.VisaCategory.ToString(),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var routeOptions = new[] { "(none)", "A — VOA $202", "B — VOA $118", "C — VOA $156", "D — e-Ordinary $159", "E — Work $242" };
        string MapRouteForDisplay(string letter) => letter switch
        {
            "A" => "A — VOA $202",
            "B" => "B — VOA $118",
            "C" => "C — VOA $156",
            "D" => "D — e-Ordinary $159",
            "E" => "E — Work $242",
            _ => "(none)"
        };
        var routeCombo = new ComboBox
        {
            Header = "Iraq route letter",
            ItemsSource = routeOptions,
            SelectedItem = MapRouteForDisplay(app.RouteLetter),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var channelOptions = new[] { "(unspecified)", "Iraq e-Visa portal", "Iraqi Embassy / Consulate", "Visa on arrival", "Sponsor-submitted", "Other" };
        var channelCombo = new ComboBox
        {
            Header = "Application channel",
            ItemsSource = channelOptions,
            SelectedItem = string.IsNullOrWhiteSpace(app.ApplicationChannel)
                ? "(unspecified)"
                : (channelOptions.Contains(app.ApplicationChannel) ? app.ApplicationChannel : "Other"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var portalBox = new TextBox { Header = "Portal URL (if eVisa)", Text = app.ApplicationPortalUrl, PlaceholderText = "https://...", HorizontalAlignment = HorizontalAlignment.Stretch };
        var idStack = new StackPanel { Spacing = 10 };
        idStack.Children.Add(destBox);
        idStack.Children.Add(TwoCol(catCombo, routeCombo));
        idStack.Children.Add(TwoCol(channelCombo, portalBox));

        // ----- 2. Sponsor & reference -----
        // Three sponsor types per the Iraq visa rules: Self (VOA routes A/B/C),
        // Employer (routes D/E), End Customer (sponsored business/work).
        var sponsorOptions = new[] { "(unspecified)", "Self", "Employer", "End Customer" };
        var sponsorAppCombo = new ComboBox
        {
            Header = "Sponsor on application",
            ItemsSource = sponsorOptions,
            SelectedItem = string.IsNullOrWhiteSpace(app.SponsorOnApplication)
                ? "(unspecified)"
                : (sponsorOptions.Contains(app.SponsorOnApplication) ? app.SponsorOnApplication : "(unspecified)"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var refBox = new TextBox { Header = "Application reference number", Text = app.ReferenceNumber, HorizontalAlignment = HorizontalAlignment.Stretch };
        var sponsorStack = new StackPanel { Spacing = 10 };
        sponsorStack.Children.Add(TwoCol(sponsorAppCombo, refBox));

        // ----- Allowed activities (per the Iraq visa rules) -----
        var actHands = new CheckBox { Content = "Hands-on work", IsChecked = app.ActivityHandsOnWork };
        var actClass = new CheckBox { Content = "Receive classroom training", IsChecked = app.ActivityClassroomTraining };
        var actOjt = new CheckBox { Content = "OJT (on-the-job training)", IsChecked = app.ActivityOJT };
        var actProv = new CheckBox { Content = "Provide training", IsChecked = app.ActivityProvideTraining };
        var actMeet = new CheckBox { Content = "Attend business meetings", IsChecked = app.ActivityBusinessMeetings };
        var actTech = new CheckBox { Content = "Technical advice", IsChecked = app.ActivityTechnicalAdvice };
        var actGrid = new Grid { ColumnSpacing = 8, RowSpacing = 4 };
        actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        actGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var actBoxes = new[] { actHands, actClass, actOjt, actProv, actMeet, actTech };
        for (int k = 0; k < actBoxes.Length; k++)
        {
            if (actGrid.RowDefinitions.Count <= k / 2)
                actGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(actBoxes[k], k / 2);
            Grid.SetColumn(actBoxes[k], k % 2);
            actGrid.Children.Add(actBoxes[k]);
        }
        var activityStack = new StackPanel { Spacing = 10 };
        activityStack.Children.Add(actGrid);

        // ----- Approval letter request (step before the letter arrives) -----
        var alReqDatePicker = new CalendarDatePicker { Header = "Letter request date", Date = app.ApprovalLetterRequestDate, HorizontalAlignment = HorizontalAlignment.Stretch };
        var alReqRefBox = new TextBox { Header = "Letter request reference / ticket #", Text = app.ApprovalLetterRequestRef, PlaceholderText = "Portal ticket / sponsor reference", HorizontalAlignment = HorizontalAlignment.Stretch };
        var alReqHint = new TextBlock
        {
            Text = "Capture the date you lodged the pre-approval request and any ticket / reference from the eVisa portal or sponsor.",
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap
        };
        var alRequestStack = new StackPanel { Spacing = 10 };
        alRequestStack.Children.Add(TwoCol(alReqDatePicker, alReqRefBox));
        alRequestStack.Children.Add(alReqHint);

        // ----- Approval letter received (letter in hand, 60-day window) -----
        var alNumberBox = new TextBox { Header = "Approval letter number", Text = app.ApprovalLetterNumber, HorizontalAlignment = HorizontalAlignment.Stretch };
        var alDatePicker = new CalendarDatePicker { Header = "Approval letter issued", Date = app.ApprovalLetterDate, HorizontalAlignment = HorizontalAlignment.Stretch };
        var alExpiryPicker = new CalendarDatePicker { Header = "Approval letter expires", Date = app.ApprovalLetterExpiry, HorizontalAlignment = HorizontalAlignment.Stretch };
        var alHint = new TextBlock
        {
            Text = "Iraq's pre-approval letter must be used to enter within ~60 days of issue.",
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap
        };
        var alStack = new StackPanel { Spacing = 10 };
        alStack.Children.Add(alNumberBox);
        alStack.Children.Add(TwoCol(alDatePicker, alExpiryPicker));
        alStack.Children.Add(alHint);

        // ----- 4. Fees & payment -----
        var govFeeBox = new NumberBox { Header = "Government fee (USD)", Value = (double)app.GovernmentFee, Minimum = 0, Maximum = 100000, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, HorizontalAlignment = HorizontalAlignment.Stretch };
        var govPaidCheck = new CheckBox { Content = "Government fee paid", IsChecked = app.GovernmentFeePaid };
        var svcFeeBox = new NumberBox { Header = "Service / visa-agent fee (USD)", Value = (double)app.ServiceFee, Minimum = 0, Maximum = 100000, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, HorizontalAlignment = HorizontalAlignment.Stretch };
        var svcPaidCheck = new CheckBox { Content = "Service fee paid", IsChecked = app.ServiceFeePaid };
        var payRefBox = new TextBox { Header = "Payment reference / receipt #", Text = app.PaymentReference, HorizontalAlignment = HorizontalAlignment.Stretch };
        var feeStack = new StackPanel { Spacing = 10 };
        feeStack.Children.Add(TwoCol(govFeeBox, svcFeeBox));
        var feeChecks = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 20 };
        feeChecks.Children.Add(govPaidCheck);
        feeChecks.Children.Add(svcPaidCheck);
        feeStack.Children.Add(feeChecks);
        feeStack.Children.Add(payRefBox);

        // ----- 5. Submission timeline -----
        // Restrict the Stage combo to legal next stages (state-machine + route-aware).
        // If we were opened by clicking a timeline circle, ALWAYS include the
        // clicked stage even when it's multi-hop away — the click is an explicit
        // intent to jump. SaveAsync(allowSkip: true) below records the skip in
        // the audit history with note "[Direct jump] ...".
        var allowedList = AppServices.Applications.AllowedNextStages(app).ToList();
        if (focusStage.HasValue && !allowedList.Contains(focusStage.Value))
            allowedList.Add(focusStage.Value);
        var allowedStages = allowedList.Select(s => s.ToString()).ToArray();
        var preselect = focusStage?.ToString() ?? app.Stage.ToString();
        var stageCombo = new ComboBox
        {
            Header = "Stage",
            ItemsSource = allowedStages,
            SelectedItem = preselect,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var planPicker = new CalendarDatePicker { Header = "Planned travel date", Date = app.PlannedTravelDate, HorizontalAlignment = HorizontalAlignment.Stretch };
        var apptPicker = new CalendarDatePicker { Header = "Appointment / biometrics", Date = app.AppointmentDate, HorizontalAlignment = HorizontalAlignment.Stretch };
        var subPicker = new CalendarDatePicker { Header = "Submitted date", Date = app.SubmittedDate, HorizontalAlignment = HorizontalAlignment.Stretch };
        var decPicker = new CalendarDatePicker { Header = "Decision date", Date = app.DecisionDate, HorizontalAlignment = HorizontalAlignment.Stretch };
        var issPicker = new CalendarDatePicker { Header = "Issued date", Date = app.IssuedDate, HorizontalAlignment = HorizontalAlignment.Stretch };
        var expPicker = new CalendarDatePicker { Header = "Visa expiry date", Date = app.VisaExpiryDate, HorizontalAlignment = HorizontalAlignment.Stretch };
        var timelineStack = new StackPanel { Spacing = 10 };
        timelineStack.Children.Add(stageCombo);
        timelineStack.Children.Add(TwoCol(planPicker, apptPicker));
        timelineStack.Children.Add(TwoCol(subPicker, decPicker));
        timelineStack.Children.Add(TwoCol(issPicker, expPicker));

        // ----- 6. Decision & issuance -----
        var entriesOptions = new[] { "(unspecified)", "Single", "Multiple", "Unknown" };
        var entriesCombo = new ComboBox
        {
            Header = "Entries granted",
            ItemsSource = entriesOptions,
            SelectedItem = string.IsNullOrWhiteSpace(app.EntriesGranted)
                ? "(unspecified)"
                : (entriesOptions.Contains(app.EntriesGranted) ? app.EntriesGranted : "Unknown"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var stayDaysBox = new NumberBox
        {
            Header = "Stay length granted (days)",
            Value = app.StayDaysGranted ?? double.NaN,
            Minimum = 0,
            Maximum = 3650,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var refusalBox = new TextBox
        {
            Header = "Refusal reason (if rejected)",
            Text = app.RefusalReason,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 50,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var stickerBox = new TextBox { Header = "Visa sticker / stamp number (post-issuance)", Text = app.VisaStickerNumber, HorizontalAlignment = HorizontalAlignment.Stretch };

        // Decision outcome — drives which detail fields are required.
        var outcomeOptions = new[] { "Pending", "Approved", "Rejected" };
        var outcomeCombo = new ComboBox
        {
            Header = "Decision outcome",
            ItemsSource = outcomeOptions,
            SelectedItem = string.IsNullOrWhiteSpace(app.DecisionOutcome)
                ? "Pending"
                : (outcomeOptions.Contains(app.DecisionOutcome) ? app.DecisionOutcome : "Pending"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        // Approved sub-block (Entries granted + Stay days)
        var approvedBlock = new StackPanel { Spacing = 10 };
        approvedBlock.Children.Add(new TextBlock
        {
            Text = "Approved — capture what was granted",
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.Resources["AccentTextFillColorSecondaryBrush"]
        });
        approvedBlock.Children.Add(TwoCol(entriesCombo, stayDaysBox));
        approvedBlock.Children.Add(new TextBlock
        {
            Text = "Required to mark stage as Approved / Issued: Entries granted + Stay days granted.",
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap
        });

        // Rejected sub-block (refusal reason + appeal info)
        var appealEligibleCheck = new CheckBox { Content = "Appeal eligible", IsChecked = app.AppealEligible };
        var appealDeadlinePicker = new CalendarDatePicker
        {
            Header = "Appeal deadline",
            Date = app.AppealDeadline,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var rejectedBlock = new StackPanel { Spacing = 10 };
        rejectedBlock.Children.Add(new TextBlock
        {
            Text = "Rejected — capture refusal reason + appeal window",
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Microsoft.UI.Colors.OrangeRed)
        });
        rejectedBlock.Children.Add(refusalBox);
        rejectedBlock.Children.Add(TwoCol(appealEligibleCheck, appealDeadlinePicker));
        rejectedBlock.Children.Add(new TextBlock
        {
            Text = "Required to mark stage as Rejected: Refusal reason.",
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap
        });

        // Pending sub-block
        var pendingBlock = new TextBlock
        {
            Text = "Decision is still pending. No detail fields are required yet — fill the matching block once an outcome is recorded.",
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        };

        void RefreshOutcomeVisibility()
        {
            var sel = outcomeCombo.SelectedItem as string;
            pendingBlock.Visibility = sel == "Pending" ? Visibility.Visible : Visibility.Collapsed;
            approvedBlock.Visibility = sel == "Approved" ? Visibility.Visible : Visibility.Collapsed;
            rejectedBlock.Visibility = sel == "Rejected" ? Visibility.Visible : Visibility.Collapsed;
        }
        outcomeCombo.SelectionChanged += (_, _) => RefreshOutcomeVisibility();
        RefreshOutcomeVisibility();

        var decisionStack = new StackPanel { Spacing = 10 };
        decisionStack.Children.Add(outcomeCombo);
        decisionStack.Children.Add(pendingBlock);
        decisionStack.Children.Add(approvedBlock);
        decisionStack.Children.Add(rejectedBlock);

        // Issuance step: the physical sticker / stamp number captured AFTER the
        // visa is collected. Separate section so clicking the "Issued" circle
        // lands you on a different filling step than "Approved".
        var issuanceStack = new StackPanel { Spacing = 10 };
        issuanceStack.Children.Add(stickerBox);
        issuanceStack.Children.Add(new TextBlock
        {
            Text = "Issuance details — fill once the physical visa is in hand. " +
                   "Issued date and Visa expiry are captured in section 6 (Submission timeline).",
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap
        });

        // ----- 7. Post-arrival & exit -----
        var portOptions = new[] { "(unspecified)", "Baghdad (BGW)", "Basra (BSR)", "Erbil (EBL)", "Sulaymaniyah (ISU)", "Najaf (NJF)", "Mosul (OSM)", "Land border", "Other" };
        var portUsedCombo = new ComboBox
        {
            Header = "Port of entry used",
            ItemsSource = portOptions,
            SelectedItem = string.IsNullOrWhiteSpace(app.PortOfEntryUsed)
                ? "(unspecified)"
                : (portOptions.Contains(app.PortOfEntryUsed) ? app.PortOfEntryUsed : "Other"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var postMobCheck = new CheckBox { Content = "Arrival registration completed (with sponsor)", IsChecked = app.PostMobRegistrationDone };
        var extAppliedCheck = new CheckBox { Content = "In-country extension applied", IsChecked = app.InCountryExtensionApplied };
        var extDatePicker = new CalendarDatePicker { Header = "Extension date (if applied)", Date = app.ExtensionDate, HorizontalAlignment = HorizontalAlignment.Stretch };
        var exitClearanceCheck = new CheckBox { Content = "Exit clearance required on departure", IsChecked = app.ExitClearanceRequired };
        var postStack = new StackPanel { Spacing = 10 };
        postStack.Children.Add(portUsedCombo);
        postStack.Children.Add(postMobCheck);
        postStack.Children.Add(TwoCol(extAppliedCheck, extDatePicker));
        postStack.Children.Add(exitClearanceCheck);

        // ----- 8. Supporting documents (Iraq application requirements) -----
        var photoCheck = new CheckBox { Content = "Photo (white background) provided", IsChecked = app.PhotoProvided };
        var policeCheck = new CheckBox { Content = "Police clearance certificate provided", IsChecked = app.PoliceClearanceProvided };
        var medCheck = new CheckBox { Content = "Medical clearance provided", IsChecked = app.MedicalClearanceProvided };
        var insCheck = new CheckBox { Content = "Travel / health insurance provided", IsChecked = app.InsuranceProvided };
        var retCheck = new CheckBox { Content = "Return / onward ticket provided", IsChecked = app.ReturnTicketProvided };
        var accomCheck = new CheckBox { Content = "Accommodation / hotel booking provided", IsChecked = app.AccommodationProofProvided };
        var finCheck = new CheckBox { Content = "Financial proof (bank statement) provided", IsChecked = app.FinancialProofProvided };
        var yellowCheck = new CheckBox { Content = "Yellow fever certificate provided", IsChecked = app.YellowFeverCertProvided };
        var docGrid = new Grid { ColumnSpacing = 8, RowSpacing = 4 };
        docGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        docGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var docBoxes = new[] { photoCheck, policeCheck, medCheck, insCheck, retCheck, accomCheck, finCheck, yellowCheck };
        for (int k = 0; k < docBoxes.Length; k++)
        {
            if (docGrid.RowDefinitions.Count <= k / 2)
                docGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(docBoxes[k], k / 2);
            Grid.SetColumn(docBoxes[k], k % 2);
            docGrid.Children.Add(docBoxes[k]);
        }
        var docStatusBox = new TextBox
        {
            Header = "Other documents / free-text checklist (one item per line)",
            Text = app.DocChecklistStatus,
            PlaceholderText = "1. Employer letter\n2. Sponsor invitation letter\n3. Custom item",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 80,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var notesBox = new TextBox { Header = "Notes", Text = app.Notes, AcceptsReturn = true, MinHeight = 60, HorizontalAlignment = HorizontalAlignment.Stretch };
        var docStack = new StackPanel { Spacing = 10 };
        docStack.Children.Add(docGrid);
        docStack.Children.Add(docStatusBox);
        docStack.Children.Add(notesBox);

        // ----- assemble -----
        // If a focusStage was supplied, collapse every other section and
        // expand only the target one so the user lands directly on it.
        int focusSection = focusStage.HasValue ? SectionForStage(focusStage.Value) : 0;
        bool Open(int n, bool defaultOpen) =>
            focusSection == 0 ? defaultOpen : (n == focusSection);

        var ex1  = MkSectionExpander("1. Identification",                       Open(1, true),  idStack);
        var ex2  = MkSectionExpander("2. Sponsor & reference",                  Open(2, true),  sponsorStack);
        var ex3  = MkSectionExpander("3. Allowed activities on this trip",      Open(3, true),  activityStack);
        var ex4  = MkSectionExpander("4. Approval letter — request lodged",     Open(4, true),  alRequestStack);
        var ex5  = MkSectionExpander("5. Approval letter — letter received",    Open(5, true),  alStack);
        var ex6  = MkSectionExpander("6. Fees & payment",                       Open(6, true),  feeStack);
        var ex7  = MkSectionExpander("7. Submission timeline",                  Open(7, true),  timelineStack);
        var ex8  = MkSectionExpander("8. Decision (entries, stay, refusal)",    Open(8, false), decisionStack);
        var ex9  = MkSectionExpander("9. Issuance (visa sticker)",              Open(9, false), issuanceStack);
        var ex10 = MkSectionExpander("10. Post-arrival & exit",                 Open(10, false), postStack);
        var ex11 = MkSectionExpander("11. Supporting documents",                Open(11, false), docStack);

        var sp = new StackPanel { Spacing = 10, Width = 740 };
        sp.Children.Add(ex1);
        sp.Children.Add(ex2);
        sp.Children.Add(ex3);
        sp.Children.Add(ex4);
        sp.Children.Add(ex5);
        sp.Children.Add(ex6);
        sp.Children.Add(ex7);
        sp.Children.Add(ex8);
        sp.Children.Add(ex9);
        sp.Children.Add(ex10);
        sp.Children.Add(ex11);

        // After the dialog renders, scroll the focused section into view.
        if (focusSection > 0)
        {
            var byIdx = new[] { ex1, ex2, ex3, ex4, ex5, ex6, ex7, ex8, ex9, ex10, ex11 };
            var target = byIdx[focusSection - 1];
            target.Loaded += (_, _) =>
            {
                try { target.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = true }); }
                catch { /* if the layout isn't ready yet, the user can still scroll */ }
            };
        }

        dialog.Resources["ContentDialogMinWidth"] = 780.0;
        dialog.Resources["ContentDialogMaxWidth"] = 860.0;
        dialog.Content = new ScrollViewer
        {
            Content = sp,
            MaxHeight = 720,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        app.DestinationCountry = destBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(app.DestinationCountry)) return;
        app.VisaCategory = Enum.Parse<VisaCategory>((string)catCombo.SelectedItem);
        app.Stage = Enum.Parse<ApplicationStage>((string)stageCombo.SelectedItem);
        var routeSel = (string)routeCombo.SelectedItem;
        app.RouteLetter = routeSel.Length > 0 && routeSel != "(none)" ? routeSel.Substring(0, 1) : "";
        app.ApplicationChannel = CleanCombo(channelCombo.SelectedItem);
        app.ApplicationPortalUrl = portalBox.Text?.Trim() ?? "";
        app.SponsorOnApplication = CleanCombo(sponsorAppCombo.SelectedItem);
        app.ReferenceNumber = refBox.Text?.Trim() ?? "";
        app.ApprovalLetterRequestDate = alReqDatePicker.Date?.DateTime;
        app.ApprovalLetterRequestRef = alReqRefBox.Text?.Trim() ?? "";
        app.ApprovalLetterNumber = alNumberBox.Text?.Trim() ?? "";
        app.ApprovalLetterDate = alDatePicker.Date?.DateTime;
        app.ApprovalLetterExpiry = alExpiryPicker.Date?.DateTime;
        app.GovernmentFee = double.IsNaN(govFeeBox.Value) ? 0m : (decimal)govFeeBox.Value;
        app.GovernmentFeePaid = govPaidCheck.IsChecked == true;
        app.ServiceFee = double.IsNaN(svcFeeBox.Value) ? 0m : (decimal)svcFeeBox.Value;
        app.ServiceFeePaid = svcPaidCheck.IsChecked == true;
        app.PaymentReference = payRefBox.Text?.Trim() ?? "";
        app.PlannedTravelDate = planPicker.Date?.DateTime;
        app.AppointmentDate = apptPicker.Date?.DateTime;
        app.SubmittedDate = subPicker.Date?.DateTime;
        app.DecisionDate = decPicker.Date?.DateTime;
        app.IssuedDate = issPicker.Date?.DateTime;
        app.VisaExpiryDate = expPicker.Date?.DateTime;
        app.DecisionOutcome = (outcomeCombo.SelectedItem as string) ?? "Pending";
        app.EntriesGranted = CleanCombo(entriesCombo.SelectedItem);
        app.StayDaysGranted = double.IsNaN(stayDaysBox.Value) ? (int?)null : (int)stayDaysBox.Value;
        app.RefusalReason = refusalBox.Text?.Trim() ?? "";
        app.AppealEligible = appealEligibleCheck.IsChecked == true;
        app.AppealDeadline = appealDeadlinePicker.Date?.DateTime;
        app.PortOfEntryUsed = CleanCombo(portUsedCombo.SelectedItem);
        app.PostMobRegistrationDone = postMobCheck.IsChecked == true;
        app.InCountryExtensionApplied = extAppliedCheck.IsChecked == true;
        app.ExtensionDate = extDatePicker.Date?.DateTime;
        app.ExitClearanceRequired = exitClearanceCheck.IsChecked == true;
        app.DocChecklistStatus = docStatusBox.Text?.Trim() ?? "";
        app.Notes = notesBox.Text?.Trim() ?? "";

        app.ActivityHandsOnWork = actHands.IsChecked == true;
        app.ActivityClassroomTraining = actClass.IsChecked == true;
        app.ActivityOJT = actOjt.IsChecked == true;
        app.ActivityProvideTraining = actProv.IsChecked == true;
        app.ActivityBusinessMeetings = actMeet.IsChecked == true;
        app.ActivityTechnicalAdvice = actTech.IsChecked == true;

        app.VisaStickerNumber = stickerBox.Text?.Trim() ?? "";

        app.PhotoProvided = photoCheck.IsChecked == true;
        app.PoliceClearanceProvided = policeCheck.IsChecked == true;
        app.MedicalClearanceProvided = medCheck.IsChecked == true;
        app.InsuranceProvided = insCheck.IsChecked == true;
        app.ReturnTicketProvided = retCheck.IsChecked == true;
        app.AccommodationProofProvided = accomCheck.IsChecked == true;
        app.FinancialProofProvided = finCheck.IsChecked == true;
        app.YellowFeverCertProvided = yellowCheck.IsChecked == true;

        var desiredStage = Enum.Parse<ApplicationStage>((string)stageCombo.SelectedItem);
        var changedBy = Environment.UserName;
        // If the dialog was opened via a clicked timeline circle, allow a
        // multi-hop "direct jump" so Planning → ApprovalLetterReceived (for
        // example) just works. The skip is recorded in the audit history.
        bool allowSkipFlag = focusStage.HasValue;
        try
        {
            await AppServices.Applications.SaveAsync(
                app, desiredStage, existing == null, changedBy,
                allowSkip: allowSkipFlag);
        }
        catch (ComplianceBlockException cbe)
        {
            // Re-prompt: user can confirm a forced save (records the risk but persists).
            var confirm = new ContentDialog
            {
                Title = "Compliance gate",
                Content = "Cannot move to " + desiredStage + " — missing: " + string.Join(", ", cbe.Missing) + ". Save anyway?",
                PrimaryButtonText = "Save anyway",
                CloseButtonText = "Go back",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = this.XamlRoot
            };
            if (await confirm.ShowAsync() == ContentDialogResult.Primary)
                await AppServices.Applications.SaveAsync(
                    app, desiredStage, existing == null, changedBy,
                    "Forced past compliance gate.", force: true, allowSkip: allowSkipFlag);
            else
                return;
        }
        catch (IllegalTransitionException ite)
        {
            ShowStatus(InfoBarSeverity.Error, "Illegal stage transition",
                $"Cannot move from {ite.From} directly to {ite.To}. Pick a valid next stage.");
            return;
        }
        // Refresh the LEFT list, not just the right panel — an application's
        // stage change can flip the traveler's archived flag (all-cases-closed),
        // which changes the chip.
        // NOTE: the detail-dialog reopen is now handled by the CALLER (the
        // timeline-circle lambda and the Edit-application button), so it fires
        // for BOTH save and cancel — keeping the user inside the detail view
        // regardless of how they exited the editor.
        await Refresh(person.Id);
    }

    /// <summary>
    /// Re-opens the application detail dialog with the latest data for the
    /// given application. Used by both the timeline-circle lambdas and the
    /// "Edit application" button so the detail view stays in sync after any
    /// edit, regardless of save vs cancel.
    /// </summary>
    private async Task ReopenApplicationDetailAsync(Person person, ApplicationTracker app)
    {
        var refreshed = (await AppServices.People.ListApplicationsAsync(person.Id))
            .FirstOrDefault(a => a.Id == app.Id) ?? app;
        var freshPerson = _people.FirstOrDefault(x => x.Id == person.Id) ?? person;
        await ShowApplicationDetailAsync(freshPerson, refreshed);
    }

    private async Task ShowApplicationDetailAsync(Person person, ApplicationTracker app)
    {
        var dialog = new ContentDialog
        {
            Title = $"{app.DestinationCountry} {app.VisaCategory} application",
            CloseButtonText = "Close",
            XamlRoot = this.XamlRoot,
            DefaultButton = ContentDialogButton.Close,
            RequestedTheme = (this.XamlRoot?.Content as FrameworkElement)?.ActualTheme ?? this.ActualTheme
        };
        dialog.Resources["ContentDialogMinWidth"] = 760.0;
        dialog.Resources["ContentDialogMaxWidth"] = 760.0;

        var root = new StackPanel { Spacing = 14, Width = 680 };

        // ═══ Hero card — bordered banner with traveler → destination + stage chip ═══
        root.Children.Add(BuildHeroCard(person, app));

        // ═══ Metric tile row — Stage / Time / Letter (or Visa expiry) ═══
        var (inCurrent, avgForStage) = await AppServices.Applications.StageVelocityAsync(app);
        root.Children.Add(BuildMetricTiles(app, inCurrent, avgForStage));

        // Progress bar (slim, full-width)
        root.Children.Add(new ProgressBar
        {
            Minimum = 0, Maximum = 100, Value = app.ProgressPercent,
            Height = 6,
            ShowError = app.Stage == ApplicationStage.Rejected,
            ShowPaused = app.Stage == ApplicationStage.Cancelled
        });

        // Stages reached via "Save anyway" are flagged in history with a note
        // starting "[Bypassed Compliance]". Surface them as amber "!" dots so
        // the user can see at a glance which steps weren't fully complete.
        // Once the operator fills the missing items afterwards we re-check
        // compliance against the current data and drop the amber flag, so the
        // circle recovers to a green check (no permanent stale "uncomplete" state).
        var historyForBypass = await AppServices.Applications.ListHistoryAsync(app.Id);
        var bypassedStages = historyForBypass
            .Where(h => h.Note != null && h.Note.StartsWith("[Bypassed Compliance]"))
            .Select(h => h.ToStage)
            .ToHashSet();
        foreach (var stage in bypassedStages.ToList())
        {
            if (AppServices.Applications.ComplianceCheck(app, stage).Count == 0)
                bypassedStages.Remove(stage);
        }

        // Horizontal pipeline (done / current / future) — circles are buttons
        // that close this dialog and open the editor with the matching section.
        // After the editor closes (save OR cancel) we re-open the detail
        // dialog with refreshed data so the timeline always reflects the
        // latest state without the user having to click the app card again.
        root.Children.Add(BuildStageTimeline(app, async stage =>
        {
            dialog.Hide();
            await ShowApplicationEditor(person, app, focusStage: stage);
            await ReopenApplicationDetailAsync(person, app);
        }, bypassedStages, historyForBypass));

        // (Velocity is shown in the metric tiles above; no inline line here.)

        // Persisted stage history (audit trail) — rendered inside a subtle card
        var history = await AppServices.Applications.ListHistoryAsync(app.Id);
        if (history.Count > 0)
        {
            root.Children.Add(AppDetailSectionHeader("Stage history"));
            var histCard = new Border
            {
                Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
                BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8, 12, 8)
            };
            var histPanel = new StackPanel { Spacing = 4 };
            foreach (var h in history)
            {
                var line = new TextBlock
                {
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
                };
                var changeText = h.FromStage == h.ToStage
                    ? h.ToStage.ToString()
                    : $"{h.FromStage} → {h.ToStage}";
                line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                {
                    Text = h.ChangedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                    Foreground = (Brush)Application.Current.Resources["AccentTextFillColorSecondaryBrush"]
                });
                line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                {
                    Text = $"  ·  {changeText}",
                    Foreground = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"],
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
                });
                if (!string.IsNullOrWhiteSpace(h.ChangedBy))
                    line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = $"  by {h.ChangedBy}" });
                if (!string.IsNullOrWhiteSpace(h.Note))
                    line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                    {
                        Text = $"  — {h.Note}",
                        FontStyle = Windows.UI.Text.FontStyle.Italic
                    });
                histPanel.Children.Add(line);
            }
            histCard.Child = histPanel;
            root.Children.Add(histCard);
        }

        // ═══ Key dates / decision summary ═══
        var datesPanel = new StackPanel { Spacing = 4 };
        if (app.PlannedTravelDate.HasValue)
            datesPanel.Children.Add(KV("Planned travel", app.PlannedTravelDate.Value.ToString("yyyy-MM-dd")));
        if (app.AppointmentDate.HasValue)
            datesPanel.Children.Add(KV("Appointment", app.AppointmentDate.Value.ToString("yyyy-MM-dd")));
        if (app.SubmittedDate.HasValue)
            datesPanel.Children.Add(KV("Submitted", app.SubmittedDate.Value.ToString("yyyy-MM-dd")));
        if (app.DecisionDate.HasValue)
            datesPanel.Children.Add(KV("Decision", app.DecisionDate.Value.ToString("yyyy-MM-dd")));
        if (app.IssuedDate.HasValue)
            datesPanel.Children.Add(KV("Issued", app.IssuedDate.Value.ToString("yyyy-MM-dd")));
        if (app.VisaExpiryDate.HasValue)
            datesPanel.Children.Add(KV("Visa expires", app.VisaExpiryDate.Value.ToString("yyyy-MM-dd")));
        if (!string.IsNullOrWhiteSpace(app.SponsorOnApplication))
            datesPanel.Children.Add(KV("Sponsor", app.SponsorOnApplication));
        if (!string.IsNullOrWhiteSpace(app.ApplicationChannel))
            datesPanel.Children.Add(KV("Channel", app.ApplicationChannel));
        if (!string.IsNullOrWhiteSpace(app.VisaStickerNumber))
            datesPanel.Children.Add(KV("Visa sticker #", app.VisaStickerNumber));
        if (!string.IsNullOrWhiteSpace(app.Notes))
            datesPanel.Children.Add(KV("Notes", app.Notes));
        if (datesPanel.Children.Count > 0)
        {
            root.Children.Add(AppDetailSectionHeader("Key details"));
            root.Children.Add(datesPanel);
        }

        // Decision summary card (only when an outcome has been recorded)
        if (!string.IsNullOrWhiteSpace(app.DecisionOutcome) && app.DecisionOutcome != "Pending")
        {
            root.Children.Add(AppDetailSectionHeader("Decision"));
            root.Children.Add(BuildDecisionCard(app));
        }

        // Travel-eligibility check (6-month passport rule)
        if (app.PlannedTravelDate.HasValue)
        {
            var passports = await AppServices.People.ListPassportsAsync(person.Id);
            // Fall back to the legacy single passport field if no Passports rows yet
            if (passports.Count == 0 && person.PassportExpiry.HasValue)
            {
                passports.Add(new Passport
                {
                    Country = person.Nationality,
                    Number = person.PassportNumber,
                    Expiry = person.PassportExpiry,
                    Issued = person.PassportIssued
                });
            }
            if (passports.Count > 0)
            {
                var elig = AppServices.Compliance.CanTravel(passports, app.DestinationCountry, app.PlannedTravelDate.Value);
                var bg = elig.Ok
                    ? Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B)
                    : Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B);
                root.Children.Add(new Border
                {
                    Background = new SolidColorBrush(bg),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 8, 12, 8),
                    Child = new StackPanel
                    {
                        Spacing = 2,
                        Children =
                        {
                            new TextBlock
                            {
                                Text = elig.Ok ? "✓ 6-month passport rule: OK" : "⚠ 6-month passport rule: FAILED",
                                Foreground = new SolidColorBrush(Colors.White),
                                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                                FontSize = 13
                            },
                            new TextBlock
                            {
                                Text = elig.Verdict,
                                Foreground = new SolidColorBrush(Colors.White),
                                Opacity = 0.92,
                                FontSize = 12,
                                TextWrapping = TextWrapping.Wrap
                            }
                        }
                    }
                });
            }
        }

        // Requirements checklist for this category (DocumentChecklist)
        var matchingRules = await AppServices.Filter.QueryAsync(new VisaFilter
        {
            DestCountry = app.DestinationCountry,
            Category = app.VisaCategory
        });
        var matchingRule = matchingRules.FirstOrDefault();
        if (matchingRule != null)
        {
            root.Children.Add(AppDetailSectionHeader("Requirements checklist"));
            var checklistPanel = new StackPanel { Spacing = 4 };
            foreach (var item in DocumentChecklist.Build(matchingRule))
            {
                checklistPanel.Children.Add(new TextBlock
                {
                    Text = "•  " + item,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 13,
                    Foreground = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"]
                });
            }
            root.Children.Add(checklistPanel);
        }

        // Documents section
        root.Children.Add(AppDetailSectionHeader("Documents"));

        var docsPanel = new StackPanel { Spacing = 6 };
        root.Children.Add(docsPanel);

        // Action buttons with icons — Edit promoted to AccentButton, others subtle.
        static Button IconBtn(string glyph, string label, bool accent = false)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new FontIcon
            {
                Glyph = glyph,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe Fluent Icons"),
                FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center
            });
            sp.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = sp, Padding = new Thickness(12, 6, 14, 6) };
            if (accent) b.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
            return b;
        }
        var addBtn = IconBtn("", "Attach file(s)");
        var reuseBtn = IconBtn("", "Reuse evergreen");
        var editAppBtn = IconBtn("", "Edit application", accent: true);
        var actionRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(0, 4, 0, 4)
        };
        actionRow.Children.Add(addBtn);
        actionRow.Children.Add(reuseBtn);
        actionRow.Children.Add(editAppBtn);
        root.Children.Add(actionRow);

        async Task RenderDocsAsync()
        {
            docsPanel.Children.Clear();
            var docs = await AppServices.People.ListDocumentsAsync(app.Id);
            if (docs.Count == 0)
            {
                docsPanel.Children.Add(new TextBlock
                {
                    Text = "No documents attached yet — passport scans, application forms, sponsor letters, etc.",
                    Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap
                });
                return;
            }
            foreach (var d in docs)
            {
                docsPanel.Children.Add(BuildDocumentRow(d, () => _ = RenderDocsAsync()));
            }
        }

        addBtn.Click += async (_, _) =>
        {
            await AttachDocumentsAsync(app.Id);
            await RenderDocsAsync();
        };
        reuseBtn.Click += async (_, _) =>
        {
            await ReusePersonDocumentsAsync(person.Id, app.Id);
            await RenderDocsAsync();
        };
        editAppBtn.Click += async (_, _) =>
        {
            dialog.Hide();
            await ShowApplicationEditor(person, app);
            await ReopenApplicationDetailAsync(person, app);
        };

        await RenderDocsAsync();
        dialog.Content = new ScrollViewer
        {
            Content = root,
            MaxHeight = 640,
            Width = 700,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        await dialog.ShowAsync();
    }

    private FrameworkElement BuildDocumentRow(ApplicationDocument doc, Action onChanged)
    {
        var border = new Border
        {
            Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8, 10, 8)
        };
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Thumbnail (image preview if image, glyph icon otherwise)
        FrameworkElement thumb;
        if (doc.IsImage && doc.FileExists)
        {
            try
            {
                var abs = VaultStorage.ResolveForOpen(doc.FilePath, out _);
                thumb = new Image
                {
                    Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(abs)),
                    Width = 60,
                    Height = 60,
                    Stretch = Microsoft.UI.Xaml.Media.Stretch.UniformToFill
                };
            }
            catch
            {
                thumb = BuildGlyphTile(doc.TypeIconGlyph);
            }
        }
        else
        {
            thumb = BuildGlyphTile(doc.TypeIconGlyph);
        }
        Grid.SetColumn(thumb, 0);
        grid.Children.Add(thumb);

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        info.Children.Add(new TextBlock { Text = doc.FileName, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        var sub = string.IsNullOrWhiteSpace(doc.DocumentType)
            ? doc.SizeDisplay
            : $"{doc.DocumentType}  ·  {doc.SizeDisplay}";
        info.Children.Add(new TextBlock
        {
            Text = sub,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            FontSize = 11
        });
        if (!doc.FileExists)
            info.Children.Add(new TextBlock
            {
                Text = "File missing on disk",
                Foreground = new SolidColorBrush(Microsoft.UI.Colors.OrangeRed),
                FontSize = 10
            });
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        var openBtn = new Button { Content = "Open", FontSize = 11 };
        openBtn.Click += (_, _) => OpenDocument(doc);
        var revealBtn = new Button { Content = "Show in folder", FontSize = 11 };
        revealBtn.Click += (_, _) => RevealInFolder(doc);
        var delBtn = new Button { Content = "Remove", FontSize = 11 };
        delBtn.Click += async (_, _) =>
        {
            await AppServices.People.DeleteDocumentAsync(doc.Id);
            onChanged();
        };
        var exportBtn = new Button { Content = "Export…", FontSize = 11 };
        ToolTipService.SetToolTip(exportBtn, "Save a decrypted copy outside the vault");
        exportBtn.Click += async (_, _) => await ExportDocumentToFolderAsync(doc.FilePath, doc.FileName);
        actions.Children.Add(openBtn);
        actions.Children.Add(revealBtn);
        actions.Children.Add(exportBtn);
        actions.Children.Add(delBtn);
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        border.Child = grid;
        return border;
    }

    private static FrameworkElement BuildGlyphTile(string glyph) =>
        new Border
        {
            Width = 60, Height = 60,
            Background = (Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"],
            CornerRadius = new CornerRadius(6),
            Child = new FontIcon
            {
                Glyph = glyph,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe Fluent Icons"),
                FontSize = 24
            }
        };

    // ===== Passports =====

    private FrameworkElement BuildPassportRow(Person p, Passport pp)
    {
        var border = new Border
        {
            Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 4, 0, 0)
        };
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var flag = FlagUi.Build(pp.Country, 26, 18);
        if (flag != null)
        {
            flag.Margin = new Thickness(0, 0, 8, 0);
            Grid.SetColumn(flag, 0);
            grid.Children.Add(flag);
        }

        var info = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock
        {
            Text = pp.DisplayLine + (pp.IsPrimary ? "  · primary" : ""),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        info.Children.Add(new TextBlock
        {
            Text = pp.Expiry.HasValue
                ? $"Expires {pp.Expiry:yyyy-MM-dd}  ·  {pp.Status}"
                : "No expiry on file",
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);

        var editBtn = new Button { Content = "Edit", FontSize = 11 };
        editBtn.Click += async (_, _) => await ShowPassportEditor(p, pp);
        Grid.SetColumn(editBtn, 2);
        grid.Children.Add(editBtn);

        var delBtn = new Button { Content = "Delete", FontSize = 11 };
        delBtn.Click += async (_, _) =>
        {
            await AppServices.People.DeletePassportAsync(pp.Id);
            await ShowPerson(p);
        };
        Grid.SetColumn(delBtn, 3);
        grid.Children.Add(delBtn);

        border.Child = grid;
        return border;
    }

    private async Task ShowPassportEditor(Person person, Passport? existing)
    {
        var pp = existing ?? new Passport
        {
            PersonId = person.Id,
            Country = person.Nationality,
            CreatedAt = DateTime.UtcNow
        };
        var dialog = new ContentDialog
        {
            Title = existing == null ? "Add passport" : "Edit passport",
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = this.XamlRoot
        };
        var countryBox = new AutoSuggestBox { Header = "Country", Text = pp.Country, MinWidth = 460, ItemsSource = _countries };
        countryBox.TextChanged += (s, args) =>
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
                s.ItemsSource = string.IsNullOrWhiteSpace(s.Text)
                    ? _countries.Take(20).ToList()
                    : _countries.Where(c => c.Contains(s.Text, StringComparison.OrdinalIgnoreCase)).Take(20).ToList();
        };
        countryBox.SuggestionChosen += (s, args) => { if (args.SelectedItem is string str) s.Text = str; };
        var numberBox = new TextBox { Header = "Passport number", Text = pp.Number, MinWidth = 460 };
        var issBox = new CalendarDatePicker { Header = "Issued", Date = pp.Issued, HorizontalAlignment = HorizontalAlignment.Stretch };
        var expBox = new CalendarDatePicker { Header = "Expiry", Date = pp.Expiry, HorizontalAlignment = HorizontalAlignment.Stretch };
        var primaryCheck = new CheckBox { Content = "Primary passport", IsChecked = pp.IsPrimary };
        var notesBox = new TextBox { Header = "Notes", Text = pp.Notes, AcceptsReturn = true, MinHeight = 60, MinWidth = 460 };

        var sp = new StackPanel { Spacing = 8, MinWidth = 480 };
        sp.Children.Add(countryBox);
        sp.Children.Add(numberBox);
        sp.Children.Add(TwoCol(issBox, expBox));
        sp.Children.Add(primaryCheck);
        sp.Children.Add(notesBox);
        dialog.Content = new ScrollViewer
        {
            Content = sp,
            MaxHeight = 500,
            MinWidth = 500,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        pp.Country = countryBox.Text?.Trim() ?? "";
        pp.Number = numberBox.Text?.Trim() ?? "";
        pp.Issued = issBox.Date?.DateTime;
        pp.Expiry = expBox.Date?.DateTime;
        pp.IsPrimary = primaryCheck.IsChecked == true;
        pp.Notes = notesBox.Text?.Trim() ?? "";
        if (existing == null)
            await AppServices.People.AddPassportAsync(pp);
        else
            await AppServices.People.UpdatePassportAsync(pp);
        await ShowPerson(person);
    }

    // ===== Person Documents (evergreen) =====

    private FrameworkElement BuildPersonDocumentRow(Person p, PersonDocument d)
    {
        var border = new Border
        {
            Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 4, 0, 0)
        };
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var info = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock { Text = d.FileName, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        info.Children.Add(new TextBlock
        {
            Text = string.IsNullOrEmpty(d.DocumentType) ? d.SizeDisplay : $"{d.DocumentType}  ·  {d.SizeDisplay}",
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });
        Grid.SetColumn(info, 0);
        grid.Children.Add(info);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        var openBtn = new Button { Content = "Open", FontSize = 11 };
        openBtn.Click += (_, _) =>
        {
            if (d.FileExists) OpenStoredFile(d.FilePath);
        };
        var exportBtn = new Button { Content = "Export…", FontSize = 11 };
        ToolTipService.SetToolTip(exportBtn, "Save a decrypted copy outside the vault");
        exportBtn.Click += async (_, _) => await ExportDocumentToFolderAsync(d.FilePath, d.FileName);
        var delBtn = new Button { Content = "Remove", FontSize = 11 };
        delBtn.Click += async (_, _) =>
        {
            await AppServices.People.DeletePersonDocumentAsync(d.Id);
            await ShowPerson(p);
        };
        actions.Children.Add(openBtn);
        actions.Children.Add(exportBtn);
        actions.Children.Add(delBtn);

        // The original grid has 3 columns; collapse the last two to use the actions panel under col 1.
        grid.ColumnDefinitions.RemoveAt(2);
        Grid.SetColumn(actions, 1);
        grid.Children.Add(actions);

        border.Child = grid;
        return border;
    }

    private async Task AttachPersonDocumentsAsync(Person person)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker
        {
            ViewMode = Windows.Storage.Pickers.PickerViewMode.List,
            SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary
        };
        foreach (var ext in new[] { ".pdf", ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".docx", ".doc", ".xlsx", ".xls", ".txt", "*" })
            picker.FileTypeFilter.Add(ext);
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(((App)Application.Current).MainWindow());
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
        var files = await picker.PickMultipleFilesAsync();
        if (files == null || files.Count == 0) return;

        var folderName = BuildPersonFolderName(person);
        foreach (var f in files)
        {
            var stored = VaultStorage.Store(f.Path, folderName, f.Name);
            await AppServices.People.AddPersonDocumentAsync(new PersonDocument
            {
                PersonId = person.Id,
                FileName = f.Name,
                FilePath = stored,
                DocumentType = GuessType(f.Name),
                IsEncrypted = VaultStorage.EncryptionEnabled && VaultStorage.IsVaultPath(stored),
                AddedAt = DateTime.UtcNow
            });
        }
    }

    private static string BuildPersonFolderName(Person p)
    {
        var name = SanitizeFolderSegment(p.FullName);
        var pn = SanitizeFolderSegment(p.PassportNumber);
        if (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(pn))
            return "Person-" + p.Id;
        if (string.IsNullOrEmpty(name)) return pn + "-id" + p.Id;
        if (string.IsNullOrEmpty(pn)) return name + "-id" + p.Id;
        return name + "_" + pn;
    }

    private static string SanitizeFolderSegment(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var invalid = Path.GetInvalidFileNameChars();
        var chars = input.Trim().Select(c => invalid.Contains(c) || c == ' ' ? '_' : c).ToArray();
        var s = new string(chars);
        while (s.Contains("__")) s = s.Replace("__", "_");
        return s.Trim('_');
    }

    private sealed class EvergreenDocVm
    {
        public int Id { get; set; }
        public string FileName { get; set; } = string.Empty;
        public string Subtitle { get; set; } = string.Empty;
        public PersonDocument Source { get; set; } = new();
    }

    private async Task ReusePersonDocumentsAsync(int personId, int applicationId)
    {
        var docs = await AppServices.People.ListPersonDocumentsAsync(personId);
        if (docs.Count == 0)
        {
            ShowStatus(InfoBarSeverity.Informational, "No evergreen documents",
                "Save a passport scan, birth certificate, or other reusable file on the person's detail page first.");
            return;
        }

        var dialog = new ContentDialog
        {
            Title = "Reuse evergreen documents",
            PrimaryButtonText = "Attach selected",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = this.XamlRoot
        };

        var listView = new ListView
        {
            SelectionMode = ListViewSelectionMode.Multiple,
            MinWidth = 460,
            MaxHeight = 420,
            ItemsSource = docs.Select(d => new EvergreenDocVm
            {
                Id = d.Id,
                FileName = d.FileName,
                Subtitle = string.IsNullOrEmpty(d.DocumentType)
                    ? d.SizeDisplay
                    : $"{d.DocumentType}  ·  {d.SizeDisplay}",
                Source = d
            }).ToList()
        };
        var template = (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
              <StackPanel Padding="0,4">
                <TextBlock Text="{Binding FileName}" FontWeight="SemiBold" />
                <TextBlock Text="{Binding Subtitle}" FontSize="11"
                           Foreground="{ThemeResource TextFillColorSecondaryBrush}" />
              </StackPanel>
            </DataTemplate>
            """);
        listView.ItemTemplate = template;
        dialog.Content = new ScrollViewer { Content = listView };

        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary) return;

        // Re-attach selected evergreen docs to this application as new ApplicationDocuments
        // pointing at the same on-disk file (they'll co-exist; deleting one doesn't delete the other).
        foreach (var item in listView.SelectedItems)
        {
            if (item is not EvergreenDocVm vm) continue;
            var d = vm.Source;
            await AppServices.People.AddDocumentAsync(new ApplicationDocument
            {
                ApplicationId = applicationId,
                FileName = d.FileName,
                FilePath = d.FilePath,
                DocumentType = d.DocumentType,
                Notes = d.Notes,
                AddedAt = DateTime.UtcNow
            });
        }
        ShowStatus(InfoBarSeverity.Success, "Attached",
            $"Linked {listView.SelectedItems.Count} evergreen document(s) to this application.");
    }

    private async Task AttachDocumentsAsync(int applicationId)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker
        {
            ViewMode = Windows.Storage.Pickers.PickerViewMode.List,
            SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeFilter.Add(".pdf");
        picker.FileTypeFilter.Add(".jpg");
        picker.FileTypeFilter.Add(".jpeg");
        picker.FileTypeFilter.Add(".png");
        picker.FileTypeFilter.Add(".webp");
        picker.FileTypeFilter.Add(".gif");
        picker.FileTypeFilter.Add(".bmp");
        picker.FileTypeFilter.Add(".docx");
        picker.FileTypeFilter.Add(".doc");
        picker.FileTypeFilter.Add(".xlsx");
        picker.FileTypeFilter.Add(".xls");
        picker.FileTypeFilter.Add(".txt");
        picker.FileTypeFilter.Add("*");

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(((App)Application.Current).MainWindow());
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

        var files = await picker.PickMultipleFilesAsync();
        if (files == null || files.Count == 0) return;

        foreach (var f in files)
        {
            var stored = VaultStorage.Store(f.Path, "App-" + applicationId, f.Name);
            await AppServices.People.AddDocumentAsync(new ApplicationDocument
            {
                ApplicationId = applicationId,
                FileName = f.Name,
                FilePath = stored,
                DocumentType = GuessType(f.Name),
                AddedAt = DateTime.UtcNow
            });
        }
    }

    private static string GuessType(string fileName)
    {
        var lower = fileName.ToLowerInvariant();
        if (lower.Contains("passport")) return "Passport scan";
        if (lower.Contains("photo")) return "Photo";
        if (lower.Contains("invit") || lower.Contains("sponsor")) return "Sponsor letter";
        if (lower.Contains("bank") || lower.Contains("statement")) return "Bank statement";
        if (lower.Contains("ticket") || lower.Contains("itinerary")) return "Itinerary";
        if (lower.Contains("hotel") || lower.Contains("reserv")) return "Accommodation";
        if (lower.Contains("insur")) return "Insurance";
        if (lower.Contains("form")) return "Application form";
        return string.Empty;
    }

    private static void OpenDocument(ApplicationDocument doc)
    {
        if (doc.FileExists) OpenStoredFile(doc.FilePath);
    }

    private static void OpenStoredFile(string storedPath)
    {
        if (string.IsNullOrEmpty(storedPath)) return;
        try
        {
            var abs = VaultStorage.ResolveForOpen(storedPath, out _);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = abs,
                UseShellExecute = true
            });
        }
        catch { /* opening files is best-effort UX */ }
    }

    private async Task ExportDocumentToFolderAsync(string storedPath, string fileName)
    {
        if (string.IsNullOrEmpty(storedPath))
        {
            ShowStatus(InfoBarSeverity.Warning, "No file", "This entry has no attached file.");
            return;
        }
        var sourceAbs = VaultStorage.ResolvePath(storedPath);
        if (!File.Exists(sourceAbs))
        {
            ShowStatus(InfoBarSeverity.Warning, "File missing",
                "The vault file is no longer on disk — re-attach the document.");
            return;
        }

        var picker = new Windows.Storage.Pickers.FolderPicker
        {
            SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeFilter.Add("*");
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(((App)Application.Current).MainWindow());
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
        var folder = await picker.PickSingleFolderAsync();
        if (folder == null) return;

        try
        {
            var safeName = string.IsNullOrWhiteSpace(fileName) ? "document" : fileName;
            var dst = Path.Combine(folder.Path, safeName);
            // Avoid clobbering existing files — auto-suffix.
            if (File.Exists(dst))
            {
                var stem = Path.GetFileNameWithoutExtension(safeName);
                var ext = Path.GetExtension(safeName);
                var i = 2;
                while (File.Exists(dst))
                {
                    dst = Path.Combine(folder.Path, $"{stem} ({i}){ext}");
                    i++;
                }
            }

            if (VaultStorage.EncryptionEnabled && VaultStorage.IsEncrypted(sourceAbs))
                VaultStorage.DecryptFileTo(sourceAbs, dst);
            else
                File.Copy(sourceAbs, dst, overwrite: false);

            ShowStatus(InfoBarSeverity.Success, "Exported",
                $"Decrypted copy saved to {dst}");
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, "Export failed", ex.Message);
        }
    }

    private static void RevealInFolder(ApplicationDocument doc)
    {
        if (string.IsNullOrEmpty(doc.FilePath)) return;
        try
        {
            var abs = VaultStorage.ResolvePath(doc.FilePath);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{abs}\"",
                UseShellExecute = true
            });
        }
        catch { /* swallow */ }
    }

    // Horizontal pipeline showing the canonical stage order.
    // Past stages render filled (accent), current stage pulses (bold accent),
    // future stages render outlined (secondary). Rejected / Cancelled / Closed
    // are terminal annotations rendered to the right.
    // If `onStageClick` is provided each column becomes an invisible button
    // that fires it with the column's stage — used by the detail dialog to
    // jump to the matching editor section.
    private static FrameworkElement BuildStageTimeline(ApplicationTracker app,
                                                        Action<ApplicationStage>? onStageClick = null,
                                                        HashSet<ApplicationStage>? bypassed = null,
                                                        IReadOnlyList<ApplicationHistory>? history = null)
    {
        bypassed ??= new HashSet<ApplicationStage>();
        var pipeline = new[]
        {
            ApplicationStage.Planning,
            ApplicationStage.DocumentGathering,
            ApplicationStage.ApprovalLetterRequested,
            ApplicationStage.ApprovalLetterReceived,
            ApplicationStage.Submitted,
            ApplicationStage.Biometrics,
            ApplicationStage.InterviewScheduled,
            ApplicationStage.AwaitingDecision,
            ApplicationStage.Approved,
            ApplicationStage.Issued,
            ApplicationStage.PostArrivalRegistration,
            ApplicationStage.Closed
        };
        int currentIdx = Array.IndexOf(pipeline, app.Stage);
        // Rejected / Cancelled aren't on the canonical pipeline. To show prior
        // progress (so the dots before Submitted still render checked when the
        // app was rejected after Submitted), find the furthest pipeline stage
        // recorded in history and use that as the "effective current". This
        // keeps the visual progress consistent with what actually happened.
        if (currentIdx < 0)
        {
            int furthestSeen = -1;
            foreach (var h in (history ?? Enumerable.Empty<ApplicationHistory>()))
            {
                int idx = Array.IndexOf(pipeline, h.ToStage);
                if (idx > furthestSeen) furthestSeen = idx;
            }
            currentIdx = furthestSeen;
        }

        var accent = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"];
        var accentSecondary = (Brush)Application.Current.Resources["AccentTextFillColorSecondaryBrush"];
        var muted = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"];
        var accentFill = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
        // Amber palette = stage reached via "Save anyway" (compliance bypassed).
        // Distinct from accent so the user spots incomplete steps at a glance.
        var bypassBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0xC9, 0x91, 0x00));

        var grid = new Grid { Margin = new Thickness(0, 8, 0, 6) };
        for (int i = 0; i < pipeline.Length; i++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        // (Connecting rail removed — pixel-perfect alignment between star-sized
        // columns and fixed-size dots was never going to work cleanly. The dots
        // alone, evenly spaced, read as a sequence and look much tidier.)

        for (int i = 0; i < pipeline.Length; i++)
        {
            bool stageIsPast = currentIdx >= 0 && i < currentIdx;
            bool isCurrent = i == currentIdx;
            // A circle is "complete" when either the workflow moved past it OR
            // the user filled the data fields that prove this milestone
            // happened — INCLUDING when this is the current stage. So saving
            // a Submitted date while still on Stage=Submitted promotes the dot
            // from "current empty" to "current + check", which is what users
            // expect: filling the milestone's data marks it done.
            bool dataComplete = IsStageCompletedByData(app, pipeline[i]);
            bool isPast = stageIsPast || dataComplete;
            // The current stage stays bordered (thicker border) even when it's
            // also "complete" — so the user can still see where the workflow is.
            bool isFuture = !isPast && !isCurrent;
            bool isBypassed = (isPast || isCurrent) && bypassed.Contains(pipeline[i]);

            var col = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };

            Brush dotBg, dotBorder, labelBrush;
            if (isBypassed)
            {
                dotBg = bypassBrush; dotBorder = bypassBrush; labelBrush = bypassBrush;
            }
            else if (isPast || isCurrent)
            {
                dotBg = accentFill; dotBorder = accent;
                labelBrush = isCurrent ? accent : accentSecondary;
            }
            else
            {
                dotBg = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                dotBorder = muted; labelBrush = muted;
            }
            var dot = new Border
            {
                Width = 22, Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = dotBg,
                BorderBrush = dotBorder,
                BorderThickness = new Thickness(isCurrent ? 2.5 : 1.5),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            if (isBypassed)
            {
                dot.Child = new TextBlock
                {
                    Text = "!",
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = new SolidColorBrush(Microsoft.UI.Colors.White)
                };
            }
            else if (isPast)
            {
                // Check glyph covers BOTH stageIsPast and dataComplete (incl.
                // current-stage-with-data). The thicker current border is
                // applied independently via BorderThickness so the user can
                // still see which stage is the workflow's current position.
            }
            else if (isCurrent)
            {
                // Inner white accent disc — current stage WITHOUT data evidence.
                // Reads as "active focus" instead of an empty outline.
                dot.Child = new Border
                {
                    Width = 8, Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(Microsoft.UI.Colors.White),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
            }
            if (isPast && !isBypassed)
            {
                dot.Child = new FontIcon
                {
                    Glyph = "",
                    FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe Fluent Icons"),
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Microsoft.UI.Colors.White)
                };
            }
            col.Children.Add(dot);
            col.Children.Add(new TextBlock
            {
                Text = StageShort(pipeline[i]),
                FontSize = 10,
                FontWeight = (isCurrent || isBypassed) ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
                Foreground = labelBrush,
                TextWrapping = TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            if (isBypassed)
                ToolTipService.SetToolTip(col,
                    $"{StageShort(pipeline[i])} reached with compliance bypassed — see Stage history for the missing items.");

            // Wrap the column in a transparent button so clicks fire the
            // jump-to-section handler. Cursor + hover come for free from Button.
            if (onStageClick != null)
            {
                var stage = pipeline[i];
                var btn = new Button
                {
                    Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(4),
                    Content = col,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Center
                };
                ToolTipService.SetToolTip(btn, $"Open editor — {StageShort(stage)}");
                btn.Click += (_, _) => onStageClick(stage);
                Grid.SetColumn(btn, i);
                grid.Children.Add(btn);
            }
            else
            {
                Grid.SetColumn(col, i);
                grid.Children.Add(col);
            }
        }

        // Wrap with terminal-state badge if applicable
        if (app.Stage == ApplicationStage.Rejected || app.Stage == ApplicationStage.Cancelled)
        {
            var wrapper = new StackPanel { Spacing = 6 };
            wrapper.Children.Add(grid);
            wrapper.Children.Add(new TextBlock
            {
                Text = app.Stage == ApplicationStage.Rejected ? "✗ REJECTED" : "⏸ CANCELLED",
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                FontSize = 12,
                Foreground = new SolidColorBrush(app.Stage == ApplicationStage.Rejected
                    ? Microsoft.UI.Colors.OrangeRed
                    : Microsoft.UI.Colors.Goldenrod),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            return wrapper;
        }
        return grid;
    }

    /// <summary>
    /// Returns true when the application's data fields show that this stage's
    /// milestone has been recorded — independent of the workflow Stage column.
    /// Lets a circle light up "complete" when the user simply fills the right
    /// fields in the editor, without having to also bump the Stage combo.
    /// </summary>
    private static bool IsStageCompletedByData(ApplicationTracker app, ApplicationStage stage) => stage switch
    {
        // Document-gathering: any one of the 8 supporting-doc flags ticked, or
        // free-text checklist filled.
        ApplicationStage.DocumentGathering =>
            app.PhotoProvided || app.PoliceClearanceProvided || app.MedicalClearanceProvided
            || app.InsuranceProvided || app.ReturnTicketProvided || app.AccommodationProofProvided
            || app.FinancialProofProvided || app.YellowFeverCertProvided
            || !string.IsNullOrWhiteSpace(app.DocChecklistStatus),
        // Letter request lodged — any request-side field captured.
        ApplicationStage.ApprovalLetterRequested =>
            app.ApprovalLetterRequestDate.HasValue
            || !string.IsNullOrWhiteSpace(app.ApprovalLetterRequestRef),
        // Letter received — any received-side field captured.
        ApplicationStage.ApprovalLetterReceived =>
            !string.IsNullOrWhiteSpace(app.ApprovalLetterNumber)
            || app.ApprovalLetterDate.HasValue
            || app.ApprovalLetterExpiry.HasValue,
        // Submitted — submission date recorded.
        ApplicationStage.Submitted =>
            app.SubmittedDate.HasValue,
        // Biometrics — Appointment date set without yet having a decision.
        // (AppointmentDate is shared with interview, so this is best-effort.)
        ApplicationStage.Biometrics =>
            app.AppointmentDate.HasValue && !app.DecisionDate.HasValue,
        // Interview — same heuristic as Biometrics; both share AppointmentDate.
        ApplicationStage.InterviewScheduled =>
            app.AppointmentDate.HasValue && !app.DecisionDate.HasValue,
        // Awaiting decision — completed once the decision date OR outcome lands.
        ApplicationStage.AwaitingDecision =>
            app.DecisionDate.HasValue
            || !string.IsNullOrWhiteSpace(app.DecisionOutcome),
        // Approved — explicit Approved outcome, OR issuance signals (sticker /
        // issued date) which imply approval happened.
        ApplicationStage.Approved =>
            string.Equals(app.DecisionOutcome, "Approved", StringComparison.OrdinalIgnoreCase)
            || app.IssuedDate.HasValue
            || !string.IsNullOrWhiteSpace(app.VisaStickerNumber),
        // Rejected — explicit Rejected outcome OR refusal reason filled.
        ApplicationStage.Rejected =>
            string.Equals(app.DecisionOutcome, "Rejected", StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrWhiteSpace(app.RefusalReason),
        // Issued — issued date OR visa sticker number recorded.
        ApplicationStage.Issued =>
            app.IssuedDate.HasValue || !string.IsNullOrWhiteSpace(app.VisaStickerNumber),
        // Post-arrival — registration done OR port of entry recorded OR
        // extension applied (any of these proves the traveler arrived).
        ApplicationStage.PostArrivalRegistration =>
            app.PostMobRegistrationDone
            || !string.IsNullOrWhiteSpace(app.PortOfEntryUsed)
            || app.InCountryExtensionApplied,
        // Closed — explicit terminal stage, requires workflow advance only.
        ApplicationStage.Closed => false,
        // Planning is always handled by stageIsPast (workflow position).
        // Cancelled is terminal; not visualized via data.
        _ => false
    };

    private static string StageShort(ApplicationStage s) => s switch
    {
        ApplicationStage.Planning => "Plan",
        ApplicationStage.DocumentGathering => "Docs",
        ApplicationStage.ApprovalLetterRequested => "Letter req",
        ApplicationStage.ApprovalLetterReceived => "Letter ok",
        ApplicationStage.Submitted => "Submitted",
        ApplicationStage.Biometrics => "Bio",
        ApplicationStage.InterviewScheduled => "Interview",
        ApplicationStage.AwaitingDecision => "Decision",
        ApplicationStage.Approved => "Approved",
        ApplicationStage.Issued => "Issued",
        ApplicationStage.PostArrivalRegistration => "Post-arr",
        ApplicationStage.Closed => "Closed",
        _ => s.ToString()
    };

    private static Grid KV(string label, string value)
    {
        var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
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

    private static TextBlock AppDetailSectionHeader(string text, double topMargin = 12) => new()
    {
        Text = text,
        FontWeight = Microsoft.UI.Text.FontWeights.Bold,
        FontSize = 14,
        Foreground = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"],
        Margin = new Thickness(0, topMargin, 0, 4)
    };

    // ───────── Application detail dialog — polished helpers ─────────

    /// <summary>
    /// Banner card at the top of the application detail dialog: traveler flag →
    /// destination flag, title, ref / route subtitle, and a color-coded stage chip.
    /// </summary>
    private static FrameworkElement BuildHeroCard(Person person, ApplicationTracker app)
    {
        var card = new Border
        {
            Background = (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16, 12, 16, 12)
        };
        var grid = new Grid { ColumnSpacing = 14 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Flag pair (traveler nationality → destination)
        var flagPair = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };
        FlagUi.AppendTo(flagPair, person.Nationality, 30, 20);
        flagPair.Children.Add(new TextBlock
        {
            Text = "→",
            FontSize = 16,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            Margin = new Thickness(2, 0, 2, 0)
        });
        FlagUi.AppendTo(flagPair, app.DestinationCountry, 30, 20);
        Grid.SetColumn(flagPair, 0);
        grid.Children.Add(flagPair);

        // Title + subtitle stack
        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = $"{app.DestinationCountry} · {app.VisaCategory}",
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            FontSize = 18,
            Foreground = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"]
        });
        var subParts = new List<string> { $"Traveler: {person.FullName}" };
        if (!string.IsNullOrWhiteSpace(app.RouteLetter)) subParts.Add($"Route {app.RouteLetter}");
        if (!string.IsNullOrWhiteSpace(app.ReferenceNumber)) subParts.Add($"Ref {app.ReferenceNumber}");
        text.Children.Add(new TextBlock
        {
            Text = string.Join("  ·  ", subParts),
            FontSize = 12,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        // Stage chip (color-coded by stage class)
        var chipColor = app.Stage switch
        {
            ApplicationStage.Rejected => Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B),       // red
            ApplicationStage.Cancelled => Color.FromArgb(0xFF, 0xC9, 0x91, 0x00),      // amber
            ApplicationStage.Issued or ApplicationStage.Approved
                or ApplicationStage.PostArrivalRegistration => Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B), // green
            ApplicationStage.Closed => Color.FromArgb(0xFF, 0x6A, 0x4C, 0x93),         // purple
            _ => Color.FromArgb(0xFF, 0x3B, 0x7A, 0xD9)                                 // blue (in-progress)
        };
        var chip = new Border
        {
            Background = new SolidColorBrush(chipColor),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 4, 10, 4),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = app.StageDisplay.ToUpperInvariant(),
                Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
                FontSize = 11,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            }
        };
        Grid.SetColumn(chip, 2);
        grid.Children.Add(chip);

        card.Child = grid;
        return card;
    }

    /// <summary>
    /// Compact card summarizing the recorded decision outcome — color-coded
    /// Approved (green) / Rejected (red) — with the matching detail fields.
    /// </summary>
    private static FrameworkElement BuildDecisionCard(ApplicationTracker app)
    {
        bool approved = string.Equals(app.DecisionOutcome, "Approved", StringComparison.OrdinalIgnoreCase);
        bool rejected = string.Equals(app.DecisionOutcome, "Rejected", StringComparison.OrdinalIgnoreCase);
        var color = approved ? Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B)
                  : rejected ? Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B)
                             : Color.FromArgb(0xFF, 0x6B, 0x6B, 0x6B);
        var card = new Border
        {
            Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
            BorderBrush = new SolidColorBrush(color) { Opacity = 0.55 },
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 10, 12, 10)
        };
        var stk = new StackPanel { Spacing = 6 };
        var chipRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var chip = new Border
        {
            Background = new SolidColorBrush(color),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 3, 10, 3),
            Child = new TextBlock
            {
                Text = app.DecisionOutcome.ToUpperInvariant(),
                Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
                FontSize = 11,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            }
        };
        chipRow.Children.Add(chip);
        if (app.DecisionDate.HasValue)
            chipRow.Children.Add(new TextBlock
            {
                Text = $"recorded {app.DecisionDate.Value:yyyy-MM-dd}",
                FontSize = 11,
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                VerticalAlignment = VerticalAlignment.Center
            });
        stk.Children.Add(chipRow);

        if (approved)
        {
            if (!string.IsNullOrWhiteSpace(app.EntriesGranted) || app.StayDaysGranted.HasValue)
            {
                var line = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap };
                if (!string.IsNullOrWhiteSpace(app.EntriesGranted))
                {
                    line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                    {
                        Text = "Entries: ",
                        Foreground = (Brush)Application.Current.Resources["AccentTextFillColorSecondaryBrush"]
                    });
                    line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                    {
                        Text = app.EntriesGranted,
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
                    });
                }
                if (app.StayDaysGranted.HasValue)
                {
                    if (line.Inlines.Count > 0) line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "    " });
                    line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                    {
                        Text = "Stay: ",
                        Foreground = (Brush)Application.Current.Resources["AccentTextFillColorSecondaryBrush"]
                    });
                    line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                    {
                        Text = $"{app.StayDaysGranted.Value} days",
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
                    });
                }
                stk.Children.Add(line);
            }
        }
        if (rejected)
        {
            if (!string.IsNullOrWhiteSpace(app.RefusalReason))
                stk.Children.Add(new TextBlock
                {
                    Text = app.RefusalReason,
                    FontSize = 13,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"]
                });
            if (app.AppealEligible)
            {
                var appealLine = new TextBlock { FontSize = 12 };
                appealLine.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                {
                    Text = "Appeal eligible",
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"]
                });
                if (app.AppealDeadline.HasValue)
                    appealLine.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                    {
                        Text = $"  ·  deadline {app.AppealDeadline.Value:yyyy-MM-dd}",
                        Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
                    });
                stk.Children.Add(appealLine);
            }
        }
        card.Child = stk;
        return card;
    }

    /// <summary>
    /// Three small metric tiles below the hero: stage progress, time in current
    /// stage (with average comparison), and approval-letter validity (or visa
    /// expiry, whichever is more relevant for the current stage).
    /// </summary>
    private static FrameworkElement BuildMetricTiles(ApplicationTracker app,
                                                       TimeSpan? inCurrent, TimeSpan? avgForStage)
    {
        string FmtSpan(TimeSpan t) =>
            t.TotalDays >= 1
                ? $"{(int)t.TotalDays}d {t.Hours}h"
                : t.TotalHours >= 1 ? $"{(int)t.TotalHours}h" : $"{(int)t.TotalMinutes}m";

        Border Tile(string title, string big, string? sub, Color? bigColor = null)
        {
            var border = new Border
            {
                Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
                BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10)
            };
            var stk = new StackPanel { Spacing = 2 };
            stk.Children.Add(new TextBlock
            {
                Text = title.ToUpperInvariant(),
                FontSize = 10,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = (Brush)Application.Current.Resources["AccentTextFillColorSecondaryBrush"]
            });
            stk.Children.Add(new TextBlock
            {
                Text = big,
                FontSize = 17,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = bigColor.HasValue
                    ? new SolidColorBrush(bigColor.Value)
                    : (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"]
            });
            if (!string.IsNullOrEmpty(sub))
                stk.Children.Add(new TextBlock
                {
                    Text = sub,
                    FontSize = 11,
                    Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                    TextWrapping = TextWrapping.NoWrap,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            border.Child = stk;
            return border;
        }

        var grid = new Grid { ColumnSpacing = 10 };
        for (int i = 0; i < 3; i++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Tile 1 — Stage / progress
        var stageTile = Tile("Stage", app.StageDisplay, $"{app.ProgressPercent}% complete");
        Grid.SetColumn(stageTile, 0);
        grid.Children.Add(stageTile);

        // Tile 2 — Time in current stage
        string timeBig = inCurrent.HasValue ? FmtSpan(inCurrent.Value) : "—";
        string? timeSub = avgForStage.HasValue ? $"avg {FmtSpan(avgForStage.Value)} for this stage" : "no average yet";
        var timeTile = Tile("Time in stage", timeBig, timeSub);
        Grid.SetColumn(timeTile, 1);
        grid.Children.Add(timeTile);

        // Tile 3 — Approval letter validity (if set) OR Visa expiry (if set) OR placeholder
        FrameworkElement thirdTile;
        if (app.ApprovalLetterExpiry.HasValue
            && app.Stage != ApplicationStage.Issued
            && app.Stage != ApplicationStage.PostArrivalRegistration
            && app.Stage != ApplicationStage.Closed)
        {
            var days = (int)Math.Floor((app.ApprovalLetterExpiry.Value.Date - DateTime.UtcNow.Date).TotalDays);
            string big = days < 0 ? "EXPIRED" : $"{days}d left";
            Color color = days < 0
                ? Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B)
                : days <= 7
                    ? Color.FromArgb(0xFF, 0xC9, 0x91, 0x00)
                    : Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B);
            string sub = string.IsNullOrWhiteSpace(app.ApprovalLetterNumber)
                ? $"expires {app.ApprovalLetterExpiry.Value:yyyy-MM-dd}"
                : $"#{app.ApprovalLetterNumber} · {app.ApprovalLetterExpiry.Value:yyyy-MM-dd}";
            thirdTile = Tile("Approval letter", big, sub, color);
        }
        else if (app.VisaExpiryDate.HasValue)
        {
            var days = (int)Math.Floor((app.VisaExpiryDate.Value.Date - DateTime.UtcNow.Date).TotalDays);
            string big = days < 0 ? "EXPIRED" : $"{days}d left";
            Color color = days < 0
                ? Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B)
                : days <= 30
                    ? Color.FromArgb(0xFF, 0xC9, 0x91, 0x00)
                    : Color.FromArgb(0xFF, 0x1B, 0x87, 0x3B);
            thirdTile = Tile("Visa", big, $"expires {app.VisaExpiryDate.Value:yyyy-MM-dd}", color);
        }
        else if (app.PlannedTravelDate.HasValue)
        {
            var days = (int)Math.Floor((app.PlannedTravelDate.Value.Date - DateTime.UtcNow.Date).TotalDays);
            string big = days < 0 ? "PAST" : $"in {days}d";
            thirdTile = Tile("Planned travel", big, app.PlannedTravelDate.Value.ToString("yyyy-MM-dd"));
        }
        else
        {
            thirdTile = Tile("Reference", string.IsNullOrWhiteSpace(app.ReferenceNumber) ? "—" : app.ReferenceNumber,
                string.IsNullOrWhiteSpace(app.RouteLetter) ? null : $"Route {app.RouteLetter}");
        }
        Grid.SetColumn(thirdTile, 2);
        grid.Children.Add(thirdTile);

        return grid;
    }

    private void ShowStatus(InfoBarSeverity sev, string title, string msg)
    {
        StatusBar.Severity = sev;
        StatusBar.Title = title;
        StatusBar.Message = msg;
        StatusBar.IsOpen = true;
    }
}
