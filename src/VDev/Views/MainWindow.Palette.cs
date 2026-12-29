using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using VDev.Core;
using VDev.Models;
using VDev.Services;

namespace VDev.Views;

public partial class MainWindow
{
    private enum PaletteMode
    {
        Files,
        Commands,
    }

    private PaletteMode _paletteMode = PaletteMode.Files;
    private readonly ObservableCollection<PaletteItem> _paletteResults = [];
    private readonly List<string> _recentFiles = [];
    private bool _suppressPaletteText;
    private TaskCompletionSource<string?>? _promptTcs;
    private TaskCompletionSource<CloseDecision>? _closeTcs;

    private void SetupPaletteHost()
    {
        PaletteList.ItemsSource = _paletteResults;
    }

    // ------------------------------------------------------------------ palette: apertura / chiusura

    private void OpenPalette(PaletteMode mode)
    {
        if (PromptOverlay.IsVisible || CloseConfirmOverlay.IsVisible)
        {
            return;
        }

        _paletteMode = mode;
        _suppressPaletteText = true;
        PaletteInput.Text = string.Empty;
        _suppressPaletteText = false;

        UpdatePaletteModeUi();
        RebuildPaletteResults(string.Empty);

        PaletteOverlay.IsVisible = true;
        Dispatcher.UIThread.Post(() =>
        {
            PaletteInput.Focus();
            PaletteInput.CaretIndex = PaletteInput.Text?.Length ?? 0;
        }, DispatcherPriority.Background);
    }

    private void ClosePalette(bool restoreFocus = true)
    {
        if (!PaletteOverlay.IsVisible)
        {
            return;
        }

        PaletteOverlay.IsVisible = false;
        if (restoreFocus)
        {
            FocusActiveSurface();
        }
    }

    private void UpdatePaletteModeUi()
    {
        PaletteModeBadge.Text = _paletteMode == PaletteMode.Files ? "FILE" : "COMANDI";
        PaletteInput.PlaceholderText = _paletteMode == PaletteMode.Files
            ? "Cerca file per nome o percorso…"
            : "Cerca un comando…";
    }

    private void UpdatePaletteFooter(int resultCount)
    {
        if (_paletteMode == PaletteMode.Files)
        {
            PaletteFooterText.Text = resultCount > 0
                ? $"{resultCount} file · digita > per i comandi · ↑↓ per scorrere · ↵ per aprire"
                : "Digita > per i comandi · Esc per chiudere";
        }
        else
        {
            PaletteFooterText.Text = resultCount > 0
                ? $"{resultCount} comandi · ↑↓ per scorrere · ↵ per eseguire"
                : "Nessun comando corrispondente";
        }
    }

    private void PaletteOverlay_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ReferenceEquals(e.Source, PaletteOverlay))
        {
            ClosePalette();
        }
    }

    // ------------------------------------------------------------------ palette: risultati

    private void PaletteInput_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_suppressPaletteText || !PaletteOverlay.IsVisible)
        {
            return;
        }

        var text = PaletteInput.Text ?? string.Empty;
        if (_paletteMode == PaletteMode.Files && text.StartsWith('>'))
        {
            _paletteMode = PaletteMode.Commands;
            _suppressPaletteText = true;
            var stripped = text[1..].TrimStart();
            PaletteInput.Text = stripped;
            PaletteInput.CaretIndex = stripped.Length;
            _suppressPaletteText = false;
            UpdatePaletteModeUi();
            text = stripped;
        }

        RebuildPaletteResults(text);
    }

    private void RebuildPaletteResults(string query)
    {
        var trimmed = query.Trim();
        _paletteResults.Clear();

        if (_paletteMode == PaletteMode.Files)
        {
            if (_workspaceRoot is null)
            {
                _paletteResults.Add(HintItem(
                    "Nessun workspace aperto",
                    "Apri una cartella (Ctrl+Shift+O) per cercare tra i file del progetto"));
                UpdatePaletteFooter(0);
                return;
            }

            // I file recenti vengono prima; il resto segue l'ordine dell'indice.
            var ordered = new List<string>(_recentFiles.Count + _workspaceFiles.Count);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var recent in _recentFiles)
            {
                if (_workspaceFiles.Contains(recent, StringComparer.Ordinal) && seen.Add(recent))
                {
                    ordered.Add(recent);
                }
            }

            foreach (var file in _workspaceFiles)
            {
                if (seen.Add(file))
                {
                    ordered.Add(file);
                }
            }

            var scored = new List<(double Score, int Order, string Relative)>();
            for (var i = 0; i < ordered.Count; i++)
            {
                if (trimmed.Length == 0)
                {
                    scored.Add((0.01, i, ordered[i]));
                    continue;
                }

                var score = FuzzyMatcher.Score(trimmed, ordered[i]);
                if (score is not null)
                {
                    scored.Add((score.Value, i, ordered[i]));
                }
            }

            var top = trimmed.Length == 0
                ? scored
                : scored.OrderByDescending(s => s.Score).ThenBy(s => s.Order).ToList();

            foreach (var entry in top.Take(250))
            {
                _paletteResults.Add(CreateFilePaletteItem(entry.Relative));
            }

            if (_paletteResults.Count == 0)
            {
                _paletteResults.Add(_workspaceFiles.Count == 0
                    ? HintItem("Nessun file nel workspace", "Crea un file dall'Explorer oppure apri una cartella diversa")
                    : HintItem("Nessun file trovato", "Prova con un altro termine di ricerca"));
            }

            UpdatePaletteFooter(_paletteResults.Count(i => i.Kind == PaletteItemKind.File));
        }
        else
        {
            var commands = BuildCommands();
            var scored = new List<(double Score, int Order, PaletteItem Item)>();
            for (var i = 0; i < commands.Count; i++)
            {
                var command = commands[i];
                if (trimmed.Length == 0)
                {
                    scored.Add((0.01, i, command));
                    continue;
                }

                var score = FuzzyMatcher.Score(trimmed, command.SearchText);
                if (score is not null)
                {
                    scored.Add((score.Value, i, command));
                }
            }

            var ordered = trimmed.Length == 0
                ? scored
                : scored.OrderByDescending(s => s.Score).ThenBy(s => s.Order).ToList();
            foreach (var entry in ordered)
            {
                _paletteResults.Add(entry.Item);
            }

            if (_paletteResults.Count == 0)
            {
                _paletteResults.Add(HintItem("Nessun comando trovato", "Prova con un altro termine di ricerca"));
            }

            UpdatePaletteFooter(_paletteResults.Count(i => i.Kind == PaletteItemKind.Command));
        }

        PaletteList.SelectedIndex = _paletteResults.Count > 0 ? 0 : -1;
    }

    private PaletteItem CreateFilePaletteItem(string relativePath)
    {
        var fullPath = Path.Combine(_workspaceRoot!, relativePath.Replace('/', Path.DirectorySeparatorChar));
        var language = LanguageRegistry.GetByPath(fullPath);
        var directory = Path.GetDirectoryName(relativePath)?.Replace('\\', '/') ?? string.Empty;
        return new PaletteItem
        {
            Title = Path.GetFileName(relativePath),
            Subtitle = string.IsNullOrEmpty(directory) ? "radice del workspace" : directory,
            Badge = LanguageBadges.For(language),
            SearchText = relativePath,
            Kind = PaletteItemKind.File,
            Payload = fullPath,
            BadgeBackground = LanguageBadges.Background(language),
            BadgeForeground = LanguageBadges.Foreground(language),
        };
    }

    private static PaletteItem HintItem(string title, string subtitle) => new()
    {
        Title = title,
        Subtitle = subtitle,
        Badge = "—",
        Kind = PaletteItemKind.Hint,
        BadgeBackground = PaletteBrushes.HintBackground,
        BadgeForeground = PaletteBrushes.NeutralForeground,
    };

    private static PaletteItem CommandItem(string title, string subtitle, string badge, string payload, string keywords = "", string shortcut = "") => new()
    {
        Title = title,
        Subtitle = subtitle,
        Shortcut = shortcut,
        Badge = badge,
        SearchText = $"{title} {subtitle} {keywords}",
        Kind = PaletteItemKind.Command,
        Payload = payload,
        BadgeBackground = PaletteBrushes.AccentBackground,
        BadgeForeground = PaletteBrushes.AccentForeground,
    };

    private List<PaletteItem> BuildCommands() =>
    [
        CommandItem("Apri cartella…", "Scegli una nuova cartella di lavoro", "DIR", "cmd.openFolder", "apri cartella workspace open folder", "Ctrl+Shift+O"),
        CommandItem("Apri file…", "Apri uno o più file nell'editor", "FILE", "cmd.openFile", "apri file open", "Ctrl+O"),
        CommandItem("Nuovo file", "Crea una scheda non ancora salvata", "NEW", "cmd.newFile", "nuovo file new untitled", "Ctrl+N"),
        CommandItem("Nuova cartella", "Crea una cartella nel workspace", "DIR", "cmd.newFolder", "nuova cartella folder directory"),
        CommandItem("Salva", "Salva la scheda attiva", "SAVE", "cmd.save", "salva save"),
        CommandItem("Salva con nome…", "Salva la scheda attiva con un altro nome", "SAVE", "cmd.saveAs", "salva con nome save as"),
        CommandItem("Ricarica da disco", "Rilegge il file attivo dal disco (modifiche dell'agente o di altri programmi)", "SYNC", "cmd.reloadFile", "ricarica reload disco file agente esterno", "Ctrl+Shift+R"),
        CommandItem("Chiudi scheda", "Chiude la scheda attiva", "TAB", "cmd.closeTab", "chiudi scheda close tab"),
        CommandItem("Esegui file attivo", "C, C#, JavaScript o Python · risultato nel pannello Output", "RUN", "cmd.run", "esegui run avvia compila", "F5"),
        CommandItem("Ferma esecuzione", "Interrompe il processo in esecuzione", "STOP", "cmd.stop", "ferma stop interrompi", "Shift+F5"),
        CommandItem("Mostra/nascondi Explorer", "Pannello dei file del workspace", "SIDE", "cmd.toggleExplorer", "explorer file cartelle sidebar", "Ctrl+B"),
        CommandItem("Mostra/nascondi OpenCode", "Pannello dell'agente AI integrato", "AI", "cmd.toggleOpenCode", "opencode agente ai pannello", "F4"),
        CommandItem("Riavvia OpenCode", "Riavvia la sessione di OpenCode nel workspace corrente", "AI", "cmd.restartOpenCode", "riavvia restart opencode agente"),
        CommandItem("Apri scheda Shell", "Terminale di sistema nel pannello destro", "TERM", "cmd.showShell", "shell terminale bash terminal"),
        CommandItem("Riavvia Shell", "Riavvia il terminale di sistema", "TERM", "cmd.restartShell", "riavvia restart shell terminale"),
        CommandItem("Mostra Output", "Risultati dell'esecuzione", "OUT", "cmd.showOutput", "output esecuzione risultato"),
        CommandItem("Pulisci Output", "Svuota il buffer dell'output", "OUT", "cmd.clearOutput", "pulisci clear output"),
        CommandItem("Modalità Zen", "Solo editor, senza distrazioni", "ZEN", "cmd.toggleZen", "zen modalita distrazioni", "F10"),
        CommandItem("Schermo intero", "Attiva o disattiva lo schermo intero", "VIEW", "cmd.toggleFullscreen", "schermo intero fullscreen", "F11"),
        CommandItem("Apri configurazione", "~/.config/vdev/config.json", "CFG", "cmd.openConfig", "configurazione config impostazioni settings"),
        CommandItem("Apri configurazione workspace", ".vdev.json nella radice del workspace", "CFG", "cmd.openWorkspaceConfig", "configurazione workspace vdev.json override"),
        CommandItem("Ricarica configurazione", "Rilegge config.json e .vdev.json", "CFG", "cmd.reloadConfig", "ricarica reload configurazione config"),
        CommandItem("Aggiorna Explorer", "Rilegge i file del workspace", "SYNC", "cmd.refreshExplorer", "aggiorna refresh explorer sync"),
        CommandItem("Informazioni su vDev", $"Versione {AppInfo.Version} · made By dpDev", "i", "cmd.about", "informazioni about vdev versione"),
    ];

    private void HandlePaletteKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                ClosePalette();
                return;
            case Key.Up:
                e.Handled = true;
                MovePaletteSelection(-1);
                return;
            case Key.Down:
                e.Handled = true;
                MovePaletteSelection(1);
                return;
            case Key.Tab:
                e.Handled = true;
                MovePaletteSelection(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1);
                return;
            case Key.PageUp:
                e.Handled = true;
                MovePaletteSelection(-8);
                return;
            case Key.PageDown:
                e.Handled = true;
                MovePaletteSelection(8);
                return;
            case Key.Enter:
                e.Handled = true;
                _ = AcceptPaletteAsync();
                return;
        }
    }

    private void MovePaletteSelection(int delta)
    {
        var count = _paletteResults.Count;
        if (count == 0)
        {
            return;
        }

        var current = PaletteList.SelectedIndex;
        if (current < 0)
        {
            current = 0;
        }

        var next = ((current + delta) % count + count) % count;
        PaletteList.SelectedIndex = next;
        var item = _paletteResults[next];
        if (item.Kind != PaletteItemKind.Hint)
        {
            PaletteList.ScrollIntoView(item);
        }
    }

    private void PaletteList_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Visual visual &&
            visual.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is PaletteItem item)
        {
            PaletteList.SelectedItem = item;
            _ = AcceptPaletteAsync();
        }
    }

    private async Task AcceptPaletteAsync()
    {
        if (PaletteList.SelectedItem is not PaletteItem item || item.Kind == PaletteItemKind.Hint)
        {
            return;
        }

        ClosePalette(restoreFocus: false);

        if (item.Kind == PaletteItemKind.File)
        {
            var opened = await OpenFileAsync(item.Payload);
            if (opened)
            {
                Dispatcher.UIThread.Post(() => Editor.Focus(), DispatcherPriority.Background);
            }
        }
        else if (item.Kind == PaletteItemKind.Command)
        {
            await ExecuteCommandAsync(item.Payload);
        }
    }

    private void RecordRecentFile(string? path)
    {
        if (_workspaceRoot is null || string.IsNullOrEmpty(path) || !WorkspaceHelpers.IsInside(path, _workspaceRoot))
        {
            return;
        }

        var relative = WorkspaceHelpers.ToRelative(path, _workspaceRoot);
        if (!_workspaceFiles.Contains(relative, StringComparer.Ordinal))
        {
            _workspaceFiles.Add(relative);
            _workspaceFiles.Sort(StringComparer.OrdinalIgnoreCase);
        }

        _recentFiles.Remove(relative);
        _recentFiles.Insert(0, relative);
        if (_recentFiles.Count > 12)
        {
            _recentFiles.RemoveRange(12, _recentFiles.Count - 12);
        }
    }

    // ------------------------------------------------------------------ prompt testo

    private Task<string?> PromptAsync(string title, string description, string initialValue, string placeholder)
    {
        PromptTitleText.Text = title;
        PromptDescriptionText.Text = description;
        PromptInput.PlaceholderText = placeholder;
        PromptInput.Text = initialValue;
        PromptOverlay.IsVisible = true;

        var tcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _promptTcs = tcs;

        Dispatcher.UIThread.Post(() =>
        {
            PromptInput.Focus();
            PromptInput.SelectAll();
        }, DispatcherPriority.Background);

        return tcs.Task;
    }

    private void CompletePrompt(string? result)
    {
        var tcs = _promptTcs;
        _promptTcs = null;
        PromptOverlay.IsVisible = false;
        tcs?.TrySetResult(result);
    }

    private void PromptInput_TextChanged(object? sender, TextChangedEventArgs e)
    {
        // Il prompt viene confermato con Invio (gestito in OnPreviewKeyDown).
    }

    private void PromptInput_KeyDown(object? sender, KeyEventArgs e)
    {
        // Gestito in OnPreviewKeyDown per funzionare con qualsiasi focus.
    }

    private void PromptOkButton_Click(object? sender, RoutedEventArgs e) => CompletePrompt(PromptInput.Text ?? string.Empty);

    private void PromptCancelButton_Click(object? sender, RoutedEventArgs e) => CompletePrompt(null);

    private void PromptOverlay_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ReferenceEquals(e.Source, PromptOverlay))
        {
            CompletePrompt(null);
        }
    }

    // ------------------------------------------------------------------ conferma chiusura

    private enum CloseDecision
    {
        Cancel,
        Save,
        Discard,
    }

    private Task<CloseDecision> ConfirmCloseAsync(DocumentTab document)
    {
        return ShowCloseConfirmAsync(
            "Modifiche non salvate",
            $"\"{document.Title}\" contiene modifiche non salvate. Vuoi salvarle prima di chiudere?",
            "Non salvare",
            "Salva",
            CloseSaveButton);
    }

    private Task<CloseDecision> ShowCloseConfirmAsync(
        string title,
        string message,
        string discardLabel,
        string saveLabel,
        Control focusTarget)
    {
        CloseConfirmTitleText.Text = title;
        CloseConfirmText.Text = message;
        CloseDiscardButton.Content = discardLabel;
        CloseSaveButton.Content = saveLabel;
        CloseConfirmOverlay.IsVisible = true;

        var tcs = new TaskCompletionSource<CloseDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
        _closeTcs = tcs;

        Dispatcher.UIThread.Post(() => focusTarget.Focus(), DispatcherPriority.Background);
        return tcs.Task;
    }

    private void CompleteCloseConfirm(CloseDecision decision)
    {
        var tcs = _closeTcs;
        _closeTcs = null;
        CloseConfirmOverlay.IsVisible = false;
        tcs?.TrySetResult(decision);
    }

    private void CloseCancelButton_Click(object? sender, RoutedEventArgs e) => CompleteCloseConfirm(CloseDecision.Cancel);

    private void CloseDiscardButton_Click(object? sender, RoutedEventArgs e) => CompleteCloseConfirm(CloseDecision.Discard);

    private void CloseSaveButton_Click(object? sender, RoutedEventArgs e) => CompleteCloseConfirm(CloseDecision.Save);
}
