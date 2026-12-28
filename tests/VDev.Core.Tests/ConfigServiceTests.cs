using System.Text.Json;
using VDev.Core;
using Xunit;

namespace VDev.Core.Tests;

public sealed class ConfigServiceTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Load_CreatesDefaultConfigFile_WhenMissing()
    {
        var service = new ConfigService(Path.Combine(_temp.Path, "cfg"), Path.Combine(_temp.Path, "cache"));

        var config = service.Load();

        Assert.True(File.Exists(service.ConfigPath));
        Assert.Equal(14, config.Editor.FontSize);
        Assert.Contains("node_modules", config.Workspace.Exclude);
        // Il file scritto deve essere ricaricabile senza errori.
        var json = File.ReadAllText(service.ConfigPath);
        using var _ = JsonDocument.Parse(json);
    }

    [Fact]
    public void Load_AppliesWorkspaceOverrideOverUserConfig()
    {
        var workspace = Path.Combine(_temp.Path, "project");
        Directory.CreateDirectory(workspace);
        var service = new ConfigService(Path.Combine(_temp.Path, "cfg"), Path.Combine(_temp.Path, "cache"));
        service.EnsureConfigFile();
        File.WriteAllText(service.ConfigPath, """
        {
          // commento consentito
          "editor": { "fontSize": 16, "tabSize": 2, },
          "runner": { "python": "python3.12" },
        }
        """);
        File.WriteAllText(Path.Combine(workspace, ".vdev.json"), """
        {
          "editor": { "fontSize": 18 },
          "ui": { "showExplorer": false, "openCodeWidth": 640 },
          "opencode": { "args": ["--auto"] }
        }
        """);

        var config = service.Load(workspace);

        Assert.Equal(18, config.Editor.FontSize);
        Assert.Equal(2, config.Editor.TabSize);
        Assert.Equal("python3.12", config.Runner.Python);
        Assert.False(config.Ui.ShowExplorer);
        Assert.Equal(640, config.Ui.OpenCodeWidth);
        Assert.Equal(new[] { "--auto" }, config.OpenCode.Args);
    }

    [Fact]
    public void Load_IgnoresInvalidWorkspaceOverride()
    {
        var workspace = Path.Combine(_temp.Path, "broken");
        Directory.CreateDirectory(workspace);
        File.WriteAllText(Path.Combine(workspace, ".vdev.json"), "{ non-json");
        var service = new ConfigService(Path.Combine(_temp.Path, "cfg"), Path.Combine(_temp.Path, "cache"));
        var warnings = new List<string>();

        var config = service.Load(workspace, warnings.Add);

        Assert.Equal(14, config.Editor.FontSize);
        Assert.NotEmpty(warnings);
    }

    [Fact]
    public void Normalize_ClampsInvalidValues()
    {
        var config = new AppConfig
        {
            Editor = new EditorConfig { FontSize = 2, TabSize = 99, FontFamily = "  " },
            Appearance = new AppearanceConfig { Accent = "red", Secondary = "#12345" },
            Ui = new UiConfig { ExplorerWidth = 10, OpenCodeWidth = 9000 },
            Workspace = new WorkspaceConfig { Exclude = ["ok", "a/b", "", ".."] },
        };

        ConfigService.Normalize(config);

        Assert.Equal(9, config.Editor.FontSize);
        Assert.Equal(12, config.Editor.TabSize);
        Assert.Equal("JetBrains Mono", config.Editor.FontFamily);
        Assert.Equal("#5EEAD4", config.Appearance.Accent);
        Assert.Equal("#818CF8", config.Appearance.Secondary);
        Assert.Equal(180, config.Ui.ExplorerWidth);
        Assert.Equal(1200, config.Ui.OpenCodeWidth);
        Assert.Equal(new[] { "ok" }, config.Workspace.Exclude);
    }

    [Fact]
    public void State_RoundTrips()
    {
        var service = new ConfigService(Path.Combine(_temp.Path, "cfg"), Path.Combine(_temp.Path, "cache"));
        service.SaveState(new AppState { LastWorkspace = "/tmp/demo", WindowWidth = 1600 });

        var state = service.LoadState();

        Assert.Equal("/tmp/demo", state.LastWorkspace);
        Assert.Equal(1600, state.WindowWidth);
    }
}
