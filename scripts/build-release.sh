#!/usr/bin/env bash
# Crea un archivio rilasciabile di vDev per Linux (bundle autonomo, include .NET).
#
# Uso:
#   scripts/build-release.sh
#
# Variabili opzionali:
#   VDEV_RID=linux-x64   runtime identifier (default linux-x64)
#   VDEV_FRAMEWORK_DEPENDENT=1   non includere il runtime .NET
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
RID="${VDEV_RID:-linux-x64}"
VERSION="$(sed -n 's/.*<Version>\(.*\)<\/Version>.*/\1/p' "$ROOT/Directory.Build.props" | head -1)"
VERSION="${VERSION:-1.0.0}"
ARTIFACTS="$ROOT/artifacts"
BUNDLE="$ARTIFACTS/vdev"
ARCHIVE="$ARTIFACTS/vdev-$VERSION-$RID.tar.gz"
SELF_CONTAINED=true
if [ "${VDEV_FRAMEWORK_DEPENDENT:-0}" = "1" ]; then
    SELF_CONTAINED=false
fi

rm -rf "$BUNDLE" "$ARCHIVE"
mkdir -p "$ARTIFACTS"

echo "▸ Pubblicazione vDev $VERSION ($RID, self-contained=$SELF_CONTAINED)…"
dotnet publish "$ROOT/src/VDev/vDev.csproj" -c Release -r "$RID" \
    --self-contained "$SELF_CONTAINED" \
    -p:DebugType=none -p:DebugSymbols=false -o "$BUNDLE" --nologo -v q

cp "$ROOT/README.md" "$ROOT/LICENSE" "$BUNDLE"/
cat > "$BUNDLE/install-local.sh" <<'EOF'
#!/usr/bin/env sh
# Installa questo bundle in ~/.local/share/vdev (non serve .NET installato).
set -e
HERE="$(cd "$(dirname "$0")" && pwd)"
DEST="$HOME/.local/share/vdev"
rm -rf "$DEST"
mkdir -p "$DEST" "$HOME/.local/bin" "${XDG_DATA_HOME:-$HOME/.local/share}/applications"
cp -a "$HERE"/. "$DEST"/
printf '#!/usr/bin/env sh\nexec "%s/vdev" "$@"\n' "$DEST" > "$HOME/.local/bin/vdev"
chmod +x "$HOME/.local/bin/vdev"
echo "vDev installato in $DEST (launcher: $HOME/.local/bin/vdev)"
EOF
chmod +x "$BUNDLE/install-local.sh"

tar -C "$ARTIFACTS" -czf "$ARCHIVE" vdev
echo "✔ Archivio creato: $ARCHIVE"
