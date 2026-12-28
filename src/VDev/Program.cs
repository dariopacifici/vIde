using Avalonia;
using VDev.Models;
using VDev.Services;

namespace VDev;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Any(a => a is "-h" or "--help"))
        {
            Console.WriteLine(AppArgs.HelpText);
            return 0;
        }

        if (args.Any(a => a is "-v" or "--version"))
        {
            Console.WriteLine($"{AppInfo.Name} {AppInfo.Version}");
            return 0;
        }

        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            AppLog.Write("Errore fatale non gestito", ex);
            Console.Error.WriteLine($"{AppInfo.Name}: errore fatale: {ex.Message}");
            return 1;
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
