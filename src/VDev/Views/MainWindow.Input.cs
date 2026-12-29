using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using VDev.Core;
using VDev.Models;
using VDev.Services;

namespace VDev.Views;

public partial class MainWindow
{
    // Le definizioni di colonna non generano campi dal NameScope: le esponiamo per indice.
    private ColumnDefinition ExplorerColumn => MainArea.ColumnDefinitions[1];
    private ColumnDefinition PanelColumn => MainArea.ColumnDefinitions[5];

    // ------------------------------------------------------------------ helper classi / layout

    private static void SetClass(StyledElement element, string className, bool enabled)
    {
        if (enabled)
        {
            if (!element.Classes.Contains(className))
            {
                element.Classes.Add(className);
            }
        }
        else
        {
            element.Classes.Remove(className);
        }
    }

    /// <summary>Memorizza la larghezza corrente dei pannelli prima di nasconderli o entrare in Zen.</summary>
    private void CapturePanelWidths()
    {
        if (_zenMode)
        {
            return;
        }

        if (_showExplorer && ExplorerColumn.ActualWidth >= 120)
        {
            _explorerWidth = ExplorerColumn.ActualWidth;
        }

        if (_showPanel && PanelColumn.ActualWidth >= 200)
        {
            _panelWidth = PanelColumn.ActualWidth;
        }
    }

    private void ApplyLayoutVisibility()
    {
        if (RootGrid.RowDefinitions.Count < 3)
        {
            return;
        }

        CapturePanelWidths();

        var chrome = !_zenMode;
        TopBar.IsVisible = chrome;
        StatusBar.IsVisible = chrome;
        ActivityRail.IsVisible = chrome;
        RootGrid.RowDefinitions[0].Height = new GridLength(chrome ? 48 : 0);
        RootGrid.RowDefinitions[2].Height = new GridLength(chrome ? 26 : 0);

        var explorerVisible = chrome && _showExplorer;
        ExplorerPane.IsVisible = explorerVisible;
        ExplorerSplitter.IsVisible = explorerVisible;
        ExplorerColumn.MinWidth = explorerVisible ? 160 : 0;
        ExplorerColumn.Width = new GridLength(explorerVisible ? Math.Clamp(_explorerWidth, 160, 560) : 0);

        var panelVisible = chrome && _showPanel;
        RightPanel.IsVisible = panelVisible;
        PanelSplitter.IsVisible = panelVisible;
        PanelColumn.MinWidth = panelVisible ? 320 : 0;
        PanelColumn.Width = new GridLength(panelVisible ? Math.Clamp(_panelWidth, 320, 1400) : 0);

        ZenBadge.IsVisible = false;
        TabStrip.IsVisible = Documents.Count > 0 && !_zenMode;

        UpdateRailState();
    }

    private void UpdateRailState()
    {
        SetClass(RailFilesButton, "active", _showExplorer && !_zenMode);
        SetClass(RailOpenCodeButton, "active", _showPanel && _panelTab == PanelTab.OpenCode && !_zenMode);
    }

    private void ToggleExplorer()
    {
        if (_zenMode)
        {
            return;
        }

        if (_showExplorer)
        {
            CapturePanelWidths();
        }

        _showExplorer = !_showExplorer;
        ApplyLayoutVisibility();
    }

    private void SetPanelVisible(bool visible)
    {
        if (_showPanel == visible)
        {
            return;
        }

        if (!visible)
        {
            CapturePanelWidths();
        }

        _showPanel = visible;
        ApplyLayoutVisibility();

        if (!visible)
        {
            FocusActiveSurface();
            return;
        }

        if (_panelTab == PanelTab.OpenCode)
        {
            if (!_openCodeStarted && !OpenCodeTerminal.IsRunning && EffectiveOpenCodeAutoStart)
            {
                StartOpenCode();
            }

            UpdateOpenCodeIndicator();
            if (OpenCodeTerminal.IsRunning)
            {
                FocusTerminal(OpenCodeTerminal);
            }
        }
        else if (_panelTab == PanelTab.Shell)
        {
            StartShell();
            FocusTerminal(ShellTerminal);
        }
    }

    private void ToggleOpenCodePanel()
    {
        if (_zenMode)
        {
            SetZenMode(false, showToast: false);
            ShowPanelOnTab(PanelTab.OpenCode, manual: true);
            return;
        }

        if (_showPanel && _panelTab == PanelTab.OpenCode)
        {
            SetPanelVisible(false);
            return;
        }

        var wasHidden = !_showPanel;
        if (wasHidden)
        {
            _showPanel = true;
            ApplyLayoutVisibility();
        }

        SetPanelTab(PanelTab.OpenCode, manual: wasHidden || _openCodePendingStart);
    }

    private void ShowPanelOnTab(PanelTab tab, bool manual = false)
    {
        if (_zenMode)
        {
            SetZenMode(false, showToast: false);
        }

        if (!_showPanel)
        {
            _showPanel = true;
            ApplyLayoutVisibility();
        }

        SetPanelTab(tab, manual);
    }

    private void SetZenMode(bool enabled, bool showToast)
    {
        if (_zenMode == enabled)
        {
            return;
        }

        if (enabled)
        {
            CapturePanelWidths();
        }

        _zenMode = enabled;
        ApplyLayoutVisibility();
        RefreshChrome();

        if (enabled && showToast)
        {
            ShowToast("Modalità Zen · F10 o Esc per uscire", ToastKind.Info);
        }

        FocusActiveSurface();
    }

    private void ToggleFullScreen()
    {
        WindowState = WindowState == WindowState.FullScreen
            ? WindowState.Normal
            : WindowState.FullScreen;
    }

    // ------------------------------------------------------------------ tastiera

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (CloseConfirmOverlay.IsVisible)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CompleteCloseConfirm(CloseDecision.Cancel);
            }

            return;
        }

        if (PromptOverlay.IsVisible)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CompletePrompt(null);
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                CompletePrompt(PromptInput.Text ?? string.Empty);
            }

            return;
        }

        if (PaletteOverlay.IsVisible)
        {
            HandlePaletteKeyDown(e);
            return;
        }

        var modifiers = e.KeyModifiers;
        var ctrl = modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Meta);
        var shift = modifiers.HasFlag(KeyModifiers.Shift);
        var alt = modifiers.HasFlag(KeyModifiers.Alt);
        var terminalFocused = IsTerminalFocused();

        // Tasti funzione sempre attivi, anche quando il terminale (OpenCode) ha il focus.
        switch (e.Key)
        {
            case Key.F4:
                e.Handled = true;
                ToggleOpenCodePanel();
                return;
            case Key.F5 when shift:
                e.Handled = true;
                StopActiveRun();
                return;
            case Key.F5:
                e.Handled = true;
                _ = RunActiveFileAsync();
                return;
            case Key.F10:
                e.Handled = true;
                SetZenMode(!_zenMode, showToast: true);
                return;
            case Key.F11:
                e.Handled = true;
                ToggleFullScreen();
                return;
        }

        // Tutti gli altri tasti appartengono alla TUI quando il terminale ha il focus.
        if (terminalFocused)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (_zenMode)
            {
                e.Handled = true;
                SetZenMode(false, showToast: false);
            }

            return;
        }

        if (e.Key == Key.F1)
        {
            e.Handled = true;
            OpenPalette(PaletteMode.Commands);
            return;
        }

        if (ctrl && !alt)
        {
            switch (e.Key)
            {
                case Key.S:
                    e.Handled = true;
                    if (shift)
                    {
                        _ = SaveActiveAsAsync();
                    }
                    else
                    {
                        _ = SaveActiveAsync();
                    }

                    return;
                case Key.R when shift:
                    e.Handled = true;
                    _ = ReloadActiveDocumentFromDiskAsync();
                    return;
                case Key.P:
                    e.Handled = true;
                    OpenPalette(shift ? PaletteMode.Commands : PaletteMode.Files);
                    return;
                case Key.B when !shift:
                    e.Handled = true;
                    ToggleExplorer();
                    return;
                case Key.O:
                    e.Handled = true;
                    if (shift)
                    {
                        _ = PickWorkspaceAsync();
                    }
                    else
                    {
                        _ = PickFilesAsync();
                    }

                    return;
                case Key.W:
                    e.Handled = true;
                    if (_activeDocument is not null)
                    {
                        _ = CloseDocumentAsync(_activeDocument);
                    }

                    return;
                case Key.N:
                    e.Handled = true;
                    NewUntitledDocument();
                    return;
                case Key.OemComma:
                    e.Handled = true;
                    _ = OpenConfigFileAsync(workspaceConfig: false);
                    return;
                case Key.OemTilde:
                    e.Handled = true;
                    ToggleOpenCodePanel();
                    return;
                case Key.Tab:
                    e.Handled = true;
                    CycleDocument(shift ? -1 : 1);
                    return;
                case Key.F:
                    e.Handled = true;
                    OpenSearchPanel(replace: false);
                    return;
                case Key.H:
                    e.Handled = true;
                    OpenSearchPanel(replace: true);
                    return;
            }
        }

        if (e.Key == Key.F3)
        {
            var searchPanel = Editor.SearchPanel;
            if (searchPanel is not null && !searchPanel.IsClosed)
            {
                e.Handled = true;
                if (shift)
                {
                    searchPanel.FindPrevious();
                }
                else
                {
                    searchPanel.FindNext();
                }
            }
        }
    }

    private void OpenSearchPanel(bool replace)
    {
        if (_activeDocument is null)
        {
            return;
        }

        var searchPanel = Editor.SearchPanel;
        if (searchPanel is null)
        {
            return;
        }

        if (searchPanel.IsClosed)
        {
            searchPanel.Open();
            var selection = Editor.TextArea.Selection;
            if (!selection.IsEmpty && !selection.IsMultiline)
            {
                searchPanel.SearchPattern = selection.GetText();
            }
        }

        searchPanel.IsReplaceMode = replace;
        Dispatcher.UIThread.Post(searchPanel.Reactivate, DispatcherPriority.Input);
    }

    private void CycleDocument(int delta)
    {
        if (Documents.Count == 0)
        {
            return;
        }

        var index = _activeDocument is null ? 0 : Documents.IndexOf(_activeDocument);
        if (index < 0)
        {
            index = 0;
        }

        var next = ((index + delta) % Documents.Count + Documents.Count) % Documents.Count;
        SelectDocument(Documents[next]);
        FocusActiveSurface();
    }

    // ------------------------------------------------------------------ configurazione

    private async Task OpenConfigFileAsync(bool workspaceConfig)
    {
        if (workspaceConfig)
        {
            if (_workspaceRoot is null)
            {
                ShowToast("Apri prima una cartella di lavoro", ToastKind.Warning);
                return;
            }

            var path = Path.Combine(_workspaceRoot, ConfigService.WorkspaceConfigFileName);
            if (!File.Exists(path))
            {
                try
                {
                    await File.WriteAllTextAsync(path, "{\n}\n", new UTF8Encoding(false));
                }
                catch (Exception ex)
                {
                    ShowToast($"Impossibile creare {ConfigService.WorkspaceConfigFileName}: {ex.Message}", ToastKind.Error);
                    return;
                }

                await RefreshTreeAndIndexAsync();
            }

            await OpenFileAsync(path);
            return;
        }

        try
        {
            _configService.EnsureConfigFile();
        }
        catch (Exception ex)
        {
            AppLog.Write("Creazione config.json fallita", ex);
        }

        await OpenFileAsync(_configService.ConfigPath);
    }

    private async Task RefreshExplorerAsync()
    {
        if (_workspaceRoot is null)
        {
            ShowToast("Apri prima una cartella di lavoro", ToastKind.Info);
            return;
        }

        ReloadTree();
        await RefreshIndexAsync();
        var branch = WorkspaceHelpers.GetGitBranch(_workspaceRoot);
        GitBranchText.Text = branch ?? "—";
        ToolTip.SetTip(GitBranchText, branch is not null ? $"Branch Git: {branch}" : "Nessun repository Git");
        ShowToast("Explorer aggiornato", ToastKind.Success);
    }

    // ------------------------------------------------------------------ comandi (command palette)

    private async Task ExecuteCommandAsync(string commandId)
    {
        switch (commandId)
        {
            case "cmd.openFolder":
                await PickWorkspaceAsync();
                break;
            case "cmd.openFile":
                await PickFilesAsync();
                break;
            case "cmd.newFile":
                NewUntitledDocument();
                break;
            case "cmd.save":
                await SaveActiveAsync();
                break;
            case "cmd.saveAs":
                await SaveActiveAsAsync();
                break;
            case "cmd.reloadFile":
                await ReloadActiveDocumentFromDiskAsync();
                break;
            case "cmd.closeTab":
                if (_activeDocument is not null)
                {
                    await CloseDocumentAsync(_activeDocument);
                }

                break;
            case "cmd.run":
                await RunActiveFileAsync();
                break;
            case "cmd.stop":
                StopActiveRun();
                break;
            case "cmd.toggleExplorer":
                ToggleExplorer();
                break;
            case "cmd.toggleOpenCode":
                ToggleOpenCodePanel();
                break;
            case "cmd.restartOpenCode":
                ShowPanelOnTab(PanelTab.OpenCode, manual: true);
                await RestartOpenCodeAsync();
                break;
            case "cmd.showShell":
                ShowPanelOnTab(PanelTab.Shell, manual: true);
                break;
            case "cmd.showOutput":
                ShowPanelOnTab(PanelTab.Output);
                break;
            case "cmd.clearOutput":
                ClearOutput();
                break;
            case "cmd.restartShell":
                ShowPanelOnTab(PanelTab.Shell, manual: true);
                await RestartShellAsync();
                break;
            case "cmd.toggleZen":
                SetZenMode(!_zenMode, showToast: true);
                break;
            case "cmd.toggleFullscreen":
                ToggleFullScreen();
                break;
            case "cmd.openConfig":
                await OpenConfigFileAsync(workspaceConfig: false);
                break;
            case "cmd.openWorkspaceConfig":
                await OpenConfigFileAsync(workspaceConfig: true);
                break;
            case "cmd.reloadConfig":
                await ReloadConfigurationAsync();
                break;
            case "cmd.refreshExplorer":
                await RefreshExplorerAsync();
                break;
            case "cmd.newFolder":
                await CreateFolderInteractiveAsync();
                break;
            case "cmd.about":
                ShowToast($"vDev {AppInfo.Version} · made By dpDev · config: {_configService.ConfigPath}", ToastKind.Info);
                break;
        }
    }

    // ------------------------------------------------------------------ handler UI: top bar, rail, stati vuoti

    private void WorkspaceButton_Click(object? sender, RoutedEventArgs e) => _ = PickWorkspaceAsync();

    private void PaletteButton_Click(object? sender, RoutedEventArgs e) => OpenPalette(PaletteMode.Files);

    private void OpenCodeButton_Click(object? sender, RoutedEventArgs e) => ToggleOpenCodePanel();

    private void ZenButton_Click(object? sender, RoutedEventArgs e) => SetZenMode(!_zenMode, showToast: true);

    private void RailFilesButton_Click(object? sender, RoutedEventArgs e) => ToggleExplorer();

    private void RailSearchButton_Click(object? sender, RoutedEventArgs e) => OpenPalette(PaletteMode.Files);

    private void RailOpenCodeButton_Click(object? sender, RoutedEventArgs e) => ToggleOpenCodePanel();

    private void RailSettingsButton_Click(object? sender, RoutedEventArgs e) => _ = OpenConfigFileAsync(workspaceConfig: false);

    private void ExplorerNewFileButton_Click(object? sender, RoutedEventArgs e) => _ = CreateFileInteractiveAsync();

    private void ExplorerNewFolderButton_Click(object? sender, RoutedEventArgs e) => _ = CreateFolderInteractiveAsync();

    private async void ExplorerRefreshButton_Click(object? sender, RoutedEventArgs e) => await RefreshExplorerAsync();

    private void ExplorerOpenButton_Click(object? sender, RoutedEventArgs e) => _ = PickWorkspaceAsync();

    private void EmptyOpenFolderButton_Click(object? sender, RoutedEventArgs e) => _ = PickWorkspaceAsync();

    private void EmptyOpenFileButton_Click(object? sender, RoutedEventArgs e) => _ = PickFilesAsync();

    private void EmptyNewFileButton_Click(object? sender, RoutedEventArgs e) => NewUntitledDocument();
}
