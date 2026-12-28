using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace VDev.Core;

/// <summary>
/// Carica e salva la configurazione dell'app (<c>~/.config/vdev/config.json</c>) e
/// permette override per workspace tramite <c>.vdev.json</c> (fusione profonda).
/// </summary>
public sealed partial class ConfigService
{
    public const string WorkspaceConfigFileName = ".vdev.json";

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public ConfigService(string? configDirectory = null, string? cacheDirectory = null)
    {
        ConfigDirectory = configDirectory ?? GetDefaultConfigDirectory();
        CacheDirectory = cacheDirectory ?? GetDefaultCacheDirectory();
    }

    public string ConfigDirectory { get; }
    public string CacheDirectory { get; }
    public string ConfigPath => Path.Combine(ConfigDirectory, "config.json");
    public string StatePath => Path.Combine(ConfigDirectory, "state.json");
    public string LogPath => Path.Combine(CacheDirectory, "vdev.log");

    public static string GetDefaultConfigDirectory()
    {
        var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        var root = string.IsNullOrWhiteSpace(xdg)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config")
            : xdg;
        return Path.Combine(root, "vdev");
    }

    public static string GetDefaultCacheDirectory()
    {
        var xdg = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
        var root = string.IsNullOrWhiteSpace(xdg)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache")
            : xdg;
        return Path.Combine(root, "vdev");
    }

    /// <summary>Scrive il file di configurazione di default se non esiste ancora.</summary>
    public void EnsureConfigFile()
    {
        try
        {
            Directory.CreateDirectory(ConfigDirectory);
            if (!File.Exists(ConfigPath))
            {
                File.WriteAllText(ConfigPath, Serialize(new AppConfig()));
            }
        }
        catch (Exception ex)
        {
            // Un filesystem in sola lettura non deve impedire l'avvio dell'IDE.
            System.Diagnostics.Debug.WriteLine($"vDev: impossibile creare {ConfigPath}: {ex.Message}");
        }
    }

    public AppConfig Load(string? workspaceRoot = null, Action<string>? warn = null)
    {
        EnsureConfigFile();

        var baseline = JsonSerializer.SerializeToNode(new AppConfig(), WriteOptions)!.AsObject();
        MergeFile(baseline, ConfigPath, warn);

        if (!string.IsNullOrWhiteSpace(workspaceRoot))
        {
            var workspaceConfig = Path.Combine(workspaceRoot, WorkspaceConfigFileName);
            if (File.Exists(workspaceConfig))
            {
                MergeFile(baseline, workspaceConfig, warn);
            }
        }

        AppConfig? config;
        try
        {
            config = baseline.Deserialize<AppConfig>(ReadOptions);
        }
        catch (Exception ex)
        {
            warn?.Invoke($"Configurazione non valida, uso i valori predefiniti: {ex.Message}");
            config = new AppConfig();
        }

        config ??= new AppConfig();
        Normalize(config);
        return config;
    }

    public string Serialize(AppConfig config) => JsonSerializer.Serialize(config, WriteOptions);

    public void Save(AppConfig config)
    {
        Directory.CreateDirectory(ConfigDirectory);
        File.WriteAllText(ConfigPath, Serialize(config));
    }

    public AppState LoadState()
    {
        try
        {
            if (!File.Exists(StatePath))
            {
                return new AppState();
            }

            return JsonSerializer.Deserialize<AppState>(File.ReadAllText(StatePath), ReadOptions) ?? new AppState();
        }
        catch
        {
            return new AppState();
        }
    }

    public void SaveState(AppState state)
    {
        try
        {
            Directory.CreateDirectory(ConfigDirectory);
            File.WriteAllText(StatePath, JsonSerializer.Serialize(state, WriteOptions));
        }
        catch
        {
            // Lo stato è un'ottimizzazione, non deve mai bloccare la chiusura.
        }
    }

    private static void MergeFile(JsonObject target, string path, Action<string>? warn)
    {
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            var text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            var node = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });

            if (node is JsonObject overlay)
            {
                Merge(target, overlay);
            }
            else
            {
                warn?.Invoke($"{path}: il file deve contenere un oggetto JSON. Ignorato.");
            }
        }
        catch (Exception ex)
        {
            warn?.Invoke($"{path}: {ex.Message}");
        }
    }

    /// <summary>Fusione profonda: gli oggetti vengono uniti, gli array e gli scalari sostituiti.</summary>
    public static void Merge(JsonObject target, JsonObject overlay)
    {
        foreach (var (key, value) in overlay.ToList())
        {
            var existingKey = target.Select(kv => kv.Key)
                .FirstOrDefault(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) ?? key;

            if (value is JsonObject overlayObject && target[existingKey] is JsonObject targetObject)
            {
                Merge(targetObject, overlayObject);
            }
            else
            {
                target[existingKey] = value?.DeepClone();
            }
        }
    }

    public static void Normalize(AppConfig config)
    {
        config.Editor ??= new EditorConfig();
        config.Appearance ??= new AppearanceConfig();
        config.OpenCode ??= new OpenCodeConfig();
        config.Terminal ??= new TerminalConfig();
        config.Runner ??= new RunnerConfig();
        config.Ui ??= new UiConfig();
        config.Workspace ??= new WorkspaceConfig();

        if (string.IsNullOrWhiteSpace(config.Editor.FontFamily)) config.Editor.FontFamily = "JetBrains Mono";
        config.Editor.FontSize = Math.Clamp(config.Editor.FontSize, 9, 36);
        config.Editor.TabSize = Math.Clamp(config.Editor.TabSize, 1, 12);

        if (!IsHexColor(config.Appearance.Accent)) config.Appearance.Accent = "#5EEAD4";
        if (!IsHexColor(config.Appearance.Secondary)) config.Appearance.Secondary = "#818CF8";

        config.OpenCode.Command = string.IsNullOrWhiteSpace(config.OpenCode.Command) ? "opencode" : config.OpenCode.Command.Trim();
        config.OpenCode.Args ??= [];

        config.Terminal.FontSize = Math.Clamp(config.Terminal.FontSize, 9, 28);
        config.Terminal.ScrollbackLines = Math.Clamp(config.Terminal.ScrollbackLines, 500, 50000);
        config.Terminal.Shell ??= "";

        config.Runner.Python = Fallback(config.Runner.Python, "python3");
        config.Runner.JavaScript = Fallback(config.Runner.JavaScript, "node");
        config.Runner.C = Fallback(config.Runner.C, "gcc");
        config.Runner.DotNet = Fallback(config.Runner.DotNet, "dotnet");

        config.Ui.ExplorerWidth = Math.Clamp(config.Ui.ExplorerWidth, 180, 520);
        config.Ui.OpenCodeWidth = Math.Clamp(config.Ui.OpenCodeWidth, 360, 1200);
        config.Ui.WindowWidth = Math.Clamp(config.Ui.WindowWidth, 960, 5000);
        config.Ui.WindowHeight = Math.Clamp(config.Ui.WindowHeight, 620, 3500);

        config.Workspace.Exclude = (config.Workspace.Exclude ?? [])
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Select(e => e.Trim())
            .Where(e => e != "." && e != ".." && !e.Contains('/') && !e.Contains('\\'))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (config.Workspace.Exclude.Length == 0)
        {
            config.Workspace.Exclude = new WorkspaceConfig().Exclude;
        }
    }

    public static bool IsHexColor(string? value) => value is not null && HexColorRegex().IsMatch(value.Trim());

    private static string Fallback(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    [GeneratedRegex("^#(?:[0-9a-fA-F]{6})$")]
    private static partial Regex HexColorRegex();
}
