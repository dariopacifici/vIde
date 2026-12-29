using System.Collections.Concurrent;
using System.Diagnostics;

namespace VDev.Services;

/// <summary>
/// Trova l'eseguibile CLI di OpenCode anche quando l'app è lanciata da un desktop senza PATH completo.
/// Ignora il client desktop (es. <c>/usr/bin/opencode</c> di OpenCode/Rune, che aprirebbe una finestra
/// esterna) e preferisce la CLI vera, che gira dentro il terminale integrato di vDev.
/// </summary>
public static class OpenCodeLocator
{
    private sealed record ProbeResult(bool IsCli, bool SupportsStandalone);

    private static readonly ConcurrentDictionary<string, ProbeResult> Probes = new(StringComparer.Ordinal);

    public static string? Resolve(string? command)
    {
        var requested = string.IsNullOrWhiteSpace(command) ? "opencode" : command.Trim();

        if (requested.Contains('/') || requested.StartsWith('~'))
        {
            var expanded = ExpandHome(requested);
            if (Path.IsPathRooted(expanded) || expanded.Contains('/'))
            {
                var full = Path.GetFullPath(expanded);
                if (!File.Exists(full))
                {
                    return null;
                }

                if (IsDesktopClient(full))
                {
                    AppLog.Write($"OpenCode: ignoro \"{full}\" perché è il client desktop, non la CLI");
                    return null;
                }

                return full;
            }
        }

        foreach (var candidate in EnumerateCandidates(requested))
        {
            if (!File.Exists(candidate))
            {
                continue;
            }

            if (IsDesktopClient(candidate))
            {
                AppLog.Write($"OpenCode: ignoro \"{candidate}\" perché è il client desktop, non la CLI");
                continue;
            }

            return Path.GetFullPath(candidate);
        }

        return null;
    }

    /// <summary>
    /// Restituisce il percorso del client desktop (es. <c>/usr/bin/opencode</c>) trovato per il comando,
    /// utile solo per spiegare all'utente perché non è stato usato. Null se non ce n'è uno.
    /// </summary>
    public static string? FindDesktopClient(string? command)
    {
        var requested = string.IsNullOrWhiteSpace(command) ? "opencode" : command.Trim();

        if (requested.Contains('/') || requested.StartsWith('~'))
        {
            var full = Path.GetFullPath(ExpandHome(requested));
            return File.Exists(full) && IsDesktopClient(full) ? full : null;
        }

        foreach (var candidate in EnumerateCandidates(requested))
        {
            if (File.Exists(candidate) && IsDesktopClient(candidate))
            {
                return Path.GetFullPath(candidate);
            }
        }

        return null;
    }

    /// <summary>Trova il primo eseguibile con il nome indicato in PATH o nelle cartelle utente, senza eseguire sonde.</summary>
    public static string? ResolveCommand(string? command)
    {
        var requested = string.IsNullOrWhiteSpace(command) ? string.Empty : command.Trim();
        if (requested.Length == 0)
        {
            return null;
        }

        if (requested.Contains('/') || requested.StartsWith('~'))
        {
            var expanded = ExpandHome(requested);
            return File.Exists(expanded) ? Path.GetFullPath(expanded) : null;
        }

        foreach (var directory in CandidateDirectories())
        {
            var candidate = Path.Combine(directory, requested);
            if (File.Exists(candidate))
            {
                return Path.GetFullPath(candidate);
            }
        }

        return null;
    }

    /// <summary>True se l'eseguibile è il client desktop (es. opencode-rune) e non la CLI OpenCode.</summary>
    public static bool IsDesktopClient(string executable) => !Probe(executable).IsCli;

    /// <summary>True se la CLI supporta il flag <c>--standalone</c> (server privato nella sessione embedded).</summary>
    public static bool SupportsStandalone(string executable) => Probe(executable).SupportsStandalone;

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

    private static IEnumerable<string> EnumerateCandidates(string requested)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var directory in CandidateDirectories())
        {
            var candidate = Path.Combine(directory, requested);
            if (seen.Add(candidate))
            {
                yield return candidate;
            }
        }

        if (requested is "opencode" or "opencode2")
        {
            // Alcune installazioni di OpenCode Desktop includono la CLI in ~/.local/share/rune-opencode*/cli/<versione>/.
            foreach (var cli in FindBundledRuneCli())
            {
                if (seen.Add(cli))
                {
                    yield return cli;
                }
            }
        }
    }

    private static IEnumerable<string> FindBundledRuneCli()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var share = Path.Combine(home, ".local", "share");
        if (!Directory.Exists(share))
        {
            yield break;
        }

        List<string> runeRoots;
        try
        {
            runeRoots = Directory.EnumerateDirectories(share, "rune-opencode*").ToList();
        }
        catch
        {
            yield break;
        }

        foreach (var root in runeRoots)
        {
            var cliRoot = Path.Combine(root, "cli");
            if (!Directory.Exists(cliRoot))
            {
                continue;
            }

            List<string> versions;
            try
            {
                versions = Directory.EnumerateDirectories(cliRoot)
                    .OrderByDescending(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch
            {
                continue;
            }

            foreach (var version in versions)
            {
                var cli = Path.Combine(version, "opencode-cli");
                if (File.Exists(cli))
                {
                    yield return cli;
                }
            }
        }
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

    private static ProbeResult Probe(string executable)
    {
        var key = executable;
        try
        {
            var info = new FileInfo(executable);
            key = $"{executable}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
        }
        catch
        {
            // se non riusciamo a leggere i metadati usiamo solo il percorso
        }

        return Probes.GetOrAdd(key, _ => RunProbe(executable));
    }

    private static ProbeResult RunProbe(string executable)
    {
        var version = RunCapture(executable, "--version");
        var isCli = version is not null && !version.Contains("rune", StringComparison.OrdinalIgnoreCase);
        var supportsStandalone = false;

        if (isCli)
        {
            var help = RunCapture(executable, "--help");
            supportsStandalone = help is not null && help.Contains("--standalone", StringComparison.Ordinal);
        }

        return new ProbeResult(isCli, supportsStandalone);
    }

    /// <summary>Esegue l'eseguibile con un singolo argomento e cattura stdout/stderr, con timeout.</summary>
    private static string? RunCapture(string executable, string argument)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            startInfo.ArgumentList.Add(argument);

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }

            try
            {
                process.StandardInput.Close();
            }
            catch
            {
                // ignorato
            }

            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(5000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // ignorato
                }

                return null;
            }

            Task.WaitAll([stdout, stderr], 2000);
            var text = $"{(stdout.IsCompletedSuccessfully ? stdout.Result : string.Empty)}\n{(stderr.IsCompletedSuccessfully ? stderr.Result : string.Empty)}";
            return text.Trim();
        }
        catch
        {
            return null;
        }
    }
}
