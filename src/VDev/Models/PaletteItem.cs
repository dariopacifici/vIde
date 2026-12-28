using Avalonia.Media;

namespace VDev.Models;

public enum PaletteItemKind
{
    File,
    Command,
    Hint,
}

/// <summary>Voce mostrata nella command palette / quick open.</summary>
public sealed class PaletteItem
{
    public required string Title { get; init; }
    public string Subtitle { get; init; } = "";
    public string Shortcut { get; init; } = "";
    public string Badge { get; init; } = "FILE";
    public string SearchText { get; init; } = "";
    public bool HasShortcut => !string.IsNullOrEmpty(Shortcut);
    public PaletteItemKind Kind { get; init; } = PaletteItemKind.File;
    public string Payload { get; init; } = "";
    public IBrush BadgeBackground { get; init; } = PaletteBrushes.NeutralBackground;
    public IBrush BadgeForeground { get; init; } = PaletteBrushes.NeutralForeground;
}

public static class PaletteBrushes
{
    public static readonly IBrush AccentForeground = new SolidColorBrush(Color.Parse("#5EEAD4"));
    public static readonly IBrush AccentBackground = new SolidColorBrush(Color.Parse("#265EEAD4"));
    public static readonly IBrush NeutralForeground = new SolidColorBrush(Color.Parse("#9AA9BC"));
    public static readonly IBrush NeutralBackground = new SolidColorBrush(Color.Parse("#26111924"));
    public static readonly IBrush HintBackground = new SolidColorBrush(Color.Parse("#1A64748B"));
}
