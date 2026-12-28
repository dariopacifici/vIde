namespace VDev.Core;

/// <summary>Configurazione dell'applicazione. Ogni sezione può essere sovrascritta da <c>.vdev.json</c> nel workspace.</summary>
public sealed class AppConfig
{
    public EditorConfig Editor { get; set; } = new();
    public AppearanceConfig Appearance { get; set; } = new();
    public OpenCodeConfig OpenCode { get; set; } = new();
    public TerminalConfig Terminal { get; set; } = new();
    public RunnerConfig Runner { get; set; } = new();
    public UiConfig Ui { get; set; } = new();
    public WorkspaceConfig Workspace { get; set; } = new();
}

public sealed class EditorConfig
{
    /// <summary>Famiglia di caratteri per l'editor (JetBrains Mono è inclusa nell'app).</summary>
    public string FontFamily { get; set; } = "JetBrains Mono";
    public double FontSize { get; set; } = 14;
    public int TabSize { get; set; } = 4;
    public bool WordWrap { get; set; }
    public bool ShowLineNumbers { get; set; } = true;
    public bool HighlightCurrentLine { get; set; } = true;
}

public sealed class AppearanceConfig
{
    /// <summary>Colore accento in formato #RRGGBB.</summary>
    public string Accent { get; set; } = "#5EEAD4";
    public string Secondary { get; set; } = "#818CF8";
}

public sealed class OpenCodeConfig
{
    /// <summary>Eseguibile di OpenCode. Vuoto = ricerca in PATH e in ~/.opencode/bin.</summary>
    public string Command { get; set; } = "opencode";
    public string[] Args { get; set; } = [];
    /// <summary>Avvia OpenCode automaticamente all'apertura del pannello.</summary>
    public bool AutoStart { get; set; } = true;
}

public sealed class TerminalConfig
{
    /// <summary>Shell per la scheda Shell. Vuoto = $SHELL o /bin/bash.</summary>
    public string Shell { get; set; } = "";
    public double FontSize { get; set; } = 13;
    public int ScrollbackLines { get; set; } = 5000;
}

public sealed class RunnerConfig
{
    public string Python { get; set; } = "python3";
    public string JavaScript { get; set; } = "node";
    public string C { get; set; } = "gcc";
    public string DotNet { get; set; } = "dotnet";
}

public sealed class UiConfig
{
    public bool ShowExplorer { get; set; } = true;
    public bool ShowOpenCode { get; set; } = true;
    public bool ZenOnStart { get; set; }
    public double ExplorerWidth { get; set; } = 248;
    public double OpenCodeWidth { get; set; } = 520;
    public double WindowWidth { get; set; } = 1440;
    public double WindowHeight { get; set; } = 900;
}

public sealed class WorkspaceConfig
{
    /// <summary>Nomi di cartelle escluse da albero file, ricerca e indicizzazione.</summary>
    public string[] Exclude { get; set; } =
    [
        ".git", ".hg", ".svn", "node_modules", "bin", "obj", "dist", "build", "out",
        "target", "__pycache__", ".venv", "venv", "env", ".next", ".nuxt", ".idea",
        ".vs", ".vscode", "coverage", ".pytest_cache", ".mypy_cache", ".tox", "vendor"
    ];
}

/// <summary>Stato persistente dell'app (non pensato per essere modificato a mano).</summary>
public sealed class AppState
{
    public string? LastWorkspace { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public double? ExplorerWidth { get; set; }
    public double? OpenCodeWidth { get; set; }
}
