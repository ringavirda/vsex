#!/usr/bin/env bash
# The shape tool the content build runs: exlib-shapes from tools/shapes of the tree (EXWIKI_WORKSPACE, else the
# nearest ancestor holding vsex.slnx), built once with `dotnet build ExlibShapes -c Release` there. Called as
# `schematic FILE --out DIR --views plan,iso [--angle N]`; VINTAGE_STORY names the game install the textures come
# from. `fingerprint` answers with one hash over what the built tool draws with, which the content cache keys its
# pictures by, and fails when the tool is not built. `batch` runs one command per line of its input.
tree="${EXWIKI_WORKSPACE:-$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)}"
while [ ! -f "$tree/vsex.slnx" ] && [ "$tree" != / ]; do tree="$(dirname "$tree")"; done
out="$tree/tools/shapes/ExlibShapes/bin/Release/net10.0"
dll="$out/exlib-shapes.dll"
if [ ! -f "$dll" ]; then
  echo "exlib-shapes is not built: $dll" >&2
  exit 1
fi
exec dotnet "$dll" "$@"
