namespace VDev.Core;

/// <summary>Indicizza i file di un workspace per il quick open, rispettando le esclusioni.</summary>
public static class WorkspaceIndexer
{
    public const int DefaultMaxFiles = 20_000;

    public static Task<IReadOnlyList<string>> IndexAsync(
        string root,
        IReadOnlyCollection<string>? excludedDirectories = null,
        int maxFiles = DefaultMaxFiles,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            return Task.FromResult<IReadOnlyList<string>>([]);
        }

        return Task.Run(() => Index(root, excludedDirectories, maxFiles, cancellationToken), cancellationToken);
    }

    private static IReadOnlyList<string> Index(
        string root,
        IReadOnlyCollection<string>? excludedDirectories,
        int maxFiles,
        CancellationToken cancellationToken)
    {
        var result = new List<string>();
        var excluded = new HashSet<string>(
            excludedDirectories ?? new WorkspaceConfig().Exclude,
            StringComparer.OrdinalIgnoreCase);

        var pending = new Stack<string>();
        pending.Push(root);

        while (pending.Count > 0 && result.Count < maxFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = pending.Pop();

            IEnumerable<string> files;
            IEnumerable<string> directories;
            try
            {
                files = Directory.EnumerateFiles(directory);
                directories = Directory.EnumerateDirectories(directory);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or DirectoryNotFoundException)
            {
                continue;
            }

            try
            {
                foreach (var file in files)
                {
                    result.Add(Path.GetRelativePath(root, file).Replace('\\', '/'));
                    if (result.Count >= maxFiles)
                    {
                        break;
                    }
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                // Directory modificata durante l'enumerazione: ignora il resto.
            }

            try
            {
                foreach (var child in directories)
                {
                    var name = Path.GetFileName(child);
                    if (excluded.Contains(name))
                    {
                        continue;
                    }

                    try
                    {
                        var attributes = File.GetAttributes(child);
                        if ((attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            continue;
                        }
                    }
                    catch
                    {
                        continue;
                    }

                    pending.Push(child);
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                // ignora
            }
        }

        result.Sort(StringComparer.OrdinalIgnoreCase);
        return result;
    }
}
