#!/usr/bin/env bash
# Recompile SmashingEditor.App/Content/Lighting.fx to Lighting.xnb.
# Requires the MonoGame Wine prefix (MGFXC_WINE_PATH, usually ~/.winemonogame) and wine.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
FX="$ROOT/SmashingEditor.App/Content/Lighting.fx"
OUT="$ROOT/SmashingEditor.App/Content/Lighting.xnb"
MGCB="${NUGET_PACKAGES:-$HOME/.nuget/packages}/dotnet-mgcb/3.8.5.1/tools/net8.0/any/mgcb.dll"

if [[ ! -f "$MGCB" ]]; then
  echo "mgcb.dll not found. From SmashingEditor run: dotnet tool restore" >&2
  exit 1
fi

export MGFXC_WINE_PATH="${MGFXC_WINE_PATH:-$HOME/.winemonogame}"
export PATH="$MGFXC_WINE_PATH:$PATH"
export WINEPREFIX="$MGFXC_WINE_PATH"
export WINEARCH=win64
export WINEDLLOVERRIDES="d3dcompiler_47=n,explorer.exe=e,services.exe=f"
export WINEDEBUG=-all

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
cp "$FX" "$TMP/Lighting.fx"
mkdir -p "$TMP/bin" "$TMP/obj"
cat > "$TMP/lighting.mgcb" << 'EOF'
/outputDir:bin
/intermediateDir:obj
/platform:DesktopGL
/config:
/profile:Reach
/compress:False

#begin Lighting.fx
/importer:EffectImporter
/processor:EffectProcessor
/build:Lighting.fx
EOF

cd "$TMP"
dotnet exec "$MGCB" /@:"$TMP/lighting.mgcb"
cp "$TMP/bin/Lighting.xnb" "$OUT"
echo "wrote $OUT"
