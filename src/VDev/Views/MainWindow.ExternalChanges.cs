using System.Security.Cryptography;
using Avalonia.Threading;
using VDev.Core;
using VDev.Models;
using VDev.Services;

namespace VDev.Views;

/// <summary>
/// Tiene le schede aperte sincronizzate con i file su disco, così le modifiche fatte
/// dall'agente OpenCode (o da altri programmi) compaiono subito nell'editor.
/// </summary>
public partial class MainWindow
{
    private sealed class DocumentFileWatch
    {
        public DocumentFileWatch(DocumentTab document, string path)
        {
            Document = document;
            Path = path;
        }

        public DocumentTab Document { get; }
        public string Path { get; }
        public FileSystemWatcher? Watcher { get; set; }
        public DispatcherTimer? Debounce { get; set; }
        public string? LastDiskHash { get; set; }
        public string? LastIssue { get; set; }
        public bool MissingNotified { get; set; }
        public bool CheckRunning { get; set; }
        public bool CheckAgain { get; set; }
        public bool CheckAgainManual { get; set; }
        public bool CheckAgainForce { get; set; }
    }

    private sealed record DiskReadResult(byte[]? Bytes, bool Missing, bool TooLarge, string? Error);

    private readonly Dictionary<DocumentTab, DocumentFileWatch> _documentWatches = [];
    private readonly HashSet<DocumentTab> _externalReloadTabs = [];

    // ------------------------------------------------------------------ watcher per scheda

    private void TrackDocumentFile(DocumentTab document)
    {
        DisposeDocumentWatcher(document);

        if (document.IsUntitled)
        {
            return;
        }

        string path;
        try
        {
            path = Path.GetFullPath(document.FilePath);
        }
        catch
        {
            return;
        }

        var watch = new DocumentFileWatch(document, path);
        _documentWatches[document] = watch;

        var directory = Path.GetDirectoryName(path);
        var fileName = Path.GetFileName(path);
        if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(fileName) || !Directory.Exists(directory))
        {
            return;
        }

        watch.Debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        watch.Debounce.Tick += (_, _) =>
        {
            watch.Debounce?.Stop();
            _ = CheckDocumentFromDiskAsync(watch, manual: false, forceReload: false);
        };

        try
        {
            // Nessun filtro: così intercettiamo anche i rename atomici (temp -> file)
            // e i rename del file fuori dalla cartella; il controllo del nome è nell'handler.
            var watcher = new FileSystemWatcher(directory)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime,
            };

            void OnFileSystemEvent(object? sender, FileSystemEventArgs e)
            {
                if (!MatchesWatchedFile(e))
                {
                    return;
                }

                Dispatcher.UIThread.Post(() => QueueDocumentCheck(watch));
            }

            watcher.Created += OnFileSystemEvent;
            watcher.Changed += OnFileSystemEvent;
            watcher.Deleted += OnFileSystemEvent;
            watcher.Renamed += (sender, e) => OnFileSystemEvent(sender, e);
            watcher.Error += (_, args) =>
            {
                var message = args.GetException()?.Message ?? "errore sconosciuto";
                Dispatcher.UIThread.Post(() =>
                {
                    AppLog.Write($"Watcher file in errore per {path}: {message}");
                    QueueDocumentCheck(watch);
                });
            };

            watcher.EnableRaisingEvents = true;
            watch.Watcher = watcher;

            bool MatchesWatchedFile(FileSystemEventArgs e)
            {
                if (PathsEqual(e.FullPath, path))
                {
                    return true;
                }

                return e is RenamedEventArgs renamed &&
                       !string.IsNullOrEmpty(renamed.OldName) &&
                       string.Equals(Path.GetFileName(renamed.OldName), fileName, StringComparison.Ordinal);
            }
        }
        catch (Exception ex)
        {
            AppLog.Write($"FileSystemWatcher non disponibile per {path}: {ex.Message}");
        }
    }

    private void DisposeDocumentWatcher(DocumentTab document)
    {
        if (!_documentWatches.Remove(document, out var watch))
        {
            return;
        }

        watch.Debounce?.Stop();
        watch.Debounce = null;

        if (watch.Watcher is not null)
        {
            try
            {
                watch.Watcher.EnableRaisingEvents = false;
                watch.Watcher.Dispose();
            }
            catch
            {
                // ignorato
            }

            watch.Watcher = null;
        }
    }

    private void DisposeAllDocumentWatchers()
    {
        foreach (var document in _documentWatches.Keys.ToList())
        {
            DisposeDocumentWatcher(document);
        }

        _documentWatches.Clear();
        _externalReloadTabs.Clear();
    }

    private DocumentFileWatch? EnsureDocumentWatch(DocumentTab document)
    {
        if (document.IsUntitled)
        {
            return null;
        }

        string path;
        try
        {
            path = Path.GetFullPath(document.FilePath);
        }
        catch
        {
            return null;
        }

        if (!_documentWatches.TryGetValue(document, out var watch) || !PathsEqual(watch.Path, path))
        {
            TrackDocumentFile(document);
            _documentWatches.TryGetValue(document, out watch);
        }

        return watch;
    }

    private bool IsCurrentDocumentWatch(DocumentFileWatch watch) =>
        !watch.Document.IsUntitled &&
        _documentWatches.TryGetValue(watch.Document, out var current) &&
        ReferenceEquals(current, watch) &&
        Documents.Contains(watch.Document);

    private void QueueDocumentCheck(DocumentFileWatch watch)
    {
        if (!IsCurrentDocumentWatch(watch) || watch.Debounce is null)
        {
            return;
        }

        watch.Debounce.Stop();
        watch.Debounce.Start();
    }

    // ------------------------------------------------------------------ controllo disco

    private async Task CheckDocumentFromDiskAsync(DocumentFileWatch watch, bool manual, bool forceReload)
    {
        if (!IsCurrentDocumentWatch(watch))
        {
            return;
        }

        if (watch.CheckRunning)
        {
            watch.CheckAgain = true;
            watch.CheckAgainManual |= manual;
            watch.CheckAgainForce |= forceReload;
            return;
        }

        watch.CheckRunning = true;
        try
        {
            await CheckDocumentFromDiskCoreAsync(watch, manual, forceReload);
        }
        catch (Exception ex)
        {
            AppLog.Write($"Controllo modifiche fallito per {watch.Path}", ex);
            if (manual)
            {
                ShowToast($"Impossibile ricaricare {watch.Document.Title}: {ex.Message}", ToastKind.Error);
            }
        }
        finally
        {
            watch.CheckRunning = false;
            if (IsCurrentDocumentWatch(watch) && watch.CheckAgain)
            {
                var nextManual = watch.CheckAgainManual;
                var nextForce = watch.CheckAgainForce;
                watch.CheckAgain = false;
                watch.CheckAgainManual = false;
                watch.CheckAgainForce = false;
                _ = CheckDocumentFromDiskAsync(watch, nextManual, nextForce);
            }
        }
    }

    private async Task CheckDocumentFromDiskCoreAsync(DocumentFileWatch watch, bool manual, bool forceReload)
    {
        var document = watch.Document;
        var result = await ReadFileFromDiskAsync(watch.Path);
        if (!IsCurrentDocumentWatch(watch))
        {
            return;
        }

        if (result.Missing)
        {
            HandleMissingFile(watch, manual);
            return;
        }

        if (result.TooLarge)
        {
            ReportWatchIssue(
                watch,
                "too-large",
                $"File troppo grande su disco ({MaxEditableFileBytes / 1024 / 1024} MB): {document.Title} non è stato ricaricato",
                manual);
            return;
        }

        if (result.Error is not null || result.Bytes is null)
        {
            if (manual)
            {
                ShowToast($"Impossibile ricaricare {document.Title}: {result.Error ?? "lettura fallita"}", ToastKind.Error);
            }

            AppLog.Write($"Lettura da disco non riuscita per {watch.Path}: {result.Error}");
            return;
        }

        var bytes = result.Bytes;
        if (IsProbablyBinary(bytes))
        {
            ReportWatchIssue(
                watch,
                "binary",
                $"File binario su disco: {document.Title} non è stato ricaricato",
                manual);
            return;
        }

        watch.LastIssue = null;
        watch.MissingNotified = false;

        var text = DecodeText(bytes);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));

        if (!manual && !forceReload && hash == watch.LastDiskHash)
        {
            return;
        }

        if (manual && hash == watch.LastDiskHash && text == document.Document.Text)
        {
            ShowToast($"{document.Title} è già aggiornato", ToastKind.Info);
            return;
        }

        watch.LastDiskHash = hash;

        if (text == document.Document.Text)
        {
            if (manual)
            {
                ShowToast($"{document.Title} è già aggiornato", ToastKind.Info);
            }

            return;
        }

        if (document.IsDirty && !forceReload)
        {
            AppLog.Write($"File modificato esternamente con modifiche locali non salvate: {watch.Path}");
            ShowToast($"\"{document.Title}\" modificato su disco · salva o ricarica (Ctrl+Shift+R)", ToastKind.Warning);
            return;
        }

        ApplyExternalText(document, text);

        AppLog.Write($"File aggiornato da disco: {watch.Path}");
        ShowToast($"Aggiornato da disco · {document.Title}", ToastKind.Success);

        if (IsConfigDocumentPath(watch.Path))
        {
            _ = ReloadConfigurationAsync(showToast: false);
        }
    }

    private void HandleMissingFile(DocumentFileWatch watch, bool manual)
    {
        watch.LastDiskHash = null;
        watch.LastIssue = null;

        if (manual)
        {
            ShowToast($"File non trovato su disco: {watch.Document.Title}", ToastKind.Error);
            return;
        }

        if (watch.MissingNotified)
        {
            return;
        }

        watch.MissingNotified = true;
        AppLog.Write($"File eliminato da disco: {watch.Path}");
        ShowToast($"File eliminato da disco · {watch.Document.Title} (contenuto mantenuto)", ToastKind.Warning);
    }

    private void ReportWatchIssue(DocumentFileWatch watch, string code, string message, bool manual)
    {
        if (manual)
        {
            ShowToast(message, ToastKind.Warning);
            return;
        }

        if (watch.LastIssue == code)
        {
            return;
        }

        watch.LastIssue = code;
        AppLog.Write($"File non ricaricato ({code}): {watch.Path}");
        ShowToast(message, ToastKind.Warning);
    }

    private static async Task<DiskReadResult> ReadFileFromDiskAsync(string path)
    {
        const int attempts = 3;

        for (var attempt = 0; attempt < attempts; attempt++)
        {
            try
            {
                var before = new FileInfo(path);
                if (!before.Exists)
                {
                    if (attempt < attempts - 1)
                    {
                        await Task.Delay(90);
                        continue;
                    }

                    return new DiskReadResult(null, Missing: true, TooLarge: false, Error: null);
                }

                if (before.Length > MaxEditableFileBytes)
                {
                    return new DiskReadResult(null, Missing: false, TooLarge: true, Error: null);
                }

                byte[] bytes;
                await using (var stream = new FileStream(
                                 path,
                                 FileMode.Open,
                                 FileAccess.Read,
                                 FileShare.ReadWrite | FileShare.Delete,
                                 65536,
                                 FileOptions.Asynchronous))
                {
                    using var buffer = new MemoryStream((int)Math.Min(before.Length, MaxEditableFileBytes));
                    await stream.CopyToAsync(buffer);
                    bytes = buffer.ToArray();
                }

                var after = new FileInfo(path);
                if (!after.Exists)
                {
                    if (attempt < attempts - 1)
                    {
                        await Task.Delay(90);
                        continue;
                    }

                    return new DiskReadResult(null, Missing: true, TooLarge: false, Error: null);
                }

                if (after.Length != bytes.Length || after.LastWriteTimeUtc != before.LastWriteTimeUtc)
                {
                    if (attempt < attempts - 1)
                    {
                        await Task.Delay(110);
                        continue;
                    }

                    return new DiskReadResult(null, Missing: false, TooLarge: false, Error: "file ancora in scrittura");
                }

                if (bytes.Length > MaxEditableFileBytes)
                {
                    return new DiskReadResult(null, Missing: false, TooLarge: true, Error: null);
                }

                return new DiskReadResult(bytes, Missing: false, TooLarge: false, Error: null);
            }
            catch (FileNotFoundException)
            {
                if (attempt < attempts - 1)
                {
                    await Task.Delay(90);
                    continue;
                }

                return new DiskReadResult(null, Missing: true, TooLarge: false, Error: null);
            }
            catch (DirectoryNotFoundException)
            {
                return new DiskReadResult(null, Missing: true, TooLarge: false, Error: null);
            }
            catch (IOException ex)
            {
                if (attempt < attempts - 1)
                {
                    await Task.Delay(100);
                    continue;
                }

                return new DiskReadResult(null, Missing: false, TooLarge: false, Error: ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                return new DiskReadResult(null, Missing: false, TooLarge: false, Error: ex.Message);
            }
        }

        return new DiskReadResult(null, Missing: false, TooLarge: false, Error: "lettura fallita");
    }

    // ------------------------------------------------------------------ applicazione e ricarica manuale

    private void ApplyExternalText(DocumentTab document, string text)
    {
        var isActive = ReferenceEquals(document, _activeDocument);
        var caretOffset = isActive ? Editor.CaretOffset : document.CaretOffset;
        var selectionLength = isActive ? Editor.SelectionLength : document.SelectionLength;
        var verticalOffset = isActive ? Editor.VerticalOffset : document.VerticalOffset;
        var horizontalOffset = isActive ? Editor.HorizontalOffset : document.HorizontalOffset;

        _externalReloadTabs.Add(document);
        try
        {
            document.Document.BeginUpdate();
            try
            {
                document.Document.Text = text;
            }
            finally
            {
                document.Document.EndUpdate();
            }

            try
            {
                document.Document.UndoStack.ClearAll();
            }
            catch
            {
                // lo stack undo potrebbe non essere disponibile in alcuni contesti
            }
        }
        finally
        {
            _externalReloadTabs.Remove(document);
        }

        var newOffset = Math.Clamp(caretOffset, 0, document.Document.TextLength);
        var newSelection = Math.Clamp(selectionLength, 0, document.Document.TextLength - newOffset);

        if (isActive)
        {
            Editor.CaretOffset = newOffset;
            if (newSelection > 0)
            {
                Editor.SelectionStart = newOffset;
                Editor.SelectionLength = newSelection;
            }

            Dispatcher.UIThread.Post(() =>
            {
                if (!ReferenceEquals(_activeDocument, document))
                {
                    return;
                }

                if (verticalOffset > 0)
                {
                    Editor.ScrollToVerticalOffset(verticalOffset);
                }

                if (horizontalOffset > 0)
                {
                    Editor.ScrollToHorizontalOffset(horizontalOffset);
                }
            }, DispatcherPriority.Background);
        }
        else
        {
            document.CaretOffset = newOffset;
            document.SelectionLength = newSelection;
        }

        document.IsDirty = false;
        RefreshChrome();
        UpdateLanguageStatus();
    }

    private bool IsConfigDocumentPath(string path)
    {
        if (PathsEqual(path, _configService.ConfigPath))
        {
            return true;
        }

        return _workspaceRoot is not null &&
               PathsEqual(path, Path.Combine(_workspaceRoot, ConfigService.WorkspaceConfigFileName));
    }

    private async Task ReloadActiveDocumentFromDiskAsync()
    {
        var document = _activeDocument;
        if (document is null)
        {
            return;
        }

        if (document.IsUntitled || string.IsNullOrEmpty(document.FilePath))
        {
            ShowToast("Salva il file prima di ricaricarlo da disco", ToastKind.Info);
            return;
        }

        var watch = EnsureDocumentWatch(document);
        if (watch is null)
        {
            ShowToast($"Percorso non valido: {document.FilePath}", ToastKind.Error);
            return;
        }

        if (document.IsDirty)
        {
            var decision = await ConfirmExternalReloadAsync(document);
            if (decision == CloseDecision.Cancel)
            {
                return;
            }

            if (decision == CloseDecision.Save)
            {
                await SaveDocumentAsync(document, saveAs: false);
                return;
            }

            await CheckDocumentFromDiskAsync(watch, manual: true, forceReload: true);
            return;
        }

        await CheckDocumentFromDiskAsync(watch, manual: true, forceReload: false);
    }

    private Task<CloseDecision> ConfirmExternalReloadAsync(DocumentTab document)
    {
        return ShowCloseConfirmAsync(
            "File modificato esternamente",
            $"\"{document.Title}\" è cambiato su disco mentre hai modifiche non salvate. Vuoi ricaricare la versione su disco o salvare quella locale?",
            "Ricarica da disco",
            "Salva locale",
            CloseCancelButton);
    }
}
