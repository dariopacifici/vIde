using System.Security.Cryptography;
using System.Text;

namespace VDev.Core;

/// <summary>Piano di esecuzione per il file attivo. Il comando viene eseguito da bash.</summary>
public sealed record RunPlan(
    string DisplayName,
    string Language,
    string ShellCommand,
    string WorkingDirectory,
    string FilePath);

/// <summary>Costruisce il comando di esecuzione per C, C#, JavaScript e Python.</summary>
public static class RunCommandBuilder
{
    public static RunPlan? Build(
        string filePath,
        string? workspaceRoot,
        AppConfig config,
        string? cacheDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return null;
        }

        var fullPath = Path.GetFullPath(filePath);
        if (!File.Exists(fullPath))
        {
            return null;
        }

        var language = LanguageRegistry.GetByPath(fullPath);
        if (language.RunKind == RunKind.None)
        {
            return null;
        }

        var root = !string.IsNullOrWhiteSpace(workspaceRoot) && Directory.Exists(workspaceRoot)
            ? Path.GetFullPath(workspaceRoot)
            : Path.GetDirectoryName(fullPath)!;
        var fileDirectory = Path.GetDirectoryName(fullPath)!;
        var workingDirectory = Directory.Exists(root) ? root : fileDirectory;
        var quotedFile = ShellQuote.Quote(fullPath);

        switch (language.RunKind)
        {
            case RunKind.C:
            {
                var cache = cacheDirectory ?? ConfigService.GetDefaultCacheDirectory();
                var outDirectory = Path.Combine(cache, "run");
                var binary = Path.Combine(outDirectory, $"{Sanitize(Path.GetFileNameWithoutExtension(fullPath))}-{ShortHash(fullPath)}");
                var gcc = config.Runner.C;
                var command =
                    $"mkdir -p {ShellQuote.Quote(outDirectory)} && " +
                    $"{ShellQuote.Quote(gcc)} -O2 -Wall -Wextra -o {ShellQuote.Quote(binary)} {quotedFile} -lm && " +
                    ShellQuote.Quote(binary);
                return new RunPlan($"C · {Path.GetFileName(fullPath)}", "C", command, workingDirectory, fullPath);
            }

            case RunKind.CSharp:
            {
                var project = FindNearestProject(fullPath, root);
                var dotnet = ShellQuote.Quote(config.Runner.DotNet);
                var command = project is not null
                    ? $"{dotnet} run --project {ShellQuote.Quote(project)}"
                    : $"{dotnet} run --file {quotedFile}";
                return new RunPlan($"C# · {Path.GetFileName(fullPath)}", "C#", command, workingDirectory, fullPath);
            }

            case RunKind.JavaScript:
            {
                var command = $"{ShellQuote.Quote(config.Runner.JavaScript)} {quotedFile}";
                return new RunPlan($"JavaScript · {Path.GetFileName(fullPath)}", "JavaScript", command, workingDirectory, fullPath);
            }

            case RunKind.Python:
            {
                var python = FindPython(fullPath, root) ?? config.Runner.Python;
                var command = $"{ShellQuote.Quote(python)} -u {quotedFile}";
                return new RunPlan($"Python · {Path.GetFileName(fullPath)}", "Python", command, workingDirectory, fullPath);
            }

            default:
                return null;
        }
    }

    /// <summary>Cerca il .csproj più vicino risalendo dalla cartella del file fino al workspace.</summary>
    public static string? FindNearestProject(string filePath, string workspaceRoot)
    {
        var root = Path.GetFullPath(workspaceRoot);
        var directory = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
        var rootInfo = new DirectoryInfo(root);

        while (directory is not null)
        {
            try
            {
                var candidate = directory.EnumerateFiles("*.csproj").FirstOrDefault();
                if (candidate is not null)
                {
                    return candidate.FullName;
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                return null;
            }

            if (string.Equals(directory.FullName, rootInfo.FullName, StringComparison.Ordinal))
            {
                break;
            }

            // Non risalire oltre il workspace se il file è dentro il workspace.
            var relative = Path.GetRelativePath(rootInfo.FullName, directory.FullName);
            if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            {
                break;
            }

            directory = directory.Parent;
        }

        return null;
    }

    /// <summary>Preferisce l'interprete di un virtualenv nel workspace, se presente.</summary>
    public static string? FindPython(string filePath, string workspaceRoot)
    {
        foreach (var baseDirectory in CandidateDirectories(filePath, workspaceRoot))
        {
            foreach (var venv in new[] { ".venv", "venv" })
            {
                var candidate = Path.Combine(baseDirectory, venv, "bin", "python");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static IEnumerable<string> CandidateDirectories(string filePath, string workspaceRoot)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var fileDirectory = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (fileDirectory is not null && seen.Add(fileDirectory))
        {
            yield return fileDirectory;
        }

        var root = Path.GetFullPath(workspaceRoot);
        var directory = fileDirectory is null ? null : new DirectoryInfo(fileDirectory);
        while (directory is not null)
        {
            if (seen.Add(directory.FullName))
            {
                yield return directory.FullName;
            }

            if (string.Equals(directory.FullName, root, StringComparison.Ordinal))
            {
                break;
            }

            var relative = Path.GetRelativePath(root, directory.FullName);
            if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            {
                break;
            }

            directory = directory.Parent;
        }
    }

    private static string Sanitize(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            builder.Append(char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_');
        }

        return builder.Length == 0 ? "programma" : builder.ToString();
    }

    private static string ShortHash(string value)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(bytes, 0, 4).ToLowerInvariant();
    }
}

public static class ShellQuote
{
    /// <summary>Quoting POSIX sicuro per bash/sh.</summary>
    public static string Quote(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "''";
        }

        return "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
    }
}
