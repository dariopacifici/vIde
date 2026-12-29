namespace VDev.Models;

/// <summary>Argomenti della riga di comando: <c>vdev [PERCORSO] [--no-opencode] [--zen]</c>.</summary>
public sealed record AppArgs(string? Path, bool NoOpenCode, bool Zen)
{
    public static AppArgs Parse(IReadOnlyList<string>? args)
    {
        string? path = null;
        var noOpenCode = false;
        var zen = false;

        if (args is null)
        {
            return new AppArgs(null, false, false);
        }

        foreach (var raw in args)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            switch (raw)
            {
                case "--no-opencode":
                case "--no-opencode-auto":
                    noOpenCode = true;
                    break;
                case "--zen":
                    zen = true;
                    break;
                case "--":
                    continue;
                default:
                    if (raw.StartsWith('-'))
                    {
                        break;
                    }

                    path ??= raw;
                    break;
            }
        }

        return new AppArgs(path, noOpenCode, zen);
    }

    public static string HelpText =>
        $"""
        {AppInfo.Name} {AppInfo.Version} — {AppInfo.Tagline}

        Uso:
          vdev [PERCORSO] [OPZIONI]

        PERCORSO
          Cartella o file da aprire. Se omesso, vDev riapre l'ultimo workspace.

        Opzioni:
          --no-opencode     Non avviare OpenCode automaticamente
          --zen             Avvia in modalità Zen (solo editor)
          -h, --help        Mostra questo aiuto
          -v, --version     Mostra la versione

        Scorciatoie principali:
          Ctrl+P            Quick open dei file
          Ctrl+Shift+P      Command palette
          Ctrl+S            Salva
          Ctrl+Shift+R      Ricarica il file attivo da disco
          Ctrl+W            Chiudi scheda
          Ctrl+B            Mostra/nascondi Explorer
          Ctrl+OemTilde     Mostra/nascondi pannello OpenCode (alternativa: F4)
          F4                Mostra/nascondi pannello OpenCode
          F5 / Shift+F5     Esegui / ferma il file attivo
          F10               Modalità Zen
          F11               Schermo intero

        Configurazione:
          ~/.config/vdev/config.json
          .vdev.json nella radice del workspace (override locale)
        """;
}
