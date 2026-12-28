using VDev.Core;
using VDev.Services;

namespace VDev.Models;

/// <summary>Badge compatto e colori associati a un linguaggio, condivisi tra schede e command palette.</summary>
public static class LanguageBadges
{
    public static string For(LanguageInfo language) => language.Id switch
    {
        "c" => "C",
        "csharp" => "C#",
        "javascript" => "JS",
        "typescript" => "TS",
        "python" => "PY",
        "json" => "{}",
        "markdown" => "M",
        "html" => "<>",
        "xml" => "</>",
        "css" or "scss" => "#",
        "shellscript" => "$",
        "yaml" => "Y",
        "sql" => "SQL",
        "dockerfile" => "D",
        "makefile" or "cmake" => "MK",
        _ => "•",
    };

    public static Avalonia.Media.IBrush Foreground(LanguageInfo language)
    {
        var color = ThemeService.ParseColor(language.ColorHex, Avalonia.Media.Color.Parse("#94A3B8"));
        return new Avalonia.Media.SolidColorBrush(color);
    }

    public static Avalonia.Media.IBrush Background(LanguageInfo language)
    {
        var color = ThemeService.ParseColor(language.ColorHex, Avalonia.Media.Color.Parse("#94A3B8"));
        return new Avalonia.Media.SolidColorBrush(
            Avalonia.Media.Color.FromArgb(0x26, color.R, color.G, color.B));
    }
}
