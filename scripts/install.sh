#!/usr/bin/env bash
# Installa vDev nella home dell'utente (senza sudo).
#
# Uso:
#   scripts/install.sh
#
# Variabili opzionali:
#   VDEV_SELF_CONTAINED=1   pubblica un bundle autonomo (include il runtime .NET)
#   VDEV_RID=linux-x64      runtime identifier per il bundle autonomo
#   VDEV_INSTALL_DIR=...    cartella di installazione (default ~/.local/share/vdev)
#   VDEV_BIN_DIR=...        cartella dei link (default ~/.local/bin)
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
INSTALL_DIR="${VDEV_INSTALL_DIR:-$HOME/.local/share/vdev}"
BIN_DIR="${VDEV_BIN_DIR:-$HOME/.local/bin}"
DATA_HOME="${XDG_DATA_HOME:-$HOME/.local/share}"
APPLICATIONS_DIR="$DATA_HOME/applications"
ICONS_DIR="$DATA_HOME/icons/hicolor"
RID="${VDEV_RID:-linux-x64}"
SELF_CONTAINED="${VDEV_SELF_CONTAINED:-0}"
PROJECT="$ROOT/src/VDev/vDev.csproj"

if ! command -v dotnet >/dev/null 2>&1; then
    echo "Errore: 'dotnet' non trovato nel PATH. Installa .NET SDK 10 o successivo." >&2
    exit 1
fi

STAGE="$(mktemp -d "${TMPDIR:-/tmp}/vdev-install.XXXXXX")"
trap 'rm -rf "$STAGE"' EXIT

echo "▸ Pubblicazione di vDev (Release, self-contained=$SELF_CONTAINED)…"
if [ "$SELF_CONTAINED" = "1" ]; then
    dotnet publish "$PROJECT" -c Release -r "$RID" --self-contained true \
        -p:DebugType=none -p:DebugSymbols=false -o "$STAGE" --nologo -v q
else
    dotnet publish "$PROJECT" -c Release --self-contained false \
        -p:DebugType=none -p:DebugSymbols=false -o "$STAGE" --nologo -v q
fi

echo "▸ Installazione in $INSTALL_DIR…"
install -d "$INSTALL_DIR"
find "$INSTALL_DIR" -mindepth 1 -maxdepth 1 -exec rm -rf {} +
cp -a "$STAGE"/. "$INSTALL_DIR"/

echo "▸ Creazione del launcher $BIN_DIR/vdev…"
install -d "$BIN_DIR"
if [ "$SELF_CONTAINED" = "1" ]; then
    cat > "$BIN_DIR/vdev" <<EOF
#!/usr/bin/env sh
exec "$INSTALL_DIR/vdev" "\$@"
EOF
else
    cat > "$BIN_DIR/vdev" <<EOF
#!/usr/bin/env sh
exec dotnet "$INSTALL_DIR/vdev.dll" "\$@"
EOF
fi
chmod +x "$BIN_DIR/vdev"

echo "▸ Installazione di icone e voce di menu…"
install -d "$APPLICATIONS_DIR" "$ICONS_DIR/256x256/apps" "$ICONS_DIR/scalable/apps"
install -m 644 "$ROOT/src/VDev/Assets/icon.png" "$ICONS_DIR/256x256/apps/vdev.png"
install -m 644 "$ROOT/packaging/linux/vdev.svg" "$ICONS_DIR/scalable/apps/vdev.svg"

DESKTOP_FILE="$APPLICATIONS_DIR/vdev.desktop"
sed "s|^Exec=.*|Exec=\"$BIN_DIR/vdev\" %F|" "$ROOT/packaging/linux/vdev.desktop" > "$DESKTOP_FILE"
chmod 644 "$DESKTOP_FILE"

if command -v desktop-file-validate >/dev/null 2>&1; then
    desktop-file-validate "$DESKTOP_FILE" || true
fi
if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database "$APPLICATIONS_DIR" >/dev/null 2>&1 || true
fi
if command -v gtk-update-icon-cache >/dev/null 2>&1; then
    gtk-update-icon-cache -q -t -f "$ICONS_DIR" >/dev/null 2>&1 || true
fi

cat <<EOF

✔ vDev installato.

  Avvio:      vdev [PERCORSO] [--no-opencode] [--zen]
  Launcher:   $BIN_DIR/vdev
  Menu:       $DESKTOP_FILE
  Programma:  $INSTALL_DIR

Se "$BIN_DIR" non è nel PATH, aggiungilo al tuo ~/.profile:
  export PATH="\$HOME/.local/bin:\$PATH"
EOF
