using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using VisaAtlas.Services;

namespace VisaAtlas;

public partial class App : Application
{
    private Window? _window;

    // P/Invoke for maximising the window via Win32 because the Windows App SDK
    // Window class doesn't expose WindowState (no built-in Maximize call).
    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    public FrameworkElement? MainRoot { get; private set; }
    public Window MainWindow() => _window ?? throw new InvalidOperationException("MainWindow not initialised");

    public App()
    {
        InitializeComponent();
        UnhandledException += (s, e) =>
        {
            LogStartupError(e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            if (e.ExceptionObject is Exception ex) LogStartupError(ex);
        };
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        SplashWindow? splash = null;
        try
        {
            try
            {
                splash = new SplashWindow();
                splash.Activate();
            }
            catch (Exception splashEx)
            {
                // Splash is decorative — never block startup if it fails.
                LogStartupError(splashEx);
                splash = null;
            }

            // Run DB init in parallel with the splash's minimum reveal duration.
            // Whichever finishes last gates MainWindow activation, so the user
            // always sees the full brand reveal even on a warm DB.
            var initTask = AppServices.Database.InitializeAsync();
            if (splash != null)
                await Task.WhenAll(initTask, splash.MinDurationReached);
            else
                await initTask;

            AppServices.Notifications.RegisterIfNeeded();
            _window = new MainWindow();
            if (_window.Content is FrameworkElement root)
            {
                MainRoot = root;
                AppSettings.ApplyStoredTheme(root);
            }
            _window.Activate();

            // Launch maximized — Windows App SDK doesn't expose WindowState
            // directly, so we go through Win32 ShowWindow on the underlying HWND.
            try
            {
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(_window);
                const int SW_MAXIMIZE = 3;
                ShowWindow(hwnd, SW_MAXIMIZE);
            }
            catch { /* best-effort; the user can still maximize manually */ }

            // Sequential hand-off: MainWindow becomes visible behind the still-
            // on-top splash, then the splash fades out, revealing the main UI.
            if (splash != null)
                await splash.FadeOutAndCloseAsync();
        }
        catch (Exception ex)
        {
            try { splash?.Close(); } catch { }
            LogStartupError(ex);
            throw;
        }
    }

    public static void LogStartupError(Exception ex)
    {
        try
        {
            var folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VisaAtlas");
            Directory.CreateDirectory(folder);
            var log = Path.Combine(folder, "startup.log");
            File.AppendAllText(log,
                $"[{DateTime.Now:O}] {ex.GetType().FullName}: {ex.Message}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { /* swallow */ }
    }
}
