using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using VDev.Core;
using VDev.Models;
using VDev.Services;

namespace VDev.Views;

public partial class MainWindow : Window
{
    private readonly ConfigService _configService;
    private AppConfig _config;
    private readonly AppState _state;
    private readonly AppArgs _args;

    private string? _workspaceRoot;
    private bool _startupCompleted;
    private bool _allowClose;
    private bool _isClosing;
    private bool _zenMode;
    private bool _zenRequested;
    private bool _showExplorer;
    private bool _showPanel;
    private double _normalWidth;
    private double _normalHeight;
    private double _explorerWidth;
    private double _panelWidth;
    private int _toastVersion;

    private bool _overlayOpen => PaletteOverlay.IsVisible || PromptOverlay.IsVisible || CloseConfirmOverlay.IsVisible;

    public MainWindow(ConfigService configService, AppConfig config, AppState state, AppArgs args)
    {
        _configService = configService;
        _config = config;
        _state = state;
        _args = args;
        _zenRequested = args.Zen || config.Ui.ZenOnStart;

        InitializeComponent();
        DataContext = this;

        _normalWidth = state.WindowWidth ?? config.Ui.WindowWidth;
        _normalHeight = state.WindowHeight ?? config.Ui.WindowHeight;
        Width = _normalWidth;
        Height = _normalHeight;

        _showExplorer = config.Ui.ShowExplorer;
        _showPanel = config.Ui.ShowOpenCode;

        _explorerWidth = state.ExplorerWidth ?? config.Ui.ExplorerWidth;
        _panelWidth = state.OpenCodeWidth ?? config.Ui.OpenCodeWidth;

        SetupEditor();
        SetupExplorer();
        SetupTerminals();
        SetupPaletteHost();
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);

        Opened += OnWindowOpened;
        Closing += OnWindowClosing;
        Closed += (_, _) => CleanupOnClosed();
        SizeChanged += (_, _) =>
        {
            if (WindowState == WindowState.Normal)
            {
                _normalWidth = Width;
                _normalHeight = Height;
            }
        };

        ApplyConfigToUi(applyLayout: true);
        RefreshChrome();
    }

    public ObservableCollection<FileNode> ExplorerItems { get; } = [];
    public ObservableCollection<DocumentTab> Documents { get; } = [];

    /// <summary>Chiamato da App dopo la splash: apre workspace/file e prepara la UI.</summary>
    public async Task InitializeAsync(string? workspace, string? file)
    {
        if (!string.IsNullOrWhiteSpace(workspace) && Directory.Exists(workspace))
        {
            await OpenWorkspaceAsync(workspace, file, announce: false);
        }
        else if (!string.IsNullOrWhiteSpace(file) && File.Exists(file))
        {
            await OpenFileAsync(file);
        }

        RefreshChrome();
    }

    private void OnWindowOpened(object? sender, EventArgs e)
    {
        if (!_startupCompleted)
        {
            return;
        }

        FocusActiveSurface();
    }

    /// <summary>Chiamato da App quando la finestra principale è visibile e la splash è chiusa.</summary>
    public void OnStartupCompleted()
    {
        _startupCompleted = true;

        if (_zenRequested)
        {
            SetZenMode(true, showToast: true);
        }

        if (_showPanel && _panelTab == PanelTab.OpenCode && EffectiveOpenCodeAutoStart)
        {
            if (!_zenMode)
            {
                StartOpenCode();
            }
            else
            {
                _openCodePendingStart = true;
            }
        }

        FocusActiveSurface();
    }

    public void FocusActiveSurface()
    {
        if (_activeDocument is not null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_overlayOpen)
                {
                    return;
                }

                Editor.Focus();
            }, DispatcherPriority.Background);
        }
    }

    private void ApplyConfigToUi(bool applyLayout)
    {
        ThemeService.Apply(_config);
        ApplyEditorConfiguration();
        ApplyTerminalConfiguration();

        if (applyLayout)
        {
            ApplyLayoutVisibility();
        }

        SpacesStatusText.Text = $"Spazi: {_config.Editor.TabSize}";
    }

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        e.Cancel = true;
        if (_isClosing)
        {
            return;
        }

        _isClosing = true;
        try
        {
            // Eventuali overlay aperti non devono bloccare la conferma di chiusura.
            if (PaletteOverlay.IsVisible)
            {
                ClosePalette(restoreFocus: false);
            }

            if (PromptOverlay.IsVisible)
            {
                CompletePrompt(null);
            }

            foreach (var document in Documents.ToList())
            {
                if (!document.IsDirty)
                {
                    continue;
                }

                var decision = await ConfirmCloseAsync(document);
                if (decision == CloseDecision.Cancel)
                {
                    _isClosing = false;
                    return;
                }

                if (decision == CloseDecision.Save)
                {
                    var saved = await SaveDocumentAsync(document, saveAs: false, showFeedback: false);
                    if (!saved)
                    {
                        _isClosing = false;
                        return;
                    }
                }
                else
                {
                    document.IsDirty = false;
                }
            }

            DisposeRunSession();
            SaveStateOnClose();
            _allowClose = true;
            Close();
        }
        catch (Exception ex)
        {
            AppLog.Write("Errore durante la chiusura", ex);
            _isClosing = false;
        }
    }

    private void SaveStateOnClose()
    {
        CapturePanelWidths();
        _state.LastWorkspace = _workspaceRoot;
        _state.WindowWidth = _normalWidth > 0 ? _normalWidth : Width;
        _state.WindowHeight = _normalHeight > 0 ? _normalHeight : Height;
        _state.ExplorerWidth = Math.Clamp(_explorerWidth, 180, 560);
        _state.OpenCodeWidth = Math.Clamp(_panelWidth, 360, 1400);
        _configService.SaveState(_state);
    }

    private void RefreshChrome()
    {
        var hasDocuments = Documents.Count > 0;
        var hasActive = _activeDocument is not null;

        TabStrip.IsVisible = hasDocuments && !_zenMode;
        Editor.IsVisible = hasActive;
        EmptyState.IsVisible = !hasActive;

        UpdateBreadcrumb();
        UpdateWindowTitle();
        UpdateRunButtonState();
    }

    private void UpdateBreadcrumb()
    {
        if (_activeDocument is null)
        {
            BreadcrumbText.Text = "";
            return;
        }

        if (_activeDocument.IsUntitled || _workspaceRoot is null)
        {
            BreadcrumbText.Text = _activeDocument.Title;
            return;
        }

        var relative = WorkspaceHelpers.ToRelative(_activeDocument.FilePath, _workspaceRoot);
        if (relative == _activeDocument.FilePath)
        {
            BreadcrumbText.Text = _activeDocument.Title;
            return;
        }

        BreadcrumbText.Text = string.Join("  ›  ", relative.Split('/', StringSplitOptions.RemoveEmptyEntries));
    }

    private void UpdateWindowTitle()
    {
        var title = AppInfo.Name;
        if (_workspaceRoot is not null)
        {
            title = $"{Path.GetFileName(_workspaceRoot.TrimEnd(Path.DirectorySeparatorChar))} — {title}";
        }

        if (_activeDocument is not null)
        {
            title = $"{_activeDocument.Title}{(_activeDocument.IsDirty ? " ●" : "")} — {title}";
        }

        Title = title;
    }

    public void ShowToast(string message, ToastKind kind = ToastKind.Info)
    {
        var version = ++_toastVersion;
        ToastText.Text = message;
        ToastIcon.Data = kind switch
        {
            ToastKind.Warning => (Geometry)Application.Current!.FindResource("IconWarning")!,
            ToastKind.Error => (Geometry)Application.Current!.FindResource("IconError")!,
            _ => (Geometry)Application.Current!.FindResource("IconCheck")!,
        };
        ToastIcon.Foreground = kind switch
        {
            ToastKind.Warning => new SolidColorBrush(Color.Parse("#FBBF24")),
            ToastKind.Error => new SolidColorBrush(Color.Parse("#F87171")),
            _ => new SolidColorBrush(ThemeService.ParseColor(_config.Appearance.Accent, Color.Parse("#5EEAD4"))),
        };
        ToastBorder.IsVisible = true;
        _ = HideToastLaterAsync(version, kind is ToastKind.Error or ToastKind.Warning ? 4600 : 2600);
    }

    private async Task HideToastLaterAsync(int version, int delayMilliseconds)
    {
        await Task.Delay(delayMilliseconds);
        if (version == _toastVersion)
        {
            ToastBorder.IsVisible = false;
        }
    }
}
