#!/usr/bin/env bash
# Rimuove l'installazione utente di vDev.
#
# Uso:
#   scripts/uninstall.sh           rimuove programma, launcher, icona e voce di menu
#   scripts/uninstall.sh --purge   rimuove anche configurazione e cache
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
INSTALL_DIR="${VDEV_INSTALL_DIR:-$HOME/.local/share/vdev}"
BIN_DIR="${VDEV_BIN_DIR:-$HOME/.local/bin}"
DATA_HOME="${XDG_DATA_HOME:-$HOME/.local/share}"
CONFIG_DIR="${XDG_CONFIG_HOME:-$HOME/.config}/vdev"
CACHE_DIR="${XDG_CACHE_HOME:-$HOME/.cache}/vdev"
PURGE=0

for arg in "$@"; do
    case "$arg" in
        --purge) PURGE=1 ;;
        -h|--help)
            sed -n '2,8p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'
            exit 0
            ;;
    esac
done

echo "▸ Rimozione di vDev…"
rm -rf "$INSTALL_DIR"
rm -f "$BIN_DIR/vdev"
rm -f "$DATA_HOME/applications/vdev.desktop"
rm -f "$DATA_HOME/icons/hicolor/256x256/apps/vdev.png"
rm -f "$DATA_HOME/icons/hicolor/scalable/apps/vdev.svg"

if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database "$DATA_HOME/applications" >/dev/null 2>&1 || true
fi
if command -v gtk-update-icon-cache >/dev/null 2>&1; then
    gtk-update-icon-cache -q -t -f "$DATA_HOME/icons/hicolor" >/dev/null 2>&1 || true
fi

if [ "$PURGE" = "1" ]; then
    rm -rf "$CONFIG_DIR" "$CACHE_DIR"
    echo "  Configurazione e cache rimosse."
fi

echo "✔ vDev rimosso. (Usa --purge per eliminare anche configurazione e cache.)"
