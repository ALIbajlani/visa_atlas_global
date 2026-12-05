using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;
using VisaAtlas.Services;

namespace VisaAtlas.Pages;

public sealed partial class SettingsPage : Page
{
    private const string OriginKey = "DefaultOrigin";
    private const string ThemeKey = "AppTheme";
    private const string NotifKey = "NotificationsEnabled";
    private const string VaultKey = "DocumentVaultRoot";
    private const string AutoCheckKey = "AutoCheckUpdates";

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var origins = await AppServices.Filter.GetOriginCountriesAsync();
        DefaultOriginCombo.ItemsSource = origins;

        var saved = AppSettings.Get(OriginKey);
        if (saved != null && origins.Contains(saved))
            DefaultOriginCombo.SelectedItem = saved;

        ThemeRadios.SelectedIndex = AppSettings.Get(ThemeKey) switch
        {
            "Light" => 1,
            "Dark" => 2,
            _ => 0
        };

        NotificationsToggle.IsOn = AppSettings.Get(NotifKey) != "false";
        VaultPathBox.Text = AppSettings.Get(VaultKey) ?? string.Empty;
        EncryptionToggle.IsOn = AppSettings.Get("VaultEncryption") == "true";
        DbPathText.Text = AppServices.Database.ConnectionString;

        DataSourceBox.Text = AppServices.Updates.DataSourceUrl;
        AutoCheckToggle.IsOn = AppSettings.Get(AutoCheckKey) == "true";
        var savedModel = AppSettings.Get("AssistantModel") ?? "openai";
        for (int i = 0; i < GeminiModelBox.Items.Count; i++)
        {
            if (GeminiModelBox.Items[i] is ComboBoxItem item &&
                (string?)item.Tag == savedModel)
            {
                GeminiModelBox.SelectedIndex = i;
                break;
            }
        }
        if (GeminiModelBox.SelectedIndex < 0) GeminiModelBox.SelectedIndex = 0;
        UpdateGeminiStatus();
        await RefreshDbStats();
        await RefreshUpdateMeta();
    }

    private void GeminiModelBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GeminiModelBox.SelectedItem is ComboBoxItem item && item.Tag is string tag)
            AppSettings.Set("AssistantModel", tag);
        UpdateGeminiStatus();
    }

    private void UpdateGeminiStatus()
    {
        GeminiStatusText.Text =
            $"Provider: {AppServices.Gemini.Provider} · model: {AppServices.Gemini.Model}. " +
            "Click Test connection to verify.";
    }

    private async void OnTestGemini_Click(object sender, RoutedEventArgs e)
    {
        GeminiStatusText.Text = "Testing…";
        try
        {
            var reply = await AppServices.Gemini.AskAsync(
                "You are a connection-test responder. Reply with the single word OK.",
                new List<GeminiService.Message>
                {
                    new("user", "Reply with OK to confirm the connection.")
                });
            ShowStatus(InfoBarSeverity.Success, "Gemini reachable", $"Reply: {reply.Trim()}");
            UpdateGeminiStatus();
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, "Test failed", ex.Message);
        }
    }

    private async Task RefreshUpdateMeta()
    {
        var version = await AppServices.Updates.GetDataVersionAsync();
        var lastCheck = AppServices.Updates.LastCheck;
        var lastSuccess = AppServices.Updates.LastSuccess;
        UpdateMetaText.Text =
            $"Data version: {version ?? "—"} · Last check: {Format(lastCheck)} · Last success: {Format(lastSuccess)}";
    }

    private static string Format(DateTime? dt) =>
        dt.HasValue ? dt.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "never";

    private async Task RefreshDbStats()
    {
        try
        {
            var rules = await AppServices.Filter.GetOriginCountriesAsync();
            var people = await AppServices.People.ListPersonsAsync();
            var apps = await AppServices.People.ListApplicationsAsync();
            var saved = await AppServices.Saved.ListAsync();
            DbStatsText.Text = $"{rules.Count} origin passports · {people.Count} travelers · {apps.Count} applications · {saved.Count} saved searches.";
        }
        catch
        {
            DbStatsText.Text = string.Empty;
        }
    }

    private void DefaultOriginCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DefaultOriginCombo.SelectedItem is string s)
            AppSettings.Set(OriginKey, s);
    }

    private void ThemeRadios_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var (label, theme) = ThemeRadios.SelectedIndex switch
        {
            1 => ("Light", ElementTheme.Light),
            2 => ("Dark", ElementTheme.Dark),
            _ => ("Default", ElementTheme.Default)
        };
        AppSettings.Set(ThemeKey, label);

        if (App.Current is App app && app.MainRoot is FrameworkElement root)
            root.RequestedTheme = theme;
    }

    private void NotificationsToggle_Toggled(object sender, RoutedEventArgs e)
    {
        AppSettings.Set(NotifKey, NotificationsToggle.IsOn ? "true" : "false");
    }

    private void EncryptionToggle_Toggled(object sender, RoutedEventArgs e)
    {
        AppSettings.Set("VaultEncryption", EncryptionToggle.IsOn ? "true" : "false");
    }

    private void OnTestNotification_Click(object sender, RoutedEventArgs e)
    {
        AppServices.Notifications.TryShowToast(
            "Visa Atlas test alert",
            "Notifications are configured. You'll get one of these when a passport or visa is close to expiring.");
        ShowStatus(InfoBarSeverity.Informational, "Test sent",
            "Toast attempted — if no Action Center popup appeared, your environment may not support unpackaged toasts.");
    }

    private async void OnPickVault_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        var hwnd = WindowNative.GetWindowHandle(((App)Application.Current).MainWindow());
        InitializeWithWindow.Initialize(picker, hwnd);
        var folder = await picker.PickSingleFolderAsync();
        if (folder != null)
        {
            VaultPathBox.Text = folder.Path;
            AppSettings.Set(VaultKey, folder.Path);
            ShowStatus(InfoBarSeverity.Success, "Vault set", folder.Path);
        }
    }

    private void OnOpenVault_Click(object sender, RoutedEventArgs e)
    {
        var path = (VaultPathBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(path))
        {
            ShowStatus(InfoBarSeverity.Warning, "No path", "Pick or type a folder first.");
            return;
        }
        AppSettings.Set(VaultKey, path);
        try
        {
            if (!System.IO.Directory.Exists(path))
                System.IO.Directory.CreateDirectory(path);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, "Could not open", ex.Message);
        }
    }

    private async void OnRefreshSeedAsync_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            using var conn = new Microsoft.Data.Sqlite.SqliteConnection(AppServices.Database.ConnectionString);
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM Meta WHERE Key='SchemaVersion'";
            await cmd.ExecuteNonQueryAsync();
            await AppServices.Database.InitializeAsync();
            ShowStatus(InfoBarSeverity.Success, "Re-seeded", "Visa rules reloaded from CSV + JSON data files.");
            await RefreshDbStats();
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, "Re-seed failed", ex.Message);
        }
    }

    private void OnResetSourceUrl_Click(object sender, RoutedEventArgs e)
    {
        DataSourceBox.Text = UpdateService.DefaultDataUrl;
        AppServices.Updates.DataSourceUrl = UpdateService.DefaultDataUrl;
    }

    private void AutoCheckToggle_Toggled(object sender, RoutedEventArgs e)
    {
        AppSettings.Set(AutoCheckKey, AutoCheckToggle.IsOn ? "true" : "false");
    }

    private async void OnCheckUpdatesAsync_Click(object sender, RoutedEventArgs e)
    {
        var url = (DataSourceBox.Text ?? string.Empty).Trim();
        AppServices.Updates.DataSourceUrl = url;
        UpdateProgress.Visibility = Visibility.Visible;
        UpdateStatusText.Text = "Connecting…";
        try
        {
            var progress = new Progress<string>(s => UpdateStatusText.Text = s);
            var outcome = await AppServices.Updates.CheckAndApplyAsync(progress);
            UpdateStatusText.Text = outcome.Message;
            ShowStatus(outcome.Success ? InfoBarSeverity.Success : InfoBarSeverity.Error,
                outcome.Success ? "Update check complete" : "Update failed",
                outcome.Message);
            await RefreshUpdateMeta();
            await RefreshDbStats();
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = "Failed: " + ex.Message;
            ShowStatus(InfoBarSeverity.Error, "Update failed", ex.Message);
        }
        finally
        {
            UpdateProgress.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowStatus(InfoBarSeverity sev, string title, string msg)
    {
        StatusBar.Severity = sev;
        StatusBar.Title = title;
        StatusBar.Message = msg;
        StatusBar.IsOpen = true;
    }
}
