using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using VDev.Core;
using VDev.Models;
using VDev.Services;
using VDev.Views;

namespace VDev;

public partial class App : Application
{
    private static readonly TimeSpan MinimumSplashDuration = TimeSpan.FromMilliseconds(2200);

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var args = AppArgs.Parse(desktop.Args);
            var splash = new SplashWindow();
            desktop.MainWindow = splash;
            desktop.ShutdownMode = ShutdownMode.OnLastWindowClose;
            splash.Show();
            _ = StartAsync(desktop, splash, args);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static async Task StartAsync(
        IClassicDesktopStyleApplicationLifetime desktop,
        SplashWindow splash,
        AppArgs args)
    {
        var clock = Stopwatch.StartNew();
        try
        {
            var configService = new ConfigService();
            AppLog.Initialize(configService.LogPath);
            AppLog.Write($"Avvio di {AppInfo.Name} {AppInfo.Version}");

            var warnings = new List<string>();
            var state = configService.LoadState();
            var (workspace, file, pathWarning) = ResolveStartupPath(args, state);
            if (pathWarning is not null)
            {
                warnings.Add(pathWarning);
            }

            // Configurazione utente + override .vdev.json del workspace.
            var config = configService.Load(workspace, w => warnings.Add(w));

            splash.SetStage("Caricamento configurazione…", 24);
            ThemeService.Apply(config);

            await Task.Delay(100);
            splash.SetStage("Preparazione editor…", 44);

            var main = new MainWindow(configService, config, state, args);
            await Task.Delay(90);

            splash.SetStage("Scansione workspace…", 64);
            await main.InitializeAsync(workspace, file);

            splash.SetStage("Risveglio OpenCode…", 86);
            var remaining = MinimumSplashDuration - clock.Elapsed;
            if (remaining > TimeSpan.Zero)
            {
                await Task.Delay(remaining);
            }

            splash.SetStage("Pronto.", 100);
            await Task.Delay(140);

            desktop.MainWindow = main;
            main.Show();
            main.Activate();

            await splash.PlayExitAsync();
            splash.Close();

            main.OnStartupCompleted();
            if (warnings.Count > 0)
            {
                main.ShowToast(string.Join("  ·  ", warnings.Take(2)), ToastKind.Warning);
            }

            AppLog.Write($"Avvio completato in {clock.ElapsedMilliseconds} ms");
        }
        catch (Exception ex)
        {
            AppLog.Write("Errore durante l'avvio", ex);
            splash.SetStage($"Errore di avvio: {ex.Message}", 100);
        }
    }

    private static (string? Workspace, string? File, string? Warning) ResolveStartupPath(AppArgs args, VDev.Core.AppState state)
    {
        if (!string.IsNullOrWhiteSpace(args.Path))
        {
            var candidate = Path.GetFullPath(Environment.ExpandEnvironmentVariables(args.Path));
            if (File.Exists(candidate))
            {
                return (Path.GetDirectoryName(candidate), candidate, null);
            }

            if (Directory.Exists(candidate))
            {
                return (candidate, null, null);
            }

            return (LastWorkspaceIfValid(state), null, $"Percorso non trovato: {args.Path}");
        }

        return (LastWorkspaceIfValid(state), null, null);
    }

    private static string? LastWorkspaceIfValid(VDev.Core.AppState state) =>
        !string.IsNullOrWhiteSpace(state.LastWorkspace) && Directory.Exists(state.LastWorkspace)
            ? state.LastWorkspace
            : null;
}
