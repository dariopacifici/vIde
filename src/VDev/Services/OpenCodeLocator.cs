namespace VDev.Services;

/// <summary>Trova l'eseguibile di OpenCode anche quando l'app è lanciata da un desktop senza PATH completo.</summary>
public static class OpenCodeLocator
{
    public static string? Resolve(string? command)
    {
        var requested = string.IsNullOrWhiteSpace(command) ? "opencode" : command.Trim();

        if (requested.Contains('/') || requested.StartsWith('~'))
        {
            var expanded = ExpandHome(requested);
            if (Path.IsPathRooted(expanded) || expanded.Contains('/'))
            {
                var full = Path.GetFullPath(expanded);
                return File.Exists(full) ? full : null;
            }
        }

        foreach (var directory in CandidateDirectories())
        {
            var candidate = Path.Combine(directory, requested);
            if (File.Exists(candidate))
            {
                return Path.GetFullPath(candidate);
            }

            if (OperatingSystem.IsWindows())
            {
                foreach (var extension in new[] { ".exe", ".cmd", ".bat" })
                {
                    if (File.Exists(candidate + extension))
                    {
                        return Path.GetFullPath(candidate + extension);
                    }
                }
            }
        }

        return null;
    }

    public static string ExpandHome(string path)
    {
        if (path == "~")
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        if (path.StartsWith("~/", StringComparison.Ordinal))
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path[2..]);
        }

        return path;
    }

    private static IEnumerable<string> CandidateDirectories()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var entry in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var expanded = ExpandHome(entry);
            if (seen.Add(expanded))
            {
                yield return expanded;
            }
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var extra in new[]
                 {
                     Path.Combine(home, ".opencode", "bin"),
                     Path.Combine(home, ".local", "bin"),
                     Path.Combine(home, ".npm-global", "bin"),
                     Path.Combine(home, ".bun", "bin"),
                     "/usr/local/bin",
                     "/usr/bin",
                 })
        {
            if (seen.Add(extra))
            {
                yield return extra;
            }
        }
    }
}
