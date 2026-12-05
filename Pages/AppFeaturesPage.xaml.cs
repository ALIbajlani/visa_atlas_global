using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace VisaAtlas.Pages;

public sealed partial class AppFeaturesPage : Page
{
    public class FeatureCard
    {
        public string Name { get; set; } = string.Empty;
        public string Brief { get; set; } = string.Empty;
        public string Glyph { get; set; } = string.Empty;
        public Brush Brush { get; set; } = new SolidColorBrush(Colors.SteelBlue);
    }

    public AppFeaturesPage()
    {
        InitializeComponent();
        WhatsNewRepeater.ItemsSource = BuildWhatsNew();
        PagesRepeater.ItemsSource = BuildPages();
        ServicesRepeater.ItemsSource = BuildServices();
    }

    private static SolidColorBrush Hex(string hex)
    {
        var c = hex.TrimStart('#');
        byte r = Convert.ToByte(c.Substring(0, 2), 16);
        byte g = Convert.ToByte(c.Substring(2, 2), 16);
        byte b = Convert.ToByte(c.Substring(4, 2), 16);
        return new SolidColorBrush(Color.FromArgb(255, r, g, b));
    }

    // Build a single-character glyph string from a Segoe Fluent Icons hex codepoint.
    // Source files thus stay pure ASCII while the UI gets full icon glyphs.
    private static string Glyph(string hex) => char.ConvertFromUtf32(Convert.ToInt32(hex, 16));

    private static FeatureCard Card(string name, string glyphHex, string color, string brief) => new()
    {
        Name = name,
        Glyph = Glyph(glyphHex),
        Brush = Hex(color),
        Brief = brief
    };

    // Each card has a distinct Segoe Fluent Icons glyph chosen to evoke its theme.
    private static List<FeatureCard> BuildWhatsNew() => new()
    {
        Card("AI Visa Assistant — free, no key", "E99A", "#FCBF49",
            "Pollinations.ai-backed chat — bot avatars, animated typing dots, markdown-rendered replies with bold orange accents and clickable links, Copy button on every answer."),
        Card("Rich markdown answers", "E790", "#F77F00",
            "Assistant replies now render with golden headings, side-bar lead paragraphs, bright-orange bold accents, bullet lists, numbered steps, inline code, and clickable hyperlinks."),
        Card("Modern composer pill", "E724", "#F77F00",
            "Big rounded composer with 2px orange border, 64px height, search-icon tile, 16px input text, prominent 'Send' pill button + Enter/Shift+Enter hint."),
        Card("Traveler search by name or passport", "E721", "#2C5F6F",
            "Filter the people list as you type — match by full name OR passport number to find anyone instantly."),
        Card("Per-traveler timeline", "E81C", "#B85B00",
            "Alerts and upcoming events grouped by traveler in collapsible cards. Stats bar, search, expand-all controls. All cards collapsed by default."),
        Card("Document export with decryption", "E896", "#1B873B",
            "Export any vaulted file to a chosen folder — automatically decrypted on the way out, original filename preserved, auto-suffix on collisions."),
        Card("Per-traveler vault folder naming", "E8B7", "#003049",
            "New uploads land in {FullName}_{PassportNumber} folders inside the vault — easier to navigate than numeric IDs."),
        Card("Saved Searches & Deadlines redesign", "E787", "#FCBF49",
            "Hero header, in-page Save Filter button, flag-to-flag bookmarks with category chips, severity-colored result hero with three countdown tiles."),
        Card("Curated country briefings", "E82D", "#D62828",
            "Long-form visa guides per country: routes by length of stay, fees, processing times and document checklists. Iraq and the UAE are included; more countries can be added."),
        Card("Brand-aligned visa-type colors", "E790", "#ACBFA4",
            "Replaced the shiny blue/yellow/violet visa chips with theme-flowing slate-teal, burnt-orange, and navy across all five Requirement types."),
        Card("Enhanced sidebar with logo + sections", "ECAA", "#2C5F6F",
            "App logo + section headers (DISCOVER / TRAVELERS / ABOUT). Theme-aware selection colors, colored Settings gear in footer."),
        Card("Add-rule dialog redesigned", "E78B", "#B85B00",
            "Wider 760px card, full-width inputs, shorter labels (no more clipped 'Cost (USD…)'), all sections fit in one view."),
        Card("Soft hero gradients", "E790", "#003049",
            "Slate-teal → navy gradient replaces shiny system-accent oranges on Home, Search, and Saved hero panels.")
    };

    private static List<FeatureCard> BuildPages() => new()
    {
        Card("Home", "E80F", "#003049",
            "Dashboard with passport stats, alerts, top visa-free destinations, and quick-action shortcuts. (Ctrl+1)"),
        Card("Search", "E721", "#D62828",
            "Filter by passport, destination, intent, and travel date — see every visa rule that fits. (Ctrl+2)"),
        Card("Map View", "E909", "#F77F00",
            "World map color-coded by visa requirement for your selected passport. (Ctrl+3)"),
        Card("Compare", "E8AB", "#FCBF49",
            "Side-by-side passport comparison — strength, visa-free count, and gap analysis. (Ctrl+4)"),
        Card("Country Profile", "E128", "#ACBFA4",
            "Any country: passport access, who can visit, visa categories, transit advice, plus a curated briefing where one exists. (Ctrl+5)"),
        Card("Travelers", "E716", "#003049",
            "Manage people, passports, applications, and document attachments. Type-ahead search by name OR passport number. OCR-scan passports from a photo. (Ctrl+6)"),
        Card("Timeline", "E787", "#D62828",
            "Per-traveler grouped alerts and upcoming events — collapsible cards, stats bar, search, and per-person count chips. (Ctrl+7)"),
        Card("Saved", "E734", "#F77F00",
            "Bookmarked filters with flag-to-flag rows + a deadline calculator with severity hero, trip summary, and three countdown tiles. (Ctrl+8)"),
        Card("App Features", "E946", "#FCBF49",
            "This page — every feature, every service, and what's new. (Ctrl+9)"),
        Card("AI Assistant", "E99A", "#F77F00",
            "Free chat assistant — Pollinations.ai backed, no API key needed, markdown-rendered replies, copy-to-clipboard, suggestion chips. (Ctrl+0)"),
        Card("Settings", "E713", "#262626",
            "Default passport, theme, data update controls, vault encryption toggle, AI Assistant model picker, preferences.")
    };

    private static List<FeatureCard> BuildServices() => new()
    {
        // Database — barrel-shaped storage glyph
        Card("Database", "EBD2", "#003049",
            "SQLite storage for visa rules, travelers, passports, applications, documents. Non-destructive schema migrations preserve manual edits."),
        // Visa Filter — funnel
        Card("Visa Filter", "E71C", "#D62828",
            "Powers Search and Map — fast filtered queries by origin, destination, category, and date."),
        // People & Passports
        Card("People & Passports", "E716", "#F77F00",
            "Travelers, passports, applications, evergreen documents, and muted-alert keys. Drives the Travelers page and Timeline."),
        // Compliance — checkmark
        Card("Compliance", "E73E", "#FCBF49",
            "Passport-validity rules — 6-month rule, blank-pages, travel feasibility verdicts, calendar-year stay caps for select countries."),
        // Notifications — bell
        Card("Notifications", "EA8F", "#ACBFA4",
            "Builds alerts for expiring passports and application deadlines — now grouped per traveler in the Timeline. Honors per-alert mute keys."),
        // Passport OCR — camera
        Card("Passport OCR", "E722", "#003049",
            "Windows OCR reads MRZ from a passport photo and pre-fills name, number, dates, nationality."),
        // Vault Storage — lock
        Card("Vault Storage", "E72E", "#D62828",
            "Encrypted document attachments — AES-256-CBC + DPAPI key wrapping, relative vault: paths, per-traveler {Name}_{PassportNumber} folders, on-demand decrypt + export."),
        // Country Briefings — book
        Card("Country Briefings", "E82D", "#F77F00",
            "74 hand-curated 2024–2026 country briefings — visa types, latest changes, app-integration tips, official portal URLs."),
        // Country Flags — flag
        Card("Country Flags", "EB50", "#FCBF49",
            "Bundled PNG flags for ~200 countries — works offline, sidesteps Windows emoji-flag rendering."),
        // Country Regions — globe
        Card("Country Regions", "E128", "#ACBFA4",
            "Region grouping (Schengen, GCC, EU, ASEAN, Middle East, EAC…) for filtering and analytics."),
        // Pathways — map / route
        Card("Pathways", "E707", "#003049",
            "Maps high-level intents (Tourism, Work, Investor, Digital Nomad, Ancestry) to underlying visa categories."),
        // Mobility Index — passport strength chart
        Card("Mobility Index", "EBE7", "#B85B00",
            "Passport-strength ranking and welcoming-country score — caches per-passport visa-free counts and rank, powers Compare and Home stats."),
        // Transit Visa Advisor — airplane
        Card("Transit Visa Advisor", "E709", "#D62828",
            "Detects when a passport needs an Airport Transit Visa (Schengen ATV / UK DATV) for hub layovers."),
        // Document Checklist — list
        Card("Document Checklist", "E8FD", "#F77F00",
            "Builds the right documents-to-bring list per visa rule — passport, photo, funds, sponsor letter, insurance phrasing, etc."),
        // Saved Searches — bookmark / star
        Card("Saved Searches", "E734", "#FCBF49",
            "Persists bookmarked filter combinations + powers the redesigned in-page Save Filter button on the Saved & Deadlines page."),
        // Auto Update — sync / refresh
        Card("Auto Update", "E895", "#ACBFA4",
            "Free auto-update — pulls a public passport-index CSV, upserts into SQLite, preserves manual edits via the IsUserEdited flag."),
        // App Settings — gear
        Card("App Settings", "E713", "#003049",
            "User preferences: default passport, theme, last update timestamp, update URL, vault root, encryption flag."),
        // Seed Data Fallback — cloud download
        Card("Seed Data Fallback", "E91B", "#D62828",
            "First-run seed used if the bundled CSV can't be read — keeps the app functional out of the box."),
        // AI Assistant — bot
        Card("AI Assistant Service", "E99A", "#F77F00",
            "Pollinations.ai HTTP client — free, no key, OpenAI-compatible chat completions. Manual JSON via Utf8JsonWriter (trim-safe). Configurable model + system prompt."),
        // Markdown Renderer — text accent
        Card("Markdown Renderer", "E790", "#FCBF49",
            "In-bubble markdown parser for the assistant — bold, headings, bullet/numbered lists, inline code, clickable hyperlinks, side-bar lead paragraphs."),
        // Document Exporter — download
        Card("Document Exporter", "E896", "#1B873B",
            "Folder-picker driven decrypt-and-copy pipeline: extracts a vaulted file (encrypted or not) to any folder under its original name, auto-suffix on collisions."),
        // Service Container — puzzle / connect
        Card("Service Container", "EA86", "#262626",
            "Static service container that wires Database, Filter, Saved, People, Compliance, Notifications, Updates, Briefings, and the AI Assistant together.")
    };
}
