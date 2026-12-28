using Avalonia;
using Avalonia.Media;
using VDev.Core;

namespace VDev.Services;

/// <summary>Applica il colore accento scelto nella configurazione alle risorse dinamiche dell'app.</summary>
public static class ThemeService
{
    public static void Apply(AppConfig config)
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        var accent = ParseColor(config.Appearance.Accent, Color.Parse("#5EEAD4"));
        var secondary = ParseColor(config.Appearance.Secondary, Color.Parse("#818CF8"));
        var middle = Mix(accent, Color.Parse("#38BDF8"), 0.72);

        var resources = app.Resources;
        resources["AccentColor"] = accent;
        resources["SecondaryColor"] = secondary;
        resources["Accent"] = new SolidColorBrush(accent);
        resources["Accent2"] = new SolidColorBrush(middle);
        resources["Secondary"] = new SolidColorBrush(secondary);
        resources["AccentSoft"] = new SolidColorBrush(WithAlpha(accent, 0x1F));
        resources["AccentSoftStrong"] = new SolidColorBrush(WithAlpha(accent, 0x38));
        resources["AccentBorder"] = new SolidColorBrush(WithAlpha(accent, 0x70));
        resources["AccentGradient"] = BuildGradient(accent, middle, secondary, 0);
        resources["AccentGradientHorizontal"] = BuildGradient(accent, middle, secondary, 0);
        resources["AccentGradientHover"] = BuildGradient(
            Lighten(accent, 0.22),
            Lighten(middle, 0.22),
            Lighten(secondary, 0.22),
            0);
        resources["HeroTextGradient"] = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse("#FFFFFF"), 0),
                new GradientStop(Lighten(accent, 0.55), 1),
            },
        };
    }

    public static Color ParseColor(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return fallback;
        }

        return Color.TryParse(hex.Trim(), out var color) ? color : fallback;
    }

    private static LinearGradientBrush BuildGradient(Color a, Color b, Color c, byte alpha)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        };
        brush.GradientStops.Add(new GradientStop(WithAlpha(a, 255), 0));
        brush.GradientStops.Add(new GradientStop(WithAlpha(b, 255), 0.55));
        brush.GradientStops.Add(new GradientStop(WithAlpha(c, 255), 1));
        return brush;
    }

    private static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    private static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * amount),
        (byte)Math.Round(a.G + (b.G - a.G) * amount),
        (byte)Math.Round(a.B + (b.B - a.B) * amount));

    private static Color Lighten(Color color, double amount) => Mix(color, Colors.White, amount);
}
