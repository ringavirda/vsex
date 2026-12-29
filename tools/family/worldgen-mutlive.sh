#!/usr/bin/env bash
# Generates one seed under each mutated ironstone deposit and assesses it against the real one:
# worldgen-mutlive.sh OUT_DIR EXLIB_MOD LIVE_MOD IIEX_MOD [SEED]
# Each line names the mutation and the assertions it turned red.
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo="$(cd "$here/../.." && pwd)"
out=$1 exlib=$2 live=$3 iiex=$4 seed=${5:-3}
rel=assets/iiex/worldgen/seams/ironstone.json
mutate() {
  name=$1 expr=$2
  rm -rf "$out/mut-$name-mod"
  cp -r "$iiex" "$out/mut-$name-mod"
  sed -i -E "$expr" "$out/mut-$name-mod/$rel"
  cmp -s "$iiex/$rel" "$out/mut-$name-mod/$rel" && { echo "$name: the mutation changed nothing"; return 1; }
  python3 "$here/worldgen-drive.py" --repo "$repo" --mods "$exlib,$live,$out/mut-$name-mod" --seed "$seed" \
    --out "$out" --label "mut-$name" --port 42520 --readings
  python3 "$here/worldgen-probe.py" analyze "$out"/mut-"$name"/probe-*.json --readings "$out/mut-$name/readings.json" \
    -o "$out/mut-$name-analysis.json" || true
  python3 "$here/worldgen-probe.py" assess "$out/mut-$name-analysis.json" --skip time --skip vanilla \
    | sed "s/^/$name: /" | tee "$out/mut-$name-assess.txt" || true
}
mutate dip0 's/"dip": \{ "dist": "uniform", "avg": 0.3/"dip": { "dist": "uniform", "avg": 0/'
mutate hosts 's/"allowedVariants": \[[^]]*\]/"allowedVariants": ["limestone"]/'
mutate chance0 's/"surfaceBlockChance": 0.08/"surfaceBlockChance": 0/'
