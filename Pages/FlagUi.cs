using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using VisaAtlas.Services;

namespace VisaAtlas.Pages;

/// <summary>
/// Helpers for building Image-based country flags from code-behind.
/// </summary>
internal static class FlagUi
{
    /// <summary>
    /// Returns an Image bound to the bundled flag PNG, or null if unknown.
    /// </summary>
    public static Image? Build(string? country, double width = 22, double height = 14)
    {
        var path = CountryFlags.ImagePath(country);
        if (string.IsNullOrEmpty(path)) return null;
        return new Image
        {
            Source = new BitmapImage(new Uri(path)),
            Width = width,
            Height = height,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    /// <summary>
    /// Appends a flag Image to the panel if the country is recognised.
    /// </summary>
    public static void AppendTo(Panel panel, string? country, double width = 22, double height = 14)
    {
        var img = Build(country, width, height);
        if (img != null) panel.Children.Add(img);
    }

    /// <summary>
    /// Builds a horizontal StackPanel containing flag + country name.
    /// </summary>
    public static StackPanel BuildRow(string? country, double flagW = 22, double flagH = 14, double fontSize = 14)
    {
        var sp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        var img = Build(country, flagW, flagH);
        if (img != null) sp.Children.Add(img);
        sp.Children.Add(new TextBlock
        {
            Text = country ?? string.Empty,
            FontSize = fontSize,
            VerticalAlignment = VerticalAlignment.Center
        });
        return sp;
    }
}
