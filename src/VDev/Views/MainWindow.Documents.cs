using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit.Document;
using AvaloniaEdit.TextMate;
using TextMateSharp.Grammars;
using VDev.Core;
using VDev.Models;
using VDev.Services;

namespace VDev.Views;

public partial class MainWindow
{
    private const int MaxEditableFileBytes = 8 * 1024 * 1024;

    private DocumentTab? _activeDocument;
    private TextMate.Installation? _textMateInstallation;
    private RegistryOptions? _textMateRegistry;
    private int _untitledCounter;

    private void SetupEditor()
    {
        _textMateRegistry = new RegistryOptions(ThemeName.DarkPlus);
        _textMateInstallation = Editor.InstallTextMate(_textMateRegistry);

        Editor.TextArea.Caret.PositionChanged += (_, _) => UpdateCaretStatus();
        Editor.TextArea.TextView.CurrentLineBackground = new SolidColorBrush(Color.Parse("#101B27"));
        Editor.TextArea.TextView.CurrentLineBorder = new Pen(new SolidColorBrush(Color.Parse("#1D2D3F")), 1);
        Editor.TextArea.SelectionBrush = new SolidColorBrush(Color.Parse("#5538BDF8"));
        Editor.TextArea.SelectionBorder = new Pen(new SolidColorBrush(Color.Parse("#9938BDF8")), 1);
        Editor.TextArea.SelectionForeground = null;
        Editor.LineNumbersForeground = new SolidColorBrush(Color.Parse("#45566C"));
        Editor.Options.ConvertTabsToSpaces = true;
        Editor.Options.AcceptsTab = true;
        Editor.Options.EnableHyperlinks = false;
        Editor.Options.EnableEmailHyperlinks = false;
        Editor.Options.AllowScrollBelowDocument = true;
        Editor.Options.ShowBoxForControlCharacters = true;
        Editor.Options.CutCopyWholeLine = true;
        Editor.TextArea.Caret.CaretBrush = new SolidColorBrush(Color.Parse("#5EEAD4"));
    }

    private void ApplyEditorConfiguration()
    {
        var requestedFont = _config.Editor.FontFamily;
        FontFamily fontFamily;
        if (string.IsNullOrWhiteSpace(requestedFont) ||
            requestedFont.Equals("JetBrains Mono", StringComparison.OrdinalIgnoreCase))
        {
            fontFamily = (FontFamily)Application.Current!.FindResource("MonoFont")!;
        }
        else
        {
            fontFamily = new FontFamily(requestedFont);
        }

        Editor.FontFamily = fontFamily;
        Editor.FontSize = _config.Editor.FontSize;
        Editor.WordWrap = _config.Editor.WordWrap;
        Editor.ShowLineNumbers = _config.Editor.ShowLineNumbers;
        Editor.Options.IndentationSize = _config.Editor.TabSize;
        Editor.Options.HighlightCurrentLine = _config.Editor.HighlightCurrentLine;
        Editor.Background = new SolidColorBrush(Color.Parse("#0C121A"));
        Editor.Foreground = new SolidColorBrush(Color.Parse("#DCE6F2"));
        Editor.TextArea.SelectionBrush = new SolidColorBrush(Color.Parse("#5538BDF8"));
        Editor.TextArea.SelectionBorder = new Pen(new SolidColorBrush(Color.Parse("#9938BDF8")), 1);
        Editor.TextArea.TextView.CurrentLineBackground = new SolidColorBrush(Color.Parse("#101B27"));
        Editor.TextArea.TextView.CurrentLineBorder = new Pen(new SolidColorBrush(Color.Parse("#1D2D3F")), 1);
    }

    private void UpdateCaretStatus()
    {
        var caret = Editor.TextArea.Caret;
        CaretText.Text = $"Ln {caret.Line}, Col {caret.Column}";
        if (_activeDocument is not null && ReferenceEquals(Editor.Document, _activeDocument.Document))
        {
            _activeDocument.CaretOffset = Editor.CaretOffset;
            _activeDocument.SelectionLength = Editor.SelectionLength;
        }
    }

    private void UpdateLanguageStatus()
    {
        if (_activeDocument is null)
        {
            LanguageStatusText.Text = "—";
            CaretText.Text = "Ln 1, Col 1";
            return;
        }

        LanguageStatusText.Text = _activeDocument.Language.DisplayName;
        CaretText.Text = $"Ln {Editor.TextArea.Caret.Line}, Col {Editor.TextArea.Caret.Column}";
    }

    // ------------------------------------------------------------------ apertura

    public async Task<bool> OpenFileAsync(string path, int line = 0, int column = 0)
    {
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception ex)
        {
            ShowToast($"Percorso non valido: {ex.Message}", ToastKind.Error);
            return false;
        }

        var existing = Documents.FirstOrDefault(d => !d.IsUntitled && PathsEqual(d.FilePath, fullPath));
        if (existing is not null)
        {
            SelectDocument(existing);
            if (line > 0)
            {
                GoToLine(line, column);
            }

            return true;
        }

        if (!File.Exists(fullPath))
        {
            ShowToast($"File non trovato: {fullPath}", ToastKind.Error);
            return false;
        }

        try
        {
            var info = new FileInfo(fullPath);
            if (info.Length > MaxEditableFileBytes)
            {
                ShowToast($"File troppo grande ({info.Length / 1024 / 1024} MB): limite {MaxEditableFileBytes / 1024 / 1024} MB", ToastKind.Warning);
                return false;
            }

            var bytes = await File.ReadAllBytesAsync(fullPath);
            if (IsProbablyBinary(bytes))
            {
                ShowToast($"File binario: {Path.GetFileName(fullPath)} non può essere aperto nell'editor", ToastKind.Warning);
                return false;
            }

            var text = DecodeText(bytes);
            var document = new TextDocument(text);
            var tab = new DocumentTab(fullPath, LanguageRegistry.GetByPath(fullPath), document);
            AttachDocument(tab);
            SelectDocument(tab);
            RecordRecentFile(fullPath);
            if (line > 0)
            {
                GoToLine(line, column);
            }

            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write($"Impossibile aprire {fullPath}", ex);
            ShowToast($"Impossibile aprire il file: {ex.Message}", ToastKind.Error);
            return false;
        }
    }

    private static bool IsProbablyBinary(byte[] bytes)
    {
        var length = Math.Min(bytes.Length, 8192);
        for (var i = 0; i < length; i++)
        {
            if (bytes[i] == 0 && !(length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF))))
            {
                return true;
            }
        }

        return false;
    }

    private static string DecodeText(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }

        return Encoding.UTF8.GetString(bytes);
    }

    private void AttachDocument(DocumentTab tab)
    {
        tab.Document.TextChanged += (_, _) => OnDocumentTextChanged(tab);
        Documents.Add(tab);
        TrackDocumentFile(tab);
    }

    private void OnDocumentTextChanged(DocumentTab tab)
    {
        if (_externalReloadTabs.Contains(tab))
        {
            return;
        }

        if (!tab.IsDirty)
        {
            tab.IsDirty = true;
            if (ReferenceEquals(tab, _activeDocument))
            {
                UpdateWindowTitle();
            }
        }
    }

    public void NewUntitledDocument()
    {
        _untitledCounter++;
        var tab = new DocumentTab(null, LanguageRegistry.PlainText, new TextDocument(""), $"Senza titolo-{_untitledCounter}");
        AttachDocument(tab);
        SelectDocument(tab);
        RefreshChrome();
        Dispatcher.UIThread.Post(() => Editor.Focus(), DispatcherPriority.Background);
    }

    // ------------------------------------------------------------------ selezione

    private void SelectDocument(DocumentTab? document)
    {
        if (ReferenceEquals(_activeDocument, document))
        {
            return;
        }

        if (_activeDocument is not null)
        {
            _activeDocument.CaretOffset = Editor.CaretOffset;
            _activeDocument.SelectionLength = Editor.SelectionLength;
            _activeDocument.VerticalOffset = Editor.VerticalOffset;
            _activeDocument.HorizontalOffset = Editor.HorizontalOffset;
            _activeDocument.IsActive = false;
        }

        _activeDocument = document;

        if (document is null)
        {
            Editor.Document = new TextDocument();
            RefreshChrome();
            UpdateLanguageStatus();
            SyncExplorerSelection();
            return;
        }

        document.IsActive = true;
        Editor.Document = document.Document;
        ApplyGrammar(document);

        var offset = Math.Clamp(document.CaretOffset, 0, document.Document.TextLength);
        Editor.CaretOffset = offset;
        if (document.SelectionLength > 0)
        {
            Editor.SelectionStart = offset;
            Editor.SelectionLength = Math.Min(document.SelectionLength, document.Document.TextLength - offset);
        }

        var vertical = document.VerticalOffset;
        var horizontal = document.HorizontalOffset;
        Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(_activeDocument, document))
            {
                return;
            }

            if (vertical > 0)
            {
                Editor.ScrollToVerticalOffset(vertical);
            }

            if (horizontal > 0)
            {
                Editor.ScrollToHorizontalOffset(horizontal);
            }
        }, DispatcherPriority.Background);

        RefreshChrome();
        UpdateLanguageStatus();
        SyncExplorerSelection();
    }

    private void ApplyGrammar(DocumentTab document)
    {
        if (_textMateInstallation is null || _textMateRegistry is null)
        {
            return;
        }

        var textMateId = document.Language.Id switch
        {
            "plaintext" or "toml" or "cmake" => "",
            _ => document.Language.Id,
        };

        try
        {
            string? scope = null;
            if (!string.IsNullOrEmpty(textMateId))
            {
                scope = _textMateRegistry.GetScopeByLanguageId(textMateId);
            }

            if (!string.IsNullOrEmpty(scope) && _textMateRegistry.GetGrammar(scope) is not null)
            {
                _textMateInstallation.SetGrammar(scope);
            }
            else
            {
                // Nessuna grammatica: nessuna colorazione sintattica.
                _textMateInstallation.SetGrammar("text.plain");
            }
        }
        catch (Exception ex)
        {
            AppLog.Write($"Grammatica non disponibile per {document.Language.Id}: {ex.Message}");
        }
    }

    private void GoToLine(int line, int column)
    {
        if (_activeDocument is null)
        {
            return;
        }

        try
        {
            var document = _activeDocument.Document;
            var targetLine = Math.Clamp(line, 1, Math.Max(1, document.LineCount));
            var lineObject = document.GetLineByNumber(targetLine);
            var targetColumn = Math.Clamp(column <= 0 ? 1 : column, 1, lineObject.Length + 1);
            Editor.CaretOffset = lineObject.Offset + targetColumn - 1;
            Editor.ScrollTo(targetLine, targetColumn);
            Editor.Focus();
        }
        catch (Exception ex)
        {
            AppLog.Write("GoToLine fallito", ex);
        }
    }

    // ------------------------------------------------------------------ salvataggio

    private async Task<bool> SaveActiveAsync() =>
        _activeDocument is not null && await SaveDocumentAsync(_activeDocument, saveAs: false);

    private async Task<bool> SaveActiveAsAsync() =>
        _activeDocument is not null && await SaveDocumentAsync(_activeDocument, saveAs: true);

    private async Task<bool> SaveDocumentAsync(DocumentTab document, bool saveAs, bool showFeedback = true)
    {
        var targetPath = document.FilePath;

        if (saveAs || document.IsUntitled || string.IsNullOrEmpty(targetPath))
        {
            try
            {
                IStorageFolder? startFolder = null;
                if (_workspaceRoot is not null && Directory.Exists(_workspaceRoot))
                {
                    startFolder = await StorageProvider.TryGetFolderFromPathAsync(_workspaceRoot);
                }

                var suggestedName = document.IsUntitled
                    ? document.Title
                    : Path.GetFileName(document.FilePath);
                var extension = Path.GetExtension(suggestedName);

                var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Salva con nome",
                    SuggestedFileName = suggestedName,
                    SuggestedStartLocation = startFolder,
                    DefaultExtension = string.IsNullOrEmpty(extension) ? null : extension.TrimStart('.'),
                    ShowOverwritePrompt = true,
                    FileTypeChoices =
                    [
                        new FilePickerFileType("Tutti i file") { Patterns = ["*"] },
                    ],
                });

                var pickedPath = file?.TryGetLocalPath();
                if (string.IsNullOrEmpty(pickedPath))
                {
                    return false;
                }

                targetPath = pickedPath;
                if (string.IsNullOrEmpty(Path.GetExtension(targetPath)) && !string.IsNullOrEmpty(extension))
                {
                    targetPath += extension;
                }
            }
            catch (Exception ex)
            {
                AppLog.Write("SaveFilePicker fallito", ex);
                ShowToast($"Impossibile aprire il dialogo di salvataggio: {ex.Message}", ToastKind.Error);
                return false;
            }
        }

        try
        {
            var directory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllTextAsync(targetPath, document.Document.Text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var pathChanged = !PathsEqual(targetPath, document.FilePath);
            if (pathChanged)
            {
                var fullPath = Path.GetFullPath(targetPath);
                document.SetFile(fullPath, LanguageRegistry.GetByPath(fullPath));
                TrackDocumentFile(document);
                if (ReferenceEquals(document, _activeDocument))
                {
                    ApplyGrammar(document);
                }

                targetPath = fullPath;
            }
            else if (_documentWatches.TryGetValue(document, out var documentWatch))
            {
                // Il salvataggio è nostro: azzera lo stato del watcher così la prossima
                // modifica esterna viene sempre rilevata, anche se torna allo stesso testo.
                documentWatch.LastDiskHash = null;
                documentWatch.MissingNotified = false;
                documentWatch.LastIssue = null;
            }

            document.IsDirty = false;
            RecordRecentFile(targetPath);
            RefreshChrome();
            UpdateLanguageStatus();

            var isConfigFile = PathsEqual(targetPath, _configService.ConfigPath) ||
                               (_workspaceRoot is not null && PathsEqual(targetPath, Path.Combine(_workspaceRoot, ConfigService.WorkspaceConfigFileName)));

            await NotifyFileSavedAsync(targetPath);

            if (isConfigFile)
            {
                await ReloadConfigurationAsync(showToast: false);
                ShowToast("Configurazione salvata e applicata", ToastKind.Success);
            }
            else if (showFeedback)
            {
                var display = _workspaceRoot is not null
                    ? WorkspaceHelpers.ToRelative(targetPath, _workspaceRoot)
                    : Path.GetFileName(targetPath);
                ShowToast($"Salvato · {display}", ToastKind.Success);
            }

            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write($"Salvataggio fallito per {targetPath}", ex);
            ShowToast($"Salvataggio non riuscito: {ex.Message}", ToastKind.Error);
            return false;
        }
    }

    // ------------------------------------------------------------------ chiusura schede

    private async Task<bool> CloseDocumentAsync(DocumentTab document)
    {
        if (document.IsDirty)
        {
            var decision = await ConfirmCloseAsync(document);
            if (decision == CloseDecision.Cancel)
            {
                return false;
            }

            if (decision == CloseDecision.Save && !await SaveDocumentAsync(document, saveAs: false))
            {
                return false;
            }

            document.IsDirty = false;
        }

        var index = Documents.IndexOf(document);
        if (index < 0)
        {
            return true;
        }

        var wasActive = ReferenceEquals(document, _activeDocument);
        Documents.Remove(document);
        DisposeDocumentWatcher(document);

        if (wasActive)
        {
            _activeDocument = null;
            var next = Documents.Count == 0 ? null : Documents[Math.Min(index, Documents.Count - 1)];
            SelectDocument(next);
        }

        RefreshChrome();
        return true;
    }

    /// <summary>Chiamato da App/close all: chiude senza prompt (usato solo dopo conferma).</summary>
    private async Task<bool> TryCloseAllForWorkspaceChangeAsync()
    {
        foreach (var document in Documents.ToList())
        {
            if (!document.IsDirty)
            {
                continue;
            }

            var decision = await ConfirmCloseAsync(document);
            if (decision == CloseDecision.Cancel)
            {
                return false;
            }

            if (decision == CloseDecision.Save && !await SaveDocumentAsync(document, saveAs: false, showFeedback: false))
            {
                return false;
            }

            document.IsDirty = false;
        }

        return true;
    }

    // ------------------------------------------------------------------ eventi UI schede

    private void Tab_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border { DataContext: DocumentTab document })
        {
            return;
        }

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed == false &&
            e.GetCurrentPoint(this).Properties.IsMiddleButtonPressed == false)
        {
            return;
        }

        // I click sul pulsante di chiusura non devono attivare la scheda.
        if (e.Source is Visual visual && visual.FindAncestorOfType<Button>(includeSelf: true) is not null)
        {
            return;
        }

        if (e.GetCurrentPoint(this).Properties.IsMiddleButtonPressed)
        {
            _ = CloseDocumentAsync(document);
            e.Handled = true;
            return;
        }

        SelectDocument(document);
        Dispatcher.UIThread.Post(() => Editor.Focus(), DispatcherPriority.Background);
    }

    private void TabClose_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: DocumentTab document })
        {
            _ = CloseDocumentAsync(document);
        }

        e.Handled = true;
    }

    // ------------------------------------------------------------------ helper

    private static bool PathsEqual(string? a, string? b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
        {
            return false;
        }

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), comparison);
    }

    private async Task<OpenFileResult> PickFilesAsync()
    {
        try
        {
            IStorageFolder? startFolder = null;
            if (_workspaceRoot is not null && Directory.Exists(_workspaceRoot))
            {
                startFolder = await StorageProvider.TryGetFolderFromPathAsync(_workspaceRoot);
            }

            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Apri file",
                AllowMultiple = true,
                SuggestedStartLocation = startFolder,
                FileTypeFilter =
                [
                    new FilePickerFileType("File di codice e testo")
                    {
                        Patterns = ["*.c", "*.h", "*.cs", "*.csx", "*.js", "*.mjs", "*.cjs", "*.jsx", "*.ts", "*.tsx", "*.py", "*.json", "*.md", "*.txt", "*.html", "*.css", "*.xml", "*.yml", "*.yaml", "*.sh", "*.toml", "*.sql"],
                    },
                    new FilePickerFileType("Tutti i file") { Patterns = ["*"] },
                ],
            });

            foreach (var file in files)
            {
                var path = file.TryGetLocalPath();
                if (!string.IsNullOrEmpty(path))
                {
                    await OpenFileAsync(path);
                }
            }

            return new OpenFileResult(files.Count > 0, null);
        }
        catch (Exception ex)
        {
            AppLog.Write("OpenFilePicker fallito", ex);
            ShowToast($"Impossibile aprire il selettore file: {ex.Message}", ToastKind.Error);
            return new OpenFileResult(false, ex.Message);
        }
    }

    private readonly record struct OpenFileResult(bool Opened, string? Error);
}
