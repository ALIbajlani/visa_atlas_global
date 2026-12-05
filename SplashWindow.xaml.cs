using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace VisaAtlas;

public sealed partial class SplashWindow : Window
{
    private const int SplashWidth = 820;
    private const int SplashHeight = 600;
    private const int MinDurationMs = 4000;

    private readonly TaskCompletionSource _minDuration = new();

    public SplashWindow()
    {
        InitializeComponent();
        ConfigurePresenter();
    }

    /// <summary>
    /// Resolves once the splash has been on-screen for at least the minimum
    /// duration — used by App so the brand reveal isn't cut short by a fast
    /// SQLite warm-up.
    /// </summary>
    public Task MinDurationReached => _minDuration.Task;

    private void ConfigurePresenter()
    {
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.IsResizable = false;
            p.IsMaximizable = false;
            p.IsMinimizable = false;
            p.IsAlwaysOnTop = true;
            p.SetBorderAndTitleBar(false, false);
        }

        AppWindow.IsShownInSwitchers = false;

        // Center on the primary display's work area.
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var work = area.WorkArea;
        var x = work.X + (work.Width - SplashWidth) / 2;
        var y = work.Y + (work.Height - SplashHeight) / 2;
        AppWindow.MoveAndResize(new RectInt32(x, y, SplashWidth, SplashHeight));
    }

    private void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        EntryStoryboard.Begin();
        AmbientStoryboard.Begin();
        _ = Task.Delay(MinDurationMs).ContinueWith(_ => _minDuration.TrySetResult());
    }

    /// <summary>Plays the exit animation and closes the window.</summary>
    public Task FadeOutAndCloseAsync()
    {
        var tcs = new TaskCompletionSource();
        void Done(object? _, object __)
        {
            ExitStoryboard.Completed -= Done;
            try { Close(); } catch { }
            tcs.TrySetResult();
        }
        ExitStoryboard.Completed += Done;
        try { ExitStoryboard.Begin(); }
        catch
        {
            try { Close(); } catch { }
            tcs.TrySetResult();
        }
        return tcs.Task;
    }
}
