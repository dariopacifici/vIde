using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Terminal.Avalonia;
using Terminal.Emulation;
using Terminal.Pty;
using VDev.Core;
using VDev.Models;
using VDev.Services;

namespace VDev.Views;

public partial class MainWindow
{
    private enum PanelTab
    {
        OpenCode,
        Shell,
        Output,
    }

    private const int MaxRunOutputChars = 400_000;

    private PanelTab _panelTab = PanelTab.OpenCode;
    private bool _openCodeStarted;
    private bool _openCodePendingStart;
    private bool _openCodeFallbackShell;
    private bool _openCodeNoticeWanted;
    private bool _openCodeExitError;
    private bool _shellStarted;
    private bool _terminalsConfigured;

    private readonly StringBuilder _runOutput = new();
    private readonly StringBuilder _pendingOutput = new();
    private DispatcherTimer? _outputTimer;
    private RunSession? _runSession;
    private DateTime _runStartedAt;
    private bool _stopRequested;

    private bool EffectiveOpenCodeAutoStart => _config.OpenCode.AutoStart && !_args.NoOpenCode;

    // ------------------------------------------------------------------ configurazione terminali

    private void SetupTerminals()
    {
        ConfigureTerminal(OpenCodeTerminal);
        ConfigureTerminal(ShellTerminal);
        _terminalsConfigured = true;
        UpdateOpenCodeIndicator();
        UpdatePanelHeaderButtons();
        ApplyLayoutVisibility();
    }

    private void ConfigureTerminal(TerminalControl terminal)
    {
        terminal.ShowScrollbar = true;
        terminal.DetectUrls = true;
        terminal.DetectFilePaths = true;
        terminal.ShellReady += OnTerminalShellReady;
        terminal.Exited += OnTerminalExited;
        terminal.LinkActivated += OnTerminalLinkActivated;
        ApplyTerminalOptions(terminal);
    }

    private void ApplyTerminalOptions(TerminalControl terminal)
    {
        terminal.FontFamily = (FontFamily)Application.Current!.FindResource("MonoFont")!;
        terminal.FontSize = _config.Terminal.FontSize;
        terminal.ScrollbackCapacity = Math.Clamp(_config.Terminal.ScrollbackLines, 500, 50_000);
        terminal.Palette = BuildTerminalTheme();
    }

    private void ApplyTerminalConfiguration()
    {
        if (!_terminalsConfigured)
        {
            return;
        }

        ApplyTerminalOptions(OpenCodeTerminal);
        ApplyTerminalOptions(ShellTerminal);
    }

    private TerminalTheme BuildTerminalTheme()
    {
        var accent = ThemeService.ParseColor(_config.Appearance.Accent, Color.Parse("#5EEAD4"));
        var ansi = new[]
        {
            "#0B1119", "#F87171", "#4ADE80", "#FBBF24", "#60A5FA", "#C084FC", "#5EEAD4", "#D7E2EF",
            "#4B5D73", "#FCA5A5", "#86EFAC", "#FDE68A", "#93C5FD", "#D8B4FE", "#99F6E4", "#F8FAFC",
        }.Select(Color.Parse).ToArray();

        return new TerminalTheme(
            Color.Parse("#0B1119"),
            Color.Parse("#D7E2EF"),
            accent,
            Color.Parse("#3A4A63"),
            ansi);
    }

    private PtyOptions BuildOpenCodeOptions(string executable)
    {
        var workingDirectory = ResolveWorkingDirectory();
        var environment = BuildEnvironment(workingDirectory);

        // La sessione deve restare dentro il terminale integrato: rimuove eventuali variabili
        // ereditate da un'istanza OpenCode del desktop che potrebbero dirottarla altrove.
        environment["OPENCODE_CLIENT"] = null;
        environment["OPENCODE_SESSION_ID"] = null;
        environment["OPENCODE"] = null;

        return new PtyOptions
        {
            Command = executable,
            Arguments = BuildOpenCodeArguments(executable, _config.OpenCode.Args),
            WorkingDirectory = workingDirectory,
            Environment = environment,
        };
    }

    /// <summary>
    /// Argomenti con cui lanciare la CLI di OpenCode. Per la TUI aggiunge <c>--standalone</c>
    /// (server privato nella sessione embedded) se la CLI lo supporta e l'utente non ha già
    /// scelto un server, un sottocomando o un altro flag.
    /// </summary>
    private static string[] BuildOpenCodeArguments(string executable, string[]? configured)
    {
        var args = configured?.Where(a => a is not null).ToList() ?? [];
        if (!OpenCodeLocator.SupportsStandalone(executable))
        {
            return args.ToArray();
        }

        if (args.Any(a => a is "--standalone" or "-h" or "--help" or "-v" or "--version" or "--server" || a.StartsWith("--server=", StringComparison.Ordinal)))
        {
            return args.ToArray();
        }

        if (HasOpenCodeSubcommand(args))
        {
            return args.ToArray();
        }

        return ["--standalone", .. args];
    }

    private static readonly HashSet<string> OpenCodeSubcommands = new(StringComparer.Ordinal)
    {
        "upgrade", "update", "uninstall", "acp", "api", "auth", "debug", "mcp", "plugin", "models",
        "stats", "mini", "run", "session", "service", "reload", "machine", "pair", "serve",
    };

    private static readonly HashSet<string> OpenCodeOptionsWithValue = new(StringComparer.Ordinal)
    {
        "--server", "-s", "--session", "-p", "--prompt", "--log-level", "--completions",
    };

    private static bool HasOpenCodeSubcommand(List<string> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (OpenCodeOptionsWithValue.Contains(arg))
            {
                i++;
                continue;
            }

            if (arg.StartsWith('-'))
            {
                continue;
            }

            return OpenCodeSubcommands.Contains(arg);
        }

        return false;
    }

    private PtyOptions BuildShellOptions()
    {
        var configured = string.IsNullOrWhiteSpace(_config.Terminal.Shell)
            ? Environment.GetEnvironmentVariable("SHELL")
            : _config.Terminal.Shell;

        string? shell = null;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            shell = OpenCodeLocator.ResolveCommand(configured);
            if (shell is null && File.Exists(configured))
            {
                shell = configured;
            }
        }

        shell ??= File.Exists("/bin/bash") ? "/bin/bash" : "/bin/sh";
        var workingDirectory = ResolveWorkingDirectory();
        return new PtyOptions
        {
            Command = shell,
            Arguments = [],
            WorkingDirectory = workingDirectory,
            Environment = BuildEnvironment(workingDirectory),
        };
    }

    private string ResolveWorkingDirectory()
    {
        if (_workspaceRoot is not null && Directory.Exists(_workspaceRoot))
        {
            return _workspaceRoot;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Directory.Exists(home) ? home : Environment.CurrentDirectory;
    }

    private Dictionary<string, string?> BuildEnvironment(string workingDirectory)
    {
        var environment = new Dictionary<string, string?>
        {
            ["VDEV_IDE"] = AppInfo.Name,
            ["VDEV_VERSION"] = AppInfo.Version,
            ["VDEV_WORKSPACE"] = _workspaceRoot ?? workingDirectory,
        };

        // Arricchisce il PATH con le posizioni tipiche di OpenCode e dei tool utente,
        // così anche avviando vDev dal menu applicazioni i terminali trovano tutto.
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var additions = new[]
        {
            Path.Combine(home, ".opencode", "bin"),
            Path.Combine(home, ".local", "bin"),
            Path.Combine(home, ".npm-global", "bin"),
        };
        var missing = additions.Where(d => Directory.Exists(d) && !currentPath.Contains(d, StringComparison.Ordinal)).ToList();
        if (missing.Count > 0)
        {
            environment["PATH"] = string.Join(':', missing.Concat([currentPath]));
        }

        return environment;
    }

    // ------------------------------------------------------------------ OpenCode

    private void StartOpenCode(bool manual = false)
    {
        if (_openCodeStarted || OpenCodeTerminal.IsRunning)
        {
            return;
        }

        var executable = OpenCodeLocator.Resolve(_config.OpenCode.Command);
        if (executable is null)
        {
            var desktopClient = OpenCodeLocator.FindDesktopClient(_config.OpenCode.Command);
            StartOpenCodeFallback(
                manual,
                desktopClient is null
                    ? null
                    : $"\"{desktopClient}\" è il client desktop di OpenCode e aprirebbe una finestra esterna. vDev usa la CLI di OpenCode: installala (es. in ~/.opencode/bin) oppure imposta openCode.command, poi premi Riavvia. Nel frattempo è attiva una shell di fallback.");
            return;
        }

        try
        {
            _openCodeStarted = true;
            _openCodeFallbackShell = false;
            _openCodeExitError = false;
            _openCodeNoticeWanted = false;
            OpenCodeNotice.IsVisible = false;
            var options = BuildOpenCodeOptions(executable);
            OpenCodeTerminal.Start(options);
            var argsText = options.Arguments is { Count: > 0 } ? " " + string.Join(' ', options.Arguments) : string.Empty;
            AppLog.Write($"OpenCode avviato: {executable}{argsText} (workspace: {ResolveWorkingDirectory()})");
        }
        catch (Exception ex)
        {
            _openCodeStarted = false;
            AppLog.Write("Avvio OpenCode fallito", ex);
            ShowOpenCodeNotice($"Impossibile avviare OpenCode ({ex.Message}). Puoi usare la scheda Shell o controllare opencode.command nella configurazione.", isError: true);
            ShowToast("Impossibile avviare OpenCode · controlla il log", ToastKind.Error);
        }

        UpdateOpenCodeIndicator();
        UpdateRailState();
    }

    private void StartOpenCodeFallback(bool manual, string? customNotice = null)
    {
        try
        {
            _openCodeStarted = true;
            _openCodeFallbackShell = true;
            _openCodeExitError = false;
            _openCodePendingStart = false;
            OpenCodeTerminal.Start(BuildShellOptions());
            ShowOpenCodeNotice(
                customNotice ?? $"OpenCode non trovato (comando: \"{_config.OpenCode.Command}\"). È attiva una shell di fallback: installa OpenCode oppure imposta opencode.command in config.json, poi premi Riavvia.",
                isError: false);

            if (manual)
            {
                ShowToast("OpenCode non trovato · avviata shell di fallback", ToastKind.Warning);
            }
            else
            {
                ShowToast("OpenCode non trovato · avviata shell di fallback (F4 per il pannello)", ToastKind.Warning);
            }
        }
        catch (Exception ex)
        {
            _openCodeStarted = false;
            AppLog.Write("Avvio shell di fallback fallito", ex);
            ShowOpenCodeNotice($"Impossibile avviare una shell: {ex.Message}", isError: true);
            ShowToast("Impossibile avviare il terminale", ToastKind.Error);
        }

        UpdateOpenCodeIndicator();
    }

    private void RestartOpenCode() => _ = RestartOpenCodeAsync();

    private async Task RestartOpenCodeAsync()
    {
        _openCodePendingStart = false;
        _openCodeNoticeWanted = false;
        OpenCodeNotice.IsVisible = false;

        if (!await StopTerminalAsync(OpenCodeTerminal))
        {
            ShowToast("La sessione OpenCode non risponde: riprova tra qualche istante", ToastKind.Warning);
            return;
        }

        _openCodeStarted = false;
        StartOpenCode(manual: true);
        FocusTerminal(OpenCodeTerminal);
    }

    private void StartShell()
    {
        if (_shellStarted || ShellTerminal.IsRunning)
        {
            return;
        }

        try
        {
            _shellStarted = true;
            ShellTerminal.Start(BuildShellOptions());
        }
        catch (Exception ex)
        {
            _shellStarted = false;
            AppLog.Write("Avvio shell fallito", ex);
            ShowToast($"Impossibile avviare la shell: {ex.Message}", ToastKind.Error);
        }
    }

    private async Task RestartShellAsync()
    {
        if (!await StopTerminalAsync(ShellTerminal))
        {
            ShowToast("La shell non risponde: riprova tra qualche istante", ToastKind.Warning);
            return;
        }

        _shellStarted = false;
        StartShell();
        FocusTerminal(ShellTerminal);
    }

    private static async Task<bool> StopTerminalAsync(TerminalControl terminal, int timeoutMilliseconds = 2500)
    {
        if (!terminal.IsRunning)
        {
            return true;
        }

        try
        {
            terminal.Kill();
            using var cts = new CancellationTokenSource(timeoutMilliseconds);
            await terminal.WhenNotRunningAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            // il terminale sta ancora terminando
        }
        catch (Exception ex)
        {
            AppLog.Write("Arresto terminale fallito", ex);
        }

        return !terminal.IsRunning;
    }

    private void OnTerminalShellReady(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, OpenCodeTerminal))
        {
            if (_openCodeFallbackShell)
            {
                ShowOpenCodeNotice(
                    $"OpenCode non trovato (comando: \"{_config.OpenCode.Command}\"). È attiva una shell di fallback: installa OpenCode oppure imposta opencode.command in config.json, poi premi Riavvia.",
                    isError: false);
            }
            else
            {
                _openCodeNoticeWanted = false;
                _openCodeExitError = false;
                OpenCodeNotice.IsVisible = false;
            }
        }

        UpdateOpenCodeIndicator();
    }

    private void OnTerminalExited(object? sender, SessionExitedEventArgs e)
    {
        if (e.Reason == SessionEndReason.Replaced || _allowClose)
        {
            return;
        }

        if (ReferenceEquals(sender, OpenCodeTerminal))
        {
            var wasFallback = _openCodeFallbackShell;
            _openCodeStarted = false;
            _openCodePendingStart = false;

            if (wasFallback)
            {
                _openCodeExitError = false;
                ShowOpenCodeNotice(
                    "La shell di fallback è terminata. Premi Riavvia per riavviarla (o installa OpenCode).",
                    isError: false);
            }
            else if (e.Reason == SessionEndReason.Exited && (e.ExitCode ?? 0) == 0)
            {
                _openCodeExitError = false;
                ShowOpenCodeNotice("Sessione OpenCode terminata. Premi Riavvia per riaprirla.", isError: false);
            }
            else
            {
                _openCodeExitError = true;
                var code = e.ExitCode is { } c ? $"codice {c}" : (e.DisconnectReason ?? "connessione persa");
                ShowOpenCodeNotice($"OpenCode si è chiuso in modo anomalo ({code}). Controlla il log in ~/.cache/vdev/vdev.log e premi Riavvia.", isError: true);
            }

            UpdateOpenCodeIndicator();
            UpdateRailState();
        }
        else if (ReferenceEquals(sender, ShellTerminal))
        {
            _shellStarted = false;
            UpdatePanelHeaderButtons();
        }
    }

    private void ShowOpenCodeNotice(string message, bool isError)
    {
        OpenCodeNoticeText.Text = message;
        _openCodeNoticeWanted = true;
        OpenCodeNotice.IsVisible = _panelTab == PanelTab.OpenCode;
        if (isError)
        {
            _openCodeExitError = true;
        }
    }

    private void UpdateOpenCodeIndicator()
    {
        var resources = Application.Current!;
        IBrush brush;
        if (_openCodeStarted && OpenCodeTerminal.IsRunning)
        {
            brush = _openCodeFallbackShell
                ? new SolidColorBrush(Color.Parse("#FBBF24"))
                : (IBrush)resources.FindResource("Accent")!;
        }
        else if (_openCodeExitError)
        {
            brush = new SolidColorBrush(Color.Parse("#F87171"));
        }
        else
        {
            brush = new SolidColorBrush(Color.Parse("#64748B"));
        }

        OpenCodeStatusDot.Fill = brush;
    }

    private void OnTerminalLinkActivated(object? sender, LinkActivatedEventArgs e)
    {
        if (e.Kind != DetectedLinkKind.FilePath || string.IsNullOrEmpty(e.FilePath))
        {
            return;
        }

        try
        {
            var target = e.FilePath;
            if (!Path.IsPathRooted(target))
            {
                var baseDirectory = _workspaceRoot ?? ResolveWorkingDirectory();
                target = Path.GetFullPath(Path.Combine(baseDirectory, target));
            }

            if (File.Exists(target))
            {
                e.Handled = true;
                _ = OpenFileAsync(target, e.Line, e.Column);
            }
            else if (Directory.Exists(target))
            {
                e.Handled = true;
                _ = OpenWorkspaceAsync(target, announce: true);
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("Apertura link del terminale fallita", ex);
        }
    }

    private void FocusTerminal(TerminalControl terminal)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (terminal.IsVisible && !_overlayOpen)
            {
                terminal.Focus();
            }
        }, DispatcherPriority.Background);
    }

    // ------------------------------------------------------------------ pannello e schede

    private bool IsTerminalFocused()
    {
        var focused = FocusManager?.GetFocusedElement();
        if (focused is null)
        {
            return false;
        }

        if (ReferenceEquals(focused, OpenCodeTerminal) || ReferenceEquals(focused, ShellTerminal))
        {
            return true;
        }

        return focused is Visual visual &&
               (visual.FindAncestorOfType<TerminalControl>(includeSelf: true) is not null);
    }

    private void SetPanelTab(PanelTab tab, bool manual = false)
    {
        _panelTab = tab;

        SetClass(OpenCodeTabButton, "active", tab == PanelTab.OpenCode);
        SetClass(ShellTabButton, "active", tab == PanelTab.Shell);
        SetClass(OutputTabButton, "active", tab == PanelTab.Output);

        OpenCodeTerminal.IsVisible = tab == PanelTab.OpenCode;
        ShellTerminal.IsVisible = tab == PanelTab.Shell;
        OutputScroll.IsVisible = tab == PanelTab.Output;
        OpenCodeNotice.IsVisible = tab == PanelTab.OpenCode && _openCodeNoticeWanted;

        if (tab == PanelTab.OpenCode)
        {
            if (_openCodePendingStart)
            {
                _openCodePendingStart = false;
                manual = true;
            }

            if (!_openCodeStarted && !OpenCodeTerminal.IsRunning && (manual || EffectiveOpenCodeAutoStart))
            {
                StartOpenCode(manual);
            }

            UpdateOpenCodeIndicator();
            FocusTerminal(OpenCodeTerminal);
        }
        else if (tab == PanelTab.Shell)
        {
            if (!_shellStarted && !ShellTerminal.IsRunning)
            {
                StartShell();
            }

            FocusTerminal(ShellTerminal);
        }
        else
        {
            if (_activeDocument is not null)
            {
                Dispatcher.UIThread.Post(() => Editor.Focus(), DispatcherPriority.Background);
            }
        }

        UpdatePanelHeaderButtons();
        UpdateRailState();
    }

    private void UpdatePanelHeaderButtons()
    {
        RestartPanelButton.IsEnabled = _panelTab != PanelTab.Output;
        ClearPanelButton.IsEnabled = _panelTab == PanelTab.Output;

        if (_panelTab == PanelTab.Output)
        {
            ToolTip.SetTip(RestartPanelButton, "Nessuna sessione da riavviare nella scheda Output");
            ToolTip.SetTip(ClearPanelButton, "Pulisci l'output");
        }
        else if (_panelTab == PanelTab.Shell)
        {
            ToolTip.SetTip(RestartPanelButton, "Riavvia la shell");
            ToolTip.SetTip(ClearPanelButton, "Pulisci (Ctrl+L nella shell)");
            ClearPanelButton.IsEnabled = _shellStarted && ShellTerminal.IsRunning;
        }
        else
        {
            ToolTip.SetTip(RestartPanelButton, "Riavvia OpenCode");
            ToolTip.SetTip(ClearPanelButton, "Pulisci (Ctrl+L nella shell)");
            ClearPanelButton.IsEnabled = _openCodeFallbackShell && _openCodeStarted && OpenCodeTerminal.IsRunning;
        }
    }

    private void OpenCodeTabButton_Click(object? sender, RoutedEventArgs e) => SetPanelTab(PanelTab.OpenCode, manual: true);

    private void ShellTabButton_Click(object? sender, RoutedEventArgs e) => SetPanelTab(PanelTab.Shell, manual: true);

    private void OutputTabButton_Click(object? sender, RoutedEventArgs e) => SetPanelTab(PanelTab.Output);

    private async void RestartPanelButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_panelTab == PanelTab.OpenCode)
            {
                await RestartOpenCodeAsync();
            }
            else if (_panelTab == PanelTab.Shell)
            {
                await RestartShellAsync();
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("Riavvio pannello fallito", ex);
            ShowToast($"Riavvio non riuscito: {ex.Message}", ToastKind.Error);
        }
    }

    private void ClearPanelButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_panelTab == PanelTab.Output)
        {
            ClearOutput();
            return;
        }

        var terminal = _panelTab == PanelTab.OpenCode ? OpenCodeTerminal : ShellTerminal;
        var fallback = _panelTab == PanelTab.OpenCode && !_openCodeFallbackShell;
        if (!fallback && terminal.IsRunning)
        {
            // Ctrl+L: pulisce lo schermo nella shell.
            terminal.SendText("\f");
        }
    }

    private void ClosePanelButton_Click(object? sender, RoutedEventArgs e) => SetPanelVisible(false);

    // ------------------------------------------------------------------ esecuzione

    private async Task RunActiveFileAsync()
    {
        if (_runSession is not null)
        {
            ShowToast("Un'esecuzione è già in corso · Shift+F5 per fermarla", ToastKind.Info);
            return;
        }

        var document = _activeDocument;
        if (document is null)
        {
            ShowToast("Apri un file C, C#, JavaScript o Python per eseguirlo", ToastKind.Info);
            return;
        }

        if (document.IsUntitled || string.IsNullOrEmpty(document.FilePath))
        {
            ShowToast("Salva il file prima di eseguirlo (Ctrl+S)", ToastKind.Warning);
            return;
        }

        var plan = RunCommandBuilder.Build(document.FilePath, _workspaceRoot, _config, _configService.CacheDirectory);
        if (plan is null)
        {
            ShowToast($"{document.Language.DisplayName} non è eseguibile da vDev · supportati: C, C#, JavaScript, Python", ToastKind.Warning);
            return;
        }

        // Salva automaticamente le modifiche pendenti prima di eseguire.
        if (document.IsDirty)
        {
            var saved = await SaveDocumentAsync(document, saveAs: false, showFeedback: false);
            if (!saved)
            {
                return;
            }
        }

        if (_runSession is not null)
        {
            ShowToast("Un'esecuzione è già in corso · Shift+F5 per fermarla", ToastKind.Info);
            return;
        }

        // Mostra il pannello Output.
        _showPanel = true;
        ApplyLayoutVisibility();
        SetPanelTab(PanelTab.Output, manual: true);

        _runOutput.Clear();
        _pendingOutput.Clear();
        OutputText.Text = string.Empty;
        AppendOutputNow($"=== {plan.DisplayName} ===");
        AppendOutputNow($"$ {plan.ShellCommand}");
        AppendOutputNow(string.Empty);

        RunSession? session = null;
        try
        {
            _runStartedAt = DateTime.UtcNow;
            _stopRequested = false;
            session = RunSession.Start(
                plan,
                line => Dispatcher.UIThread.Post(() =>
                {
                    if (session is not null && ReferenceEquals(_runSession, session))
                    {
                        QueueOutputLine(line);
                    }
                }),
                line => Dispatcher.UIThread.Post(() =>
                {
                    if (session is not null && ReferenceEquals(_runSession, session))
                    {
                        QueueOutputLine(line);
                    }
                }),
                code =>
                {
                    var started = session;
                    if (started is not null)
                    {
                        Dispatcher.UIThread.Post(() => OnRunExited(started, code));
                    }
                });
        }
        catch (Exception ex)
        {
            AppLog.Write($"Avvio esecuzione fallito: {plan.ShellCommand}", ex);
            AppendOutputNow($"Impossibile avviare l'esecuzione: {ex.Message}");
            ShowToast($"Impossibile avviare l'esecuzione: {ex.Message}", ToastKind.Error);
            UpdateRunButtonState();
            return;
        }

        _runSession = session;
        StatusLeftText.Text = $"In esecuzione · {plan.DisplayName}";
        UpdateRunButtonState();
        UpdatePanelHeaderButtons();
    }

    private void StopActiveRun(bool quiet = false)
    {
        var session = _runSession;
        if (session is null)
        {
            if (!quiet)
            {
                ShowToast("Nessuna esecuzione in corso", ToastKind.Info);
            }

            return;
        }

        _stopRequested = true;
        if (!quiet)
        {
            QueueOutputLine(string.Empty);
            QueueOutputLine("— Arresto richiesto… —");
            FlushOutput();
        }

        try
        {
            session.Stop();
        }
        catch (Exception ex)
        {
            AppLog.Write("Arresto esecuzione fallito", ex);
        }

        StatusLeftText.Text = "Arresto in corso…";
        UpdateRunButtonState();
    }

    private void OnRunExited(RunSession session, int exitCode)
    {
        if (!ReferenceEquals(_runSession, session))
        {
            // Sessione sostituita o già chiusa.
            session.Dispose();
            return;
        }

        var elapsed = DateTime.UtcNow - _runStartedAt;
        var wasStopped = _stopRequested;
        _runSession = null;
        _stopRequested = false;
        session.Dispose();

        FlushOutput();
        AppendOutputNow(string.Empty);
        var seconds = elapsed.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture);
        AppendOutputNow(wasStopped
            ? $"— Esecuzione interrotta · {seconds} s —"
            : $"— Processo terminato con codice {exitCode} · {seconds} s —");

        StatusLeftText.Text = wasStopped
            ? "Esecuzione interrotta"
            : exitCode == 0
                ? "Esecuzione completata"
                : $"Terminato con codice {exitCode}";

        UpdateRunButtonState();
        UpdatePanelHeaderButtons();
    }

    private void QueueOutputLine(string line)
    {
        _pendingOutput.Append(line).Append('\n');
        if (_outputTimer is null)
        {
            _outputTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(55) };
            _outputTimer.Tick += (_, _) => FlushOutput();
        }

        if (!_outputTimer.IsEnabled)
        {
            _outputTimer.Start();
        }
    }

    private void FlushOutput()
    {
        _outputTimer?.Stop();
        if (_pendingOutput.Length == 0)
        {
            return;
        }

        _runOutput.Append(_pendingOutput);
        _pendingOutput.Clear();
        TrimRunOutput();
        OutputText.Text = _runOutput.ToString();
        Dispatcher.UIThread.Post(() => OutputScroll.ScrollToEnd(), DispatcherPriority.Background);
    }

    private void AppendOutputNow(string line)
    {
        FlushOutput();
        _runOutput.Append(line).Append('\n');
        TrimRunOutput();
        OutputText.Text = _runOutput.ToString();
        Dispatcher.UIThread.Post(() => OutputScroll.ScrollToEnd(), DispatcherPriority.Background);
    }

    private void TrimRunOutput()
    {
        if (_runOutput.Length <= MaxRunOutputChars)
        {
            return;
        }

        var removeCount = _runOutput.Length - (MaxRunOutputChars * 3 / 4);
        // Rimuove fino al primo a-capo per non spezzare una riga a metà.
        var newline = _runOutput.ToString(removeCount, Math.Min(200, _runOutput.Length - removeCount)).IndexOf('\n');
        removeCount += newline >= 0 ? newline + 1 : 0;
        _runOutput.Remove(0, Math.Min(removeCount, _runOutput.Length));
        _runOutput.Insert(0, "… output precedente troncato …\n");
    }

    private void ClearOutput()
    {
        _outputTimer?.Stop();
        _pendingOutput.Clear();
        _runOutput.Clear();
        OutputText.Text = string.Empty;
    }

    private void UpdateRunButtonState()
    {
        var running = _runSession is not null;
        var canRun = _activeDocument is not null && _activeDocument.Language.RunKind != RunKind.None;
        StopButton.IsEnabled = running && !_stopRequested;
        RunButton.IsEnabled = canRun && !running;
        OutputRunningDot.IsVisible = running;
    }

    private void DisposeRunSession()
    {
        _outputTimer?.Stop();
        if (_runSession is not null)
        {
            try
            {
                _runSession.Dispose();
            }
            catch (Exception ex)
            {
                AppLog.Write("Dispose RunSession fallito", ex);
            }

            _runSession = null;
        }
    }

    // ------------------------------------------------------------------ handler pulsanti esecuzione

    private async void RunButton_Click(object? sender, RoutedEventArgs e) => await RunActiveFileAsync();

    private void StopButton_Click(object? sender, RoutedEventArgs e) => StopActiveRun();

    private void CleanupOnClosed()
    {
        try
        {
            _outputTimer?.Stop();
            DisposeRunSession();
            DisposeWorkspaceWatcher();
            DisposeAllDocumentWatchers();
            _indexCts?.Cancel();
            _indexCts?.Dispose();
            _indexCts = null;

            foreach (var terminal in new[] { OpenCodeTerminal, ShellTerminal })
            {
                try
                {
                    if (terminal.IsRunning)
                    {
                        terminal.Kill();
                    }

                    terminal.Dispose();
                }
                catch (Exception ex)
                {
                    AppLog.Write("Dispose terminale fallito", ex);
                }
            }

            AppLog.Write("Chiusura completata");
        }
        catch (Exception ex)
        {
            AppLog.Write("Errore durante la pulizia finale", ex);
        }
    }
}
