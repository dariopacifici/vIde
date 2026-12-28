using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using VDev.Core;
using VDev.Models;
using VDev.Services;

namespace VDev.Views;

public partial class MainWindow
{
    private readonly List<FileNode> _rootNodes = [];
    private List<string> _workspaceFiles = [];
    private CancellationTokenSource? _indexCts;
    private FileSystemWatcher? _workspaceWatcher;
    private DispatcherTimer? _watcherTimer;
    private bool _treeBusy;

    private void SetupExplorer()
    {
        UpdateExplorerEmptyState();
    }

    private void UpdateExplorerEmptyState()
    {
        ExplorerEmpty.IsVisible = _workspaceRoot is null;
        ExplorerList.IsVisible = _workspaceRoot is not null;
        NewFileButton.IsEnabled = _workspaceRoot is not null;
        NewFolderButton.IsEnabled = _workspaceRoot is not null;
        RefreshExplorerButton.IsEnabled = _workspaceRoot is not null;
    }

    // ------------------------------------------------------------------ workspace

    public async Task OpenWorkspaceAsync(string path, string? fileToOpen = null, bool announce = true)
    {
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception ex)
        {
            ShowToast($"Percorso non valido: {ex.Message}", ToastKind.Error);
            return;
        }

        if (!Directory.Exists(fullPath))
        {
            ShowToast($"Cartella non trovata: {fullPath}", ToastKind.Error);
            return;
        }

        _workspaceRoot = fullPath;
        _state.LastWorkspace = fullPath;
        _workspaceFiles = [];
        _recentFiles.Clear();

        var name = Path.GetFileName(fullPath.TrimEnd(Path.DirectorySeparatorChar));
        if (string.IsNullOrEmpty(name))
        {
            name = fullPath;
        }

        WorkspaceNameText.Text = name;
        ExplorerWorkspaceText.Text = name;
        ToolTip.SetTip(WorkspaceButton, fullPath);
        ToolTip.SetTip(ExplorerWorkspaceText, fullPath);

        ReloadTree();

        var branch = WorkspaceHelpers.GetGitBranch(fullPath);
        GitBranchText.Text = branch ?? "—";
        ToolTip.SetTip(GitBranchText, branch is not null ? $"Branch Git: {branch}" : "Nessun repository Git");

        UpdateExplorerEmptyState();
        UpdateBreadcrumb();
        RefreshChrome();

        SetupWorkspaceWatcher(fullPath);
        _ = RefreshIndexAsync();

        if (!string.IsNullOrWhiteSpace(fileToOpen) && File.Exists(fileToOpen))
        {
            await OpenFileAsync(fileToOpen);
        }

        if (_openCodeStarted)
        {
            RestartOpenCode();
        }

        if (announce)
        {
            ShowToast($"Workspace aperto · {name}", ToastKind.Success);
        }

        AppLog.Write($"Workspace aperto: {fullPath}");
    }

    private async Task PickWorkspaceAsync()
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions
            {
                Title = "Apri cartella di lavoro",
                AllowMultiple = false,
            });

            var path = folders.FirstOrDefault()?.TryGetLocalPath();
            if (!string.IsNullOrEmpty(path))
            {
                await OpenWorkspaceAsync(path, announce: true);
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("OpenFolderPicker fallito", ex);
            ShowToast($"Impossibile aprire il selettore cartelle: {ex.Message}", ToastKind.Error);
        }
    }

    // ------------------------------------------------------------------ albero file

    private void ReloadTree()
    {
        if (_workspaceRoot is null)
        {
            _rootNodes.Clear();
            ExplorerItems.Clear();
            return;
        }

        var expanded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in _rootNodes)
        {
            CollectExpandedPaths(node, expanded);
        }

        _rootNodes.Clear();
        _rootNodes.AddRange(LoadDirectoryNodes(_workspaceRoot, 0));

        foreach (var node in _rootNodes)
        {
            RestoreExpandedPaths(node, expanded);
        }

        RebuildExplorerView();
    }

    private static void CollectExpandedPaths(FileNode node, HashSet<string> expanded)
    {
        if (node.IsDirectory && node.IsExpanded)
        {
            expanded.Add(node.FullPath);
            foreach (var child in node.Children)
            {
                CollectExpandedPaths(child, expanded);
            }
        }
    }

    private void RestoreExpandedPaths(FileNode node, HashSet<string> expanded)
    {
        if (!node.IsDirectory || !expanded.Contains(node.FullPath))
        {
            return;
        }

        node.IsExpanded = true;
        EnsureChildrenLoaded(node);
        foreach (var child in node.Children)
        {
            RestoreExpandedPaths(child, expanded);
        }
    }

    private List<FileNode> LoadDirectoryNodes(string directory, int depth)
    {
        var result = new List<FileNode>();
        try
        {
            var excluded = new HashSet<string>(_config.Workspace.Exclude, StringComparer.OrdinalIgnoreCase);

            foreach (var childDirectory in Directory.EnumerateDirectories(directory))
            {
                var info = new DirectoryInfo(childDirectory);
                if (excluded.Contains(info.Name) || info.LinkTarget is not null)
                {
                    continue;
                }

                result.Add(new FileNode(info.Name, info.FullName, isDirectory: true, depth));
                if (result.Count > 2500)
                {
                    break;
                }
            }

            if (result.Count <= 2500)
            {
                foreach (var childFile in Directory.EnumerateFiles(directory))
                {
                    var info = new FileInfo(childFile);
                    result.Add(new FileNode(info.Name, info.FullName, isDirectory: false, depth));
                    if (result.Count > 3000)
                    {
                        break;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or DirectoryNotFoundException)
        {
            AppLog.Write($"Impossibile leggere la cartella {directory}: {ex.Message}");
        }

        return result
            .OrderByDescending(n => n.IsDirectory)
            .ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void EnsureChildrenLoaded(FileNode node)
    {
        if (!node.IsDirectory || node.ChildrenLoaded)
        {
            return;
        }

        node.ChildrenLoaded = true;
        node.Children.AddRange(LoadDirectoryNodes(node.FullPath, node.Depth + 1));
        foreach (var child in node.Children)
        {
            if (child.IsDirectory && child.IsExpanded)
            {
                EnsureChildrenLoaded(child);
            }
        }
    }

    private void RebuildExplorerView()
    {
        _treeBusy = true;
        try
        {
            ExplorerItems.Clear();
            foreach (var node in _rootNodes)
            {
                AppendVisibleNode(node);
            }
        }
        finally
        {
            _treeBusy = false;
        }

        SyncExplorerSelection();
    }

    private void AppendVisibleNode(FileNode node)
    {
        ExplorerItems.Add(node);
        if (!node.IsDirectory || !node.IsExpanded)
        {
            return;
        }

        EnsureChildrenLoaded(node);
        foreach (var child in node.Children)
        {
            AppendVisibleNode(child);
        }
    }

    private void ToggleDirectory(FileNode node)
    {
        if (!node.IsDirectory)
        {
            return;
        }

        var willExpand = !node.IsExpanded;
        if (willExpand)
        {
            EnsureChildrenLoaded(node);
        }

        node.IsExpanded = willExpand;
        RebuildExplorerView();
    }

    private void ExplorerList_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_treeBusy || e.InitialPressMouseButton != MouseButton.Left)
        {
            return;
        }

        if (e.Source is not Visual visual)
        {
            return;
        }

        var container = visual.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        if (container?.DataContext is not FileNode node)
        {
            return;
        }

        if (node.IsDirectory)
        {
            ToggleDirectory(node);
        }
        else
        {
            _ = OpenFileAsync(node.FullPath);
        }
    }

    private void ExplorerList_KeyDown(object? sender, KeyEventArgs e)
    {
        if (ExplorerList.SelectedItem is not FileNode node)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            if (node.IsDirectory)
            {
                ToggleDirectory(node);
            }
            else
            {
                _ = OpenFileAsync(node.FullPath);
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Right && node.IsDirectory && !node.IsExpanded)
        {
            ToggleDirectory(node);
            e.Handled = true;
        }
        else if (e.Key == Key.Left && node.IsDirectory && node.IsExpanded)
        {
            ToggleDirectory(node);
            e.Handled = true;
        }
    }

    private void SyncExplorerSelection()
    {
        if (_workspaceRoot is null)
        {
            return;
        }

        var path = _activeDocument?.IsUntitled == false ? _activeDocument.FilePath : null;
        FileNode? match = null;
        if (path is not null)
        {
            match = ExplorerItems.FirstOrDefault(n => PathsEqual(n.FullPath, path));
        }

        if (!ReferenceEquals(ExplorerList.SelectedItem, match))
        {
            ExplorerList.SelectedItem = match;
        }

        if (match is not null)
        {
            ExplorerList.ScrollIntoView(match);
        }
    }

    // ------------------------------------------------------------------ creazione file / cartelle

    private string GetExplorerTargetDirectory()
    {
        if (_workspaceRoot is null)
        {
            return Environment.CurrentDirectory;
        }

        if (ExplorerList.SelectedItem is FileNode node)
        {
            if (node.IsDirectory)
            {
                return node.FullPath;
            }

            return Path.GetDirectoryName(node.FullPath) ?? _workspaceRoot;
        }

        return _workspaceRoot;
    }

    private async Task CreateFileInteractiveAsync()
    {
        if (_workspaceRoot is null)
        {
            await PickWorkspaceAsync();
            if (_workspaceRoot is null)
            {
                return;
            }
        }

        var baseDirectory = GetExplorerTargetDirectory();
        var baseRelative = WorkspaceHelpers.ToRelative(baseDirectory, _workspaceRoot);
        var description = baseRelative == "." || string.IsNullOrEmpty(baseRelative)
            ? "Inserisci il nome del file (sono ammessi sottopercorsi, es. src/main.py)."
            : $"Il file verrà creato in {baseRelative}/ (sono ammessi sottopercorsi).";

        var name = await PromptAsync("Nuovo file", description, "nuovo.txt", "es. src/main.py");
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        name = name.Trim();
        if (Path.IsPathRooted(name))
        {
            ShowToast("Usa un percorso relativo alla cartella selezionata", ToastKind.Warning);
            return;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(Path.Combine(baseDirectory, name));
        }
        catch (Exception ex)
        {
            ShowToast($"Nome non valido: {ex.Message}", ToastKind.Warning);
            return;
        }

        if (!WorkspaceHelpers.IsInside(fullPath, _workspaceRoot))
        {
            ShowToast("Il file deve trovarsi dentro il workspace", ToastKind.Warning);
            return;
        }

        if (Directory.Exists(fullPath))
        {
            ShowToast("Esiste già una cartella con questo nome", ToastKind.Warning);
            return;
        }

        if (File.Exists(fullPath))
        {
            await OpenFileAsync(fullPath);
            return;
        }

        try
        {
            var parent = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            await File.WriteAllTextAsync(fullPath, "", new UTF8Encoding(false));
            await RefreshTreeAndIndexAsync();
            await OpenFileAsync(fullPath);
            ShowToast($"Creato · {WorkspaceHelpers.ToRelative(fullPath, _workspaceRoot)}", ToastKind.Success);
        }
        catch (Exception ex)
        {
            AppLog.Write($"Creazione file fallita: {fullPath}", ex);
            ShowToast($"Impossibile creare il file: {ex.Message}", ToastKind.Error);
        }
    }

    private async Task CreateFolderInteractiveAsync()
    {
        if (_workspaceRoot is null)
        {
            await PickWorkspaceAsync();
            if (_workspaceRoot is null)
            {
                return;
            }
        }

        var baseDirectory = GetExplorerTargetDirectory();
        var baseRelative = WorkspaceHelpers.ToRelative(baseDirectory, _workspaceRoot);
        var description = baseRelative == "." || string.IsNullOrEmpty(baseRelative)
            ? "Inserisci il nome della nuova cartella."
            : $"La cartella verrà creata in {baseRelative}/.";

        var name = await PromptAsync("Nuova cartella", description, "nuova-cartella", "nome cartella");
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        name = name.Trim();
        if (Path.IsPathRooted(name))
        {
            ShowToast("Usa un nome relativo alla cartella selezionata", ToastKind.Warning);
            return;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(Path.Combine(baseDirectory, name));
        }
        catch (Exception ex)
        {
            ShowToast($"Nome non valido: {ex.Message}", ToastKind.Warning);
            return;
        }

        if (!WorkspaceHelpers.IsInside(fullPath, _workspaceRoot))
        {
            ShowToast("La cartella deve trovarsi dentro il workspace", ToastKind.Warning);
            return;
        }

        if (File.Exists(fullPath))
        {
            ShowToast("Esiste già un file con questo nome", ToastKind.Warning);
            return;
        }

        try
        {
            Directory.CreateDirectory(fullPath);
            await RefreshTreeAndIndexAsync();
            ShowToast($"Cartella creata · {WorkspaceHelpers.ToRelative(fullPath, _workspaceRoot)}", ToastKind.Success);
        }
        catch (Exception ex)
        {
            AppLog.Write($"Creazione cartella fallita: {fullPath}", ex);
            ShowToast($"Impossibile creare la cartella: {ex.Message}", ToastKind.Error);
        }
    }

    // ------------------------------------------------------------------ indice e refresh

    private async Task RefreshIndexAsync()
    {
        var root = _workspaceRoot;
        if (root is null)
        {
            _workspaceFiles = [];
            return;
        }

        _indexCts?.Cancel();
        _indexCts?.Dispose();
        var cts = new CancellationTokenSource();
        _indexCts = cts;

        try
        {
            var files = await WorkspaceIndexer.IndexAsync(root, _config.Workspace.Exclude, WorkspaceIndexer.DefaultMaxFiles, cts.Token);
            if (!cts.IsCancellationRequested && root == _workspaceRoot)
            {
                _workspaceFiles = files.ToList();
            }
        }
        catch (OperationCanceledException)
        {
            // indicizzazione superata da una richiesta più recente
        }
        catch (Exception ex)
        {
            AppLog.Write("Indicizzazione workspace fallita", ex);
        }
    }

    private async Task RefreshTreeAndIndexAsync()
    {
        ReloadTree();
        await RefreshIndexAsync();
    }

    private async Task NotifyFileSavedAsync(string path)
    {
        if (_workspaceRoot is null || !WorkspaceHelpers.IsInside(path, _workspaceRoot))
        {
            return;
        }

        var relative = WorkspaceHelpers.ToRelative(path, _workspaceRoot);
        if (_workspaceFiles.Contains(relative, StringComparer.Ordinal))
        {
            return;
        }

        _workspaceFiles.Add(relative);
        _workspaceFiles.Sort(StringComparer.OrdinalIgnoreCase);
        ReloadTree();
        await RefreshIndexAsync();
    }

    private async Task ReloadConfigurationAsync(bool showToast = true)
    {
        var warnings = new List<string>();
        _config = _configService.Load(_workspaceRoot, warnings.Add);
        foreach (var warning in warnings)
        {
            AppLog.Write("Configurazione: " + warning);
        }

        ApplyConfigToUi(applyLayout: false);

        if (_workspaceRoot is not null)
        {
            ReloadTree();
            _ = RefreshIndexAsync();
        }

        if (showToast)
        {
            ShowToast("Configurazione ricaricata", ToastKind.Success);
        }

        await Task.CompletedTask;
    }

    // ------------------------------------------------------------------ watcher

    private void SetupWorkspaceWatcher(string root)
    {
        DisposeWorkspaceWatcher();
        try
        {
            _watcherTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            _watcherTimer.Tick += async (_, _) =>
            {
                _watcherTimer?.Stop();
                if (_workspaceRoot is not null)
                {
                    await RefreshTreeAndIndexAsync();
                }
            };

            _workspaceWatcher = new FileSystemWatcher(root)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,
                EnableRaisingEvents = true,
            };
            _workspaceWatcher.Created += OnWorkspaceFileSystemChanged;
            _workspaceWatcher.Deleted += OnWorkspaceFileSystemChanged;
            _workspaceWatcher.Renamed += OnWorkspaceFileSystemRenamed;
        }
        catch (Exception ex)
        {
            AppLog.Write($"FileSystemWatcher non disponibile per {root}: {ex.Message}");
            _workspaceWatcher = null;
        }
    }

    private void OnWorkspaceFileSystemChanged(object sender, FileSystemEventArgs e) => QueueWatcherRefresh(e.FullPath);

    private void OnWorkspaceFileSystemRenamed(object sender, RenamedEventArgs e) => QueueWatcherRefresh(e.FullPath);

    private void QueueWatcherRefresh(string changedPath)
    {
        var root = _workspaceRoot;
        if (root is null || _watcherTimer is null)
        {
            return;
        }

        try
        {
            var relative = Path.GetRelativePath(root, changedPath);
            var segments = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (segments.Any(segment => _config.Workspace.Exclude.Contains(segment, StringComparer.OrdinalIgnoreCase)))
            {
                return;
            }
        }
        catch
        {
            // se non riusciamo a valutare il percorso, meglio ignorare l'evento
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (_watcherTimer is null)
            {
                return;
            }

            _watcherTimer.Stop();
            _watcherTimer.Start();
        });
    }

    private void DisposeWorkspaceWatcher()
    {
        if (_workspaceWatcher is not null)
        {
            try
            {
                _workspaceWatcher.EnableRaisingEvents = false;
                _workspaceWatcher.Created -= OnWorkspaceFileSystemChanged;
                _workspaceWatcher.Deleted -= OnWorkspaceFileSystemChanged;
                _workspaceWatcher.Renamed -= OnWorkspaceFileSystemRenamed;
                _workspaceWatcher.Dispose();
            }
            catch
            {
                // ignorato
            }

            _workspaceWatcher = null;
        }

        if (_watcherTimer is not null)
        {
            _watcherTimer.Stop();
            _watcherTimer = null;
        }
    }
}
