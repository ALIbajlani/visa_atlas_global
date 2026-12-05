using System.Text.RegularExpressions;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.System;
using Windows.UI;
using VisaAtlas.Services;

namespace VisaAtlas.Pages;

public sealed partial class AssistantPage : Page
{
    private const string SystemPrompt =
        "You are an AI assistant inside Visa Atlas Global, a Windows desktop app that helps users manage international visa requirements and travelers. " +
        "Provide concise, accurate answers about visas, immigration, residency, citizenship, transit rules, and travel-document requirements for any country. " +
        "Always cite the official ministry / consular source by name (e.g. visa2egypt.gov.eg, evisa.gov.tr, gov.uk, india.gov.in). " +
        "Note that visa policies change frequently and recommend verifying at the official portal before applying. " +
        "Use short paragraphs, bullet lists, and tables where helpful. " +
        "Decline politely if the question is unrelated to immigration / travel-document topics, and steer the user back to a visa question.";

    // Brand palette
    private static readonly Color UserBubbleColor = Color.FromArgb(0xFF, 0x2C, 0x5F, 0x6F);
    private static readonly Color AssistantAvatarColor = Color.FromArgb(0xFF, 0xFC, 0xBF, 0x49);
    private static readonly Color AssistantAvatarInk = Color.FromArgb(0xFF, 0x00, 0x30, 0x49);
    private static readonly Color UserAvatarColor = Color.FromArgb(0xFF, 0x00, 0x30, 0x49);
    private static readonly Color ErrorColor = Color.FromArgb(0xFF, 0xC0, 0x39, 0x2B);

    private readonly List<GeminiService.Message> _history = new();
    private readonly List<Storyboard> _activeTypingStoryboards = new();
    private bool _busy;

    public AssistantPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            ModelText.Text = $"{AppServices.Gemini.Provider}  ·  model: {AppServices.Gemini.Model}";
            BuildSuggestions();
            if (_history.Count == 0) ShowGreeting();
            DispatcherQueue.TryEnqueue(() => InputBox.Focus(FocusState.Programmatic));
        };
    }

    // ---------- Suggestions ----------

    private void BuildSuggestions()
    {
        SuggestionsPanel.Children.Clear();
        var suggestions = new (string Glyph, string Color, string Text)[]
        {
            ("", "#2C5F6F", "What changed for India e-Visa fees in 2026?"),
            ("", "#B85B00", "Do US passport holders need ETIAS for Spain?"),
            ("", "#FCBF49", "Schengen 90/180 vs Türkiye stay rules"),
            ("", "#D62828", "What's Saudi Arabia 'No Hajj without Permit'?"),
            ("", "#003049", "Which countries have Digital Nomad visas in 2026?")
        };
        foreach (var s in suggestions)
            SuggestionsPanel.Children.Add(BuildSuggestionChip(s.Glyph, s.Color, s.Text));
    }

    private FrameworkElement BuildSuggestionChip(string glyph, string colorHex, string text)
    {
        var color = ColorFromHex(colorHex);
        var btn = new Button
        {
            Background = new SolidColorBrush(color),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 6, 14, 6)
        };
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var fg = (color == ColorFromHex("#FCBF49"))
            ? new SolidColorBrush(AssistantAvatarInk)
            : new SolidColorBrush(Colors.White);
        sp.Children.Add(new FontIcon
        {
            Glyph = glyph,
            FontSize = 12,
            Foreground = fg,
            VerticalAlignment = VerticalAlignment.Center
        });
        sp.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = fg,
            VerticalAlignment = VerticalAlignment.Center
        });
        btn.Content = sp;
        btn.Click += (_, _) =>
        {
            InputBox.Text = text;
            _ = SendAsync();
        };
        return btn;
    }

    private static Color ColorFromHex(string hex)
    {
        var c = hex.TrimStart('#');
        return Color.FromArgb(
            0xFF,
            Convert.ToByte(c.Substring(0, 2), 16),
            Convert.ToByte(c.Substring(2, 2), 16),
            Convert.ToByte(c.Substring(4, 2), 16));
    }

    // ---------- Greeting + send flow ----------

    private void ShowGreeting()
    {
        AppendBubble(
            "assistant",
            "Hi — I'm your visa assistant. Ask me about any country's entry rules, latest 2026 changes, processing times, or compare paths. I'll cite the official source where possible.",
            includeInHistory: false);
    }

    private async void OnSend_Click(object sender, RoutedEventArgs e) => await SendAsync();

    private async void InputBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && !IsShiftDown())
        {
            e.Handled = true;
            await SendAsync();
        }
    }

    private static bool IsShiftDown() =>
        Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    private async Task SendAsync()
    {
        if (_busy) return;
        var text = InputBox.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(text)) return;

        InputBox.Text = string.Empty;
        AppendBubble("user", text, includeInHistory: true);
        SetBusy(true);
        var thinking = AppendTypingIndicator();

        try
        {
            var reply = await AppServices.Gemini.AskAsync(SystemPrompt, _history);
            RemoveTypingIndicator(thinking);
            AppendBubble("assistant", reply, includeInHistory: true);
        }
        catch (Exception ex)
        {
            RemoveTypingIndicator(thinking);
            AppendErrorBubble(ex.Message);
        }
        finally
        {
            SetBusy(false);
            ScrollToBottom();
            InputBox.Focus(FocusState.Programmatic);
        }
    }

    private void RemoveTypingIndicator(FrameworkElement row)
    {
        StopAllTypingStoryboards();
        ChatPanel.Children.Remove(row);
    }

    private void StopAllTypingStoryboards()
    {
        foreach (var sb in _activeTypingStoryboards)
        {
            try { sb.Stop(); } catch { }
        }
        _activeTypingStoryboards.Clear();
    }

    private void OnClear_Click(object sender, RoutedEventArgs e)
    {
        StopAllTypingStoryboards();
        _history.Clear();
        ChatPanel.Children.Clear();
        ShowGreeting();
        InputBox.Focus(FocusState.Programmatic);
    }

    private void OnSettings_Click(object sender, RoutedEventArgs e)
    {
        Frame.Navigate(typeof(SettingsPage));
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        InputBox.IsEnabled = !busy;
        SendButton.IsEnabled = !busy;
        SendIcon.Glyph = busy ? "" : "";
    }

    // ---------- Bubble rendering ----------

    private FrameworkElement AppendBubble(string role, string text, bool includeInHistory)
    {
        if (includeInHistory)
            _history.Add(new GeminiService.Message(role, text));

        var isUser = role == "user";

        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });

        // Avatar in column 0 (assistant) or 2 (user)
        var avatar = BuildAvatar(!isUser);
        Grid.SetColumn(avatar, isUser ? 2 : 0);
        row.Children.Add(avatar);

        var bubble = new Border
        {
            CornerRadius = new CornerRadius(
                14,
                14,
                isUser ? 4 : 14,
                isUser ? 14 : 4),
            Padding = new Thickness(14, 10, 14, 10),
            MaxWidth = 720,
            HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Left
        };
        if (isUser)
        {
            bubble.Background = new SolidColorBrush(UserBubbleColor);
        }
        else
        {
            bubble.Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"];
            bubble.BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"];
            bubble.BorderThickness = new Thickness(1);
        }

        var sp = new StackPanel { Spacing = 4 };
        sp.Children.Add(new TextBlock
        {
            Text = isUser ? "YOU" : "ASSISTANT",
            FontSize = 9,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            CharacterSpacing = 130,
            Foreground = isUser
                ? new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF)) { Opacity = 0.7 }
                : (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"]
        });
        sp.Children.Add(BuildMarkdownContent(text, isUser));

        // Footer with timestamp + (assistant only) Copy button
        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(0, 4, 0, 0),
            HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Left
        };
        footer.Children.Add(new TextBlock
        {
            Text = DateTime.Now.ToString("HH:mm"),
            FontSize = 10,
            Foreground = isUser
                ? new SolidColorBrush(Colors.White) { Opacity = 0.7 }
                : (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"],
            VerticalAlignment = VerticalAlignment.Center
        });
        if (!isUser)
        {
            var copyBtn = new HyperlinkButton
            {
                Padding = new Thickness(4, 0, 4, 0)
            };
            var cc = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            cc.Children.Add(new FontIcon { Glyph = "", FontSize = 11 });
            cc.Children.Add(new TextBlock { Text = "Copy", FontSize = 11 });
            copyBtn.Content = cc;
            var captured = text;
            copyBtn.Click += (_, _) =>
            {
                var dp = new Windows.ApplicationModel.DataTransfer.DataPackage();
                dp.SetText(captured);
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(dp);
            };
            footer.Children.Add(copyBtn);
        }
        sp.Children.Add(footer);

        bubble.Child = sp;
        Grid.SetColumn(bubble, 1);
        row.Children.Add(bubble);

        // Subtle entrance animation — fade-in + slide-up
        var trans = new TranslateTransform { Y = 8 };
        row.RenderTransform = trans;
        row.Opacity = 0;
        var sb = new Storyboard();
        var fade = new DoubleAnimation { From = 0, To = 1, Duration = TimeSpan.FromMilliseconds(220) };
        Storyboard.SetTarget(fade, row);
        Storyboard.SetTargetProperty(fade, "Opacity");
        var slide = new DoubleAnimation { From = 8, To = 0, Duration = TimeSpan.FromMilliseconds(220), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        Storyboard.SetTarget(slide, trans);
        Storyboard.SetTargetProperty(slide, "Y");
        sb.Children.Add(fade);
        sb.Children.Add(slide);
        sb.Begin();

        ChatPanel.Children.Add(row);
        ScrollToBottom();
        return row;
    }

    private FrameworkElement BuildAvatar(bool isAssistant)
    {
        var border = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(16),
            VerticalAlignment = VerticalAlignment.Top,
            Background = new SolidColorBrush(isAssistant ? AssistantAvatarColor : UserAvatarColor)
        };
        border.Child = new FontIcon
        {
            Glyph = isAssistant ? "" : "",
            FontSize = isAssistant ? 16 : 14,
            Foreground = isAssistant
                ? new SolidColorBrush(AssistantAvatarInk)
                : new SolidColorBrush(Colors.White)
        };
        return border;
    }

    // ---------- Animated typing indicator ----------

    private FrameworkElement AppendTypingIndicator()
    {
        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var avatar = BuildAvatar(true);
        Grid.SetColumn(avatar, 0);
        row.Children.Add(avatar);

        var bubble = new Border
        {
            Background = (Brush)Application.Current.Resources["SubtleFillColorTransparentBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14, 14, 14, 4),
            Padding = new Thickness(16, 12, 16, 12),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        var d1 = MakeDot();
        var d2 = MakeDot();
        var d3 = MakeDot();
        dots.Children.Add(d1);
        dots.Children.Add(d2);
        dots.Children.Add(d3);
        bubble.Child = dots;
        Grid.SetColumn(bubble, 1);
        row.Children.Add(bubble);

        ChatPanel.Children.Add(row);
        ScrollToBottom();

        _activeTypingStoryboards.Add(StartDotPulse(d1, 0));
        _activeTypingStoryboards.Add(StartDotPulse(d2, 200));
        _activeTypingStoryboards.Add(StartDotPulse(d3, 400));
        return row;
    }

    private static Ellipse MakeDot() => new()
    {
        Width = 8,
        Height = 8,
        Fill = new SolidColorBrush(Color.FromArgb(0xFF, 0xF7, 0x7F, 0x00)),
        VerticalAlignment = VerticalAlignment.Center,
        Opacity = 0.3
    };

    private static Storyboard StartDotPulse(Ellipse dot, int delayMs)
    {
        var sb = new Storyboard { RepeatBehavior = RepeatBehavior.Forever };
        var anim = new DoubleAnimation
        {
            From = 0.3,
            To = 1.0,
            Duration = TimeSpan.FromMilliseconds(600),
            AutoReverse = true,
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        Storyboard.SetTarget(anim, dot);
        Storyboard.SetTargetProperty(anim, "Opacity");
        sb.Children.Add(anim);
        sb.Begin();
        return sb;
    }

    // ---------- Error bubble ----------

    private void AppendErrorBubble(string error)
    {
        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var avatar = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(16),
            Background = new SolidColorBrush(ErrorColor),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new FontIcon
            {
                Glyph = "",
                FontSize = 14,
                Foreground = new SolidColorBrush(Colors.White)
            }
        };
        Grid.SetColumn(avatar, 0);
        row.Children.Add(avatar);

        var bubble = new Border
        {
            Background = new SolidColorBrush(ErrorColor),
            CornerRadius = new CornerRadius(14, 14, 14, 4),
            Padding = new Thickness(14, 10, 14, 10),
            HorizontalAlignment = HorizontalAlignment.Left,
            MaxWidth = 720
        };
        var sp = new StackPanel { Spacing = 4 };
        sp.Children.Add(new TextBlock
        {
            Text = "ERROR",
            FontSize = 9,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            CharacterSpacing = 130,
            Foreground = new SolidColorBrush(Colors.White),
            Opacity = 0.85
        });
        sp.Children.Add(new TextBlock
        {
            Text = error,
            FontSize = 12,
            Foreground = new SolidColorBrush(Colors.White),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true
        });
        bubble.Child = sp;
        Grid.SetColumn(bubble, 1);
        row.Children.Add(bubble);

        ChatPanel.Children.Add(row);
        ScrollToBottom();
    }

    private void ScrollToBottom()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            ChatScroller.UpdateLayout();
            ChatScroller.ChangeView(null, ChatScroller.ScrollableHeight, null, disableAnimation: false);
        });
    }

    // ---------- Lightweight markdown renderer ----------
    // Handles: headings (# ## ###), bullet lists (- *), numbered lists (1.),
    // **bold**, [text](url) hyperlinks, `inline code`, paragraph breaks.

    private static readonly Regex BoldRx = new(@"\*\*(?<t>[^\*]+?)\*\*", RegexOptions.Compiled);
    private static readonly Regex LinkRx = new(@"\[(?<t>[^\]]+)\]\((?<u>[^)]+)\)", RegexOptions.Compiled);
    private static readonly Regex CodeRx = new(@"`(?<t>[^`]+)`", RegexOptions.Compiled);
    private static readonly Regex InlineRx = new(
        @"\*\*(?<b>[^\*]+?)\*\*|\[(?<lt>[^\]]+)\]\((?<u>[^)]+)\)|`(?<c>[^`]+)`",
        RegexOptions.Compiled);

    private FrameworkElement BuildMarkdownContent(string md, bool isUser)
    {
        var primary = isUser
            ? (Brush)new SolidColorBrush(Colors.White)
            : (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"];
        // Bold accent — bright orange (visible in both light & dark themes)
        var accent = isUser
            ? (Brush)new SolidColorBrush(AssistantAvatarColor)            // golden on navy bubble
            : (Brush)new SolidColorBrush(Color.FromArgb(0xFF, 0xF7, 0x7F, 0x00));  // orange on light bubble
        // Heading color — golden so it pops in both themes
        var headingColor = isUser
            ? new SolidColorBrush(AssistantAvatarColor)
            : new SolidColorBrush(Color.FromArgb(0xFF, 0xE6, 0x95, 0x00)); // deep golden, readable on light + dark

        var container = new StackPanel { Spacing = 6 };
        var blocks = SplitIntoBlocks(md);
        foreach (var block in blocks)
        {
            // Heading: leading "# ", "## ", "### "
            var headingMatch = Regex.Match(block, @"^(#{1,3})\s+(.+)$", RegexOptions.Singleline);
            if (headingMatch.Success && !block.Contains('\n'))
            {
                container.Children.Add(BuildHeading(
                    headingMatch.Groups[2].Value.Trim(),
                    headingMatch.Groups[1].Value.Length,
                    headingColor, primary, accent));
                continue;
            }

            // Bullet / numbered list
            var lines = block.Split('\n');
            if (lines.Length > 0 && lines.All(l =>
                Regex.IsMatch(l, @"^\s*([-*]|\d+\.)\s+")))
            {
                container.Children.Add(BuildList(lines, primary, accent));
                continue;
            }

            // Mixed list-with-continuation lines (typical AI output)
            if (lines[0].TrimStart().StartsWith("- ") || lines[0].TrimStart().StartsWith("* ") ||
                Regex.IsMatch(lines[0].TrimStart(), @"^\d+\.\s"))
            {
                container.Children.Add(BuildList(lines, primary, accent));
                continue;
            }

            // Detect a "lead" paragraph: only **bold** wrapping the whole text.
            var trimmed = block.Trim();
            if (Regex.IsMatch(trimmed, @"^\*\*[^\*]+\*\*$"))
            {
                container.Children.Add(BuildLeadParagraph(trimmed, headingColor, primary, accent));
                continue;
            }

            container.Children.Add(BuildParagraph(block, primary, accent));
        }
        return container;
    }

    private static List<string> SplitIntoBlocks(string md)
    {
        var blocks = new List<string>();
        var current = new System.Text.StringBuilder();
        foreach (var line in md.Replace("\r", "").Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                if (current.Length > 0)
                {
                    blocks.Add(current.ToString().TrimEnd());
                    current.Clear();
                }
                continue;
            }
            if (current.Length > 0) current.Append('\n');
            current.Append(line);
        }
        if (current.Length > 0) blocks.Add(current.ToString().TrimEnd());
        return blocks;
    }

    private static FrameworkElement BuildHeading(string text, int level, Brush headingColor, Brush primary, Brush accent)
    {
        var size = level == 1 ? 18.0 : level == 2 ? 16.0 : 14.0;
        var tb = new TextBlock
        {
            FontSize = size,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = headingColor,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            Margin = new Thickness(0, 4, 0, 2)
        };
        AppendInlines(tb.Inlines, text, primary, accent, headingColor);
        return tb;
    }

    private static FrameworkElement BuildLeadParagraph(string md, Brush headingColor, Brush primary, Brush accent)
    {
        // Bordered hero line with a colored side-bar accent.
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var bar = new Border
        {
            Background = headingColor,
            CornerRadius = new CornerRadius(2),
            Margin = new Thickness(0, 2, 0, 2)
        };
        Grid.SetColumn(bar, 0);
        grid.Children.Add(bar);

        var tb = new TextBlock
        {
            FontSize = 14,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = headingColor,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
            IsTextSelectionEnabled = true
        };
        // Strip the surrounding ** ** since this is the "lead"
        var inner = Regex.Match(md, @"^\*\*(.+)\*\*$", RegexOptions.Singleline).Groups[1].Value;
        AppendInlines(tb.Inlines, inner, primary, accent, headingColor);
        Grid.SetColumn(tb, 1);
        grid.Children.Add(tb);
        return grid;
    }

    private static FrameworkElement BuildParagraph(string text, Brush primary, Brush accent)
    {
        var tb = new TextBlock
        {
            FontSize = 13,
            LineHeight = 19,
            Foreground = primary,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true
        };
        AppendInlines(tb.Inlines, text.Replace("\n", " "), primary, accent, accent);
        return tb;
    }

    private static FrameworkElement BuildList(string[] lines, Brush primary, Brush accent)
    {
        var stack = new StackPanel { Spacing = 4 };
        var current = new System.Text.StringBuilder();
        var currentBullet = string.Empty;

        void Flush()
        {
            if (current.Length == 0 && currentBullet.Length == 0) return;
            stack.Children.Add(BuildListItem(currentBullet, current.ToString().TrimEnd(), primary, accent));
            current.Clear();
            currentBullet = string.Empty;
        }

        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            var bulletMatch = Regex.Match(line, @"^\s*([-*]|\d+\.)\s+(.*)$");
            if (bulletMatch.Success)
            {
                Flush();
                currentBullet = bulletMatch.Groups[1].Value;
                current.Append(bulletMatch.Groups[2].Value);
            }
            else
            {
                if (current.Length > 0) current.Append(' ');
                current.Append(line.Trim());
            }
        }
        Flush();
        return stack;
    }

    private static FrameworkElement BuildListItem(string bullet, string body, Brush primary, Brush accent)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Use a small filled circle for unordered, the number itself for ordered
        FrameworkElement bulletEl;
        if (Regex.IsMatch(bullet, @"^\d+\.$"))
        {
            bulletEl = new TextBlock
            {
                Text = bullet,
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = accent,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 0, 0)
            };
        }
        else
        {
            bulletEl = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = accent,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(6, 9, 0, 0)
            };
        }
        Grid.SetColumn(bulletEl, 0);
        grid.Children.Add(bulletEl);

        var tb = new TextBlock
        {
            FontSize = 13,
            LineHeight = 19,
            Foreground = primary,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true
        };
        AppendInlines(tb.Inlines, body, primary, accent, accent);
        Grid.SetColumn(tb, 1);
        grid.Children.Add(tb);
        return grid;
    }

    private static void AppendInlines(InlineCollection target, string source, Brush primary, Brush accent, Brush boldBrush)
    {
        int pos = 0;
        foreach (Match m in InlineRx.Matches(source))
        {
            if (m.Index > pos)
                target.Add(new Run { Text = source.Substring(pos, m.Index - pos), Foreground = primary });
            if (m.Groups["b"].Success)
            {
                var bold = new Bold();
                bold.Inlines.Add(new Run { Text = m.Groups["b"].Value, Foreground = boldBrush });
                target.Add(bold);
            }
            else if (m.Groups["lt"].Success)
            {
                var hl = new Hyperlink();
                try { hl.NavigateUri = new Uri(m.Groups["u"].Value); } catch { }
                hl.Inlines.Add(new Run { Text = m.Groups["lt"].Value });
                target.Add(hl);
            }
            else if (m.Groups["c"].Success)
            {
                target.Add(new Run
                {
                    Text = m.Groups["c"].Value,
                    Foreground = primary,
                    FontFamily = new FontFamily("Consolas, Cascadia Mono, Courier New")
                });
            }
            pos = m.Index + m.Length;
        }
        if (pos < source.Length)
            target.Add(new Run { Text = source.Substring(pos), Foreground = primary });
    }
}
