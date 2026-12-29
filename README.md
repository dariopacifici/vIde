# vDev

> **Meno rumore. Più codice.**

**vDev** è un editor di codice leggero e senza distrazioni per **C, C#, JavaScript e Python**, con
**OpenCode** integrato in un terminale vero, un pannello Output per eseguire i file al volo e una
configurazione semplice da modificare (anche in JSON) pensata per lavorare fianco a fianco con un
agente AI.

Realizzato con [Avalonia](https://avaloniaui.net/) e .NET 10, tema scuro *Obsidian / Mint*,
font Inter e JetBrains Mono inclusi.

![vDev — finestra principale](docs/screenshots/main.png)

## Caratteristiche

- **Editor moderno** — evidenziazione della sintassi TextMate per C, C#, JavaScript, TypeScript,
  Python, JSON, Markdown, HTML, CSS, SCSS, XML, YAML, SQL, Shell, Dockerfile, Makefile, CMake;
  numeri di riga, riga corrente evidenziata, breadcrumb, schede con stato *modificato*, ricerca e
  sostituzione (Ctrl+F / Ctrl+H).
- **Modifiche in tempo reale** — le schede aperte si aggiornano da sole quando i file cambiano su
  disco (per esempio mentre lavora l'agente OpenCode), mantenendo cursore e scorrimento. Se hai
  modifiche locali non salvate vDev non le sovrascrive: avvisa e puoi ricaricare da disco con
  `Ctrl+Shift+R`. Anche file eliminati o ricreati vengono segnalati.
- **Esegui subito** — `F5` salva ed esegue il file attivo (C con `gcc`, C# con `dotnet run --file`
  oppure il `.csproj` più vicino, JavaScript con `node`, Python con `python3` o il virtualenv del
  progetto). Output in streaming nel pannello **Output**, stop con `Shift+F5`.
- **OpenCode integrato** — pannello dedicato con terminale PTY nel workspace corrente, avvio
  automatico, riavvio con un clic, indicatore di stato. Se OpenCode non è installato, vDev apre una
  shell di fallback e mostra un avviso chiaro. I percorsi file cliccabili nel terminale si aprono
  nell'editor (anche su riga e colonna).
- **Shell e Output** — scheda **Shell** per il terminale di sistema, scheda **Output** per i
  risultati dell'esecuzione. Tutto nel pannello destro, ridimensionabile.
- **Explorer e Quick Open** — albero dei file con creazione di file e cartelle e aggiornamento
  automatico quando i file cambiano; `Ctrl+P` per aprire un file cercandolo per nome o percorso
  (fuzzy matching con file recenti in cima); `Ctrl+Shift+P` per la command palette.
- **Modalità Zen** — `F10` (o `Esc` per uscire): solo l'editor, zero pannelli, zero distrazioni.
- **Tema e configurazione** — `~/.config/vdev/config.json` per le impostazioni personali,
  `.vdev.json` nella radice del progetto per sovrascriverle; il salvataggio (o la modifica
  esterna, se il file è aperto) di uno di questi file ricarica subito la configurazione. Colore
  accento personalizzabile.
- **Splash screen** curata, stato della sessione ripristinato al riavvio, installazione
  nell'home dell'utente senza `sudo`.

## Anteprima

| Splash | OpenCode integrato |
| --- | --- |
| ![Splash screen](docs/screenshots/splash.png) | ![OpenCode nel pannello](docs/screenshots/opencode.png) |

| Quick Open (Ctrl+P) | Command Palette (Ctrl+Shift+P) |
| --- | --- |
| ![Quick open](docs/screenshots/palette-files.png) | ![Command palette](docs/screenshots/palette-commands.png) |

| Shell integrata | Modalità Zen (F10) |
| --- | --- |
| ![Shell](docs/screenshots/shell.png) | ![Modalità Zen](docs/screenshots/zen.png) |

## Lingue supportate

| Lingua | Esecuzione (`F5`) | Note |
| --- | --- | --- |
| **C** | `gcc -O2 -Wall -Wextra … -lm` in `~/.cache/vdev/run` e avvio del binario | richiede `gcc` |
| **C#** | `dotnet run --file <file.cs>` oppure `dotnet run --project <più vicino>.csproj` | richiede .NET SDK 10 |
| **JavaScript** | `node <file.js>` | richiede Node.js |
| **Python** | `python3 -u <file.py>` con il virtualenv del progetto se presente | richiede Python 3 |

L'evidenziazione della sintassi copre anche TypeScript, JSON, Markdown, HTML, CSS/SCSS, XML,
YAML, SQL, Shell, Dockerfile, Makefile e CMake.

## Scorciatoie da tastiera

| Tasto | Azione |
| --- | --- |
| `Ctrl+P` | Quick Open: cerca un file nel workspace |
| `Ctrl+Shift+P` / `F1` | Command Palette: esegue un comando |
| `Ctrl+S` / `Ctrl+Shift+S` | Salva / Salva con nome |
| `Ctrl+Shift+R` | Ricarica il file attivo da disco |
| `Ctrl+W` | Chiude la scheda attiva |
| `Ctrl+N` | Nuovo file non salvato |
| `Ctrl+O` / `Ctrl+Shift+O` | Apri file / Apri cartella di lavoro |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | Scheda successiva / precedente |
| `Ctrl+B` | Mostra o nascondi l'Explorer |
| `F4` / `Ctrl+`` ` | Mostra o nascondi il pannello OpenCode |
| `F5` / `Shift+F5` | Esegui / ferma il file attivo |
| `F10` / `Esc` | Attiva o disattiva la modalità Zen |
| `F11` | Schermo intero |
| `Ctrl+,` | Apre `~/.config/vdev/config.json` nell'editor |
| `Ctrl+F` / `Ctrl+H` | Cerca / sostituisci nell'editor |
| `F3` / `Shift+F3` | Risultato successivo / precedente |

Quando il terminale (OpenCode o Shell) ha il fuoco, i tasti normali vengono inviati alla TUI;
restano attivi `F4`, `F5`, `Shift+F5`, `F10` e `F11`.

## Installazione

Requisiti: Linux con sessione grafica X11 o Wayland, [.NET SDK 10](https://dotnet.microsoft.com/)
(per compilare; il bundle autonomo non ne ha bisogno a runtime). Consigliati: `gcc`, `python3`,
`node`, `dotnet` e [OpenCode](https://opencode.ai/) nel `PATH` (oppure in `~/.opencode/bin`).

```bash
git clone https://github.com/dariopacifici/vIde.git
cd vIde
./scripts/install.sh
```

Lo script compila in modalità Release e installa **solo per l'utente corrente**:

| Percorso | Contenuto |
| --- | --- |
| `~/.local/share/vdev/` | programma |
| `~/.local/bin/vdev` | launcher da riga di comando |
| `~/.local/share/applications/vdev.desktop` | voce nel menu applicazioni |
| `~/.local/share/icons/hicolor/…/apps/vdev.*` | icona |

Per un bundle autonomo (include il runtime .NET, nessuna dipendenza da `dotnet`):

```bash
VDEV_SELF_CONTAINED=1 ./scripts/install.sh
```

Per disinstallare: `./scripts/uninstall.sh` (aggiungi `--purge` per rimuovere anche
configurazione e cache). Per creare un archivio distribuibile:
`./scripts/build-release.sh` → `artifacts/vdev-<versione>-linux-x64.tar.gz`.

### Avvio

```bash
vdev                         # riapre l'ultimo workspace
vdev ~/progetti/mio-progetto # apre una cartella
vdev src/main.c              # apre un file
vdev --no-opencode           # non avvia OpenCode automaticamente
vdev --zen                   # parte in modalità Zen
vdev --help                  # aiuto
```

## OpenCode integrato

- All'avvio, se il pannello OpenCode è visibile, vDev cerca la **CLI** di OpenCode
  (`opencode` per impostazione predefinita) in `PATH`, in `~/.opencode/bin`, `~/.local/bin`,
  `/usr/local/bin` e `/usr/bin` (e, in ultima istanza, la CLI inclusa in
  `~/.local/share/rune-opencode*/cli/*/opencode-cli`).
- I binari del **client desktop** (come `/usr/bin/opencode` di OpenCode Desktop / Rune, che
  aprirebbe una finestra esterna) vengono riconosciuti e ignorati: la sessione viene sempre
  eseguita nel terminale integrato nel pannello a destra dell'app, dentro il workspace corrente,
  senza aprire istanze esterne.
- La CLI viene avviata con `--standalone` (server privato nella sessione embedded), così la
  sessione non dipende dal servizio in background dell'app desktop. Se in `openCode.args` sono
  già presenti `--standalone`, `--server` o un sottocomando (es. `run`), vDev non aggiunge nulla.
- Le modifiche che l'agente fa ai file aperti compaiono in tempo reale nell'editor: la scheda
  viene ricaricata da disco automaticamente. Se il file ha anche modifiche locali non salvate,
  vDev avvisa senza sovrascriverle e puoi scegliere con `Ctrl+Shift+R` se ricaricare da disco o
  salvare la versione locale.
- Il pannello mostra lo stato con un pallino: verde = attivo, ambra = problema, grigio = inattivo.
- **Riavvia** (icona circolare o command palette `Riavvia OpenCode`) riavvia la sessione.
- Se OpenCode non è disponibile, il pannello mostra un avviso e apre una shell di fallback nel
  pannello, così puoi continuare a lavorare; dopo averlo installato (o corretto
  `openCode.command`) premi **Riavvia**.
- Gli URL e i percorsi file rilevati nel terminale sono cliccabili: i file si aprono nell'editor
  (con riga/colonna quando presenti), le cartelle diventano il workspace.

## Configurazione

La configurazione personale si trova in `~/.config/vdev/config.json` (creato al primo avvio).
Un file `.vdev.json` nella radice del workspace sovrascrive solo le chiavi che specifica.

```json
{
  "editor": {
    "fontFamily": "JetBrains Mono",
    "fontSize": 14,
    "tabSize": 4,
    "wordWrap": false,
    "showLineNumbers": true,
    "highlightCurrentLine": true
  },
  "appearance": {
    "accent": "#5EEAD4",
    "secondary": "#818CF8"
  },
  "openCode": {
    "command": "opencode",
    "args": [],
    "autoStart": true
  },
  "terminal": {
    "shell": "",
    "fontSize": 13,
    "scrollbackLines": 5000
  },
  "runner": {
    "python": "python3",
    "javaScript": "node",
    "c": "gcc",
    "dotNet": "dotnet"
  },
  "ui": {
    "showExplorer": true,
    "showOpenCode": true,
    "zenOnStart": false,
    "explorerWidth": 248,
    "openCodeWidth": 520,
    "windowWidth": 1440,
    "windowHeight": 900
  },
  "workspace": {
    "exclude": [".git", "node_modules", "dist", "build", "bin", "obj", "__pycache__", ".venv"]
  }
}
```

- `openCode.command` accetta un nome nel `PATH` oppure un percorso (anche con `~`).
- `terminal.shell` vuoto usa `$SHELL` o `/bin/bash`.
- `workspace.exclude` controlla quali cartelle vengono escluse da Explorer e Quick Open.
- Dopo aver salvato `config.json` o `.vdev.json` nell'editor, vDev ricarica subito le
  impostazioni; in alternativa usa `Ricarica configurazione` dalla command palette.
- La command palette (`Ctrl+Shift+P`) include anche `Apri configurazione`,
  `Apri configurazione workspace`, `Aggiorna Explorer` e `Informazioni su vDev`.

## Struttura del progetto

```
src/
  VDev.Core/            logica pura e testabile (config, linguaggi, indice, fuzzy, esecuzione)
  VDev/                 applicazione Avalonia (UI, editor, terminali, servizi)
tests/
  VDev.Core.Tests/      test xUnit della libreria Core
packaging/linux/        risorse per l'integrazione desktop
scripts/                install.sh, uninstall.sh, build-release.sh
docs/screenshots/       immagini per il README
```

Stack: Avalonia 12, AvaloniaEdit 12 + TextMate, Terminal.Avalonia 0.4 (PTY), TextMateSharp,
xUnit. Il progetto Core non dipende da Avalonia e viene testato con `dotnet test`.

## Sviluppo

```bash
dotnet build vDev.sln
dotnet test tests/VDev.Core.Tests/VDev.Core.Tests.csproj
dotnet run --project src/VDev/vDev.csproj -- /percorso/workspace
```

La CI GitHub (`.github/workflows/ci.yml`) compila e testa la soluzione a ogni push su `main`.

## Licenza e crediti

Rilasciato sotto licenza [MIT](LICENSE) © 2026 dpDev (Dario Pacifici).

- Font [Inter](https://rsms.me/inter/) e [JetBrains Mono](https://www.jetbrains.com/lp/mono/),
  inclusi con le rispettive licenze SIL Open Font License (`src/VDev/Assets/Fonts/`).
- [OpenCode](https://opencode.ai/) è un progetto separato, non incluso in vDev.
