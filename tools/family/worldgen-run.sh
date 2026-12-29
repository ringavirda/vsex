#!/usr/bin/env bash
# Runs the worldgen probe over ten seeds, each as a pair, the seed without iiex and then with it back to
# back on this machine, and analyses each as it finishes; a second run without iiex (seed-N-vanilla2) sets
# the noise the ore gate judges against, and a run of either kind already in OUT_DIR is reused; the seam
# pass's logged seconds over the run's CPU seconds decide the time gate:
# worldgen-run.sh OUT_DIR EXLIB_MOD LIVE_MOD IIEX_MOD [KEEP_DIR]
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo="$(cd "$here/../.." && pwd)"
out=$1 exlib=$2 live=$3 iiex=$4 keep=${5:-}
seeds=${SEEDS:-"1 2 3 4 5 6 7 8 9 10"}
port=42510
for seed in $seeds; do
  [[ -e "$out/analysis-$seed.json" ]] && continue
  for label in "seed-$seed-vanilla" "seed-$seed-vanilla2"; do
    compgen -G "$out/$label/probe-*.json" >/dev/null && continue
    python3 "$here/worldgen-drive.py" --repo "$repo" --mods "$exlib,$live" --seed "$seed" \
      --out "$out" --label "$label" --port $port
  done
  with=()
  [[ $seed == 1 && -n $keep ]] && with=(--keep "$keep")
  python3 "$here/worldgen-drive.py" --repo "$repo" --mods "$exlib,$live,$iiex" --seed "$seed" \
    --out "$out" --label "seed-$seed" --port $port --readings "${with[@]}"
  with_json=$(ls "$out"/seed-"$seed"/probe-*.json)
  base_json=$(ls "$out"/seed-"$seed"-vanilla/probe-*.json)
  base2_json=$(ls "$out"/seed-"$seed"-vanilla2/probe-*.json)
  python3 "$here/worldgen-probe.py" analyze "$with_json" --readings "$out/seed-$seed/readings.json" \
    --baseline "$base_json" --baseline2 "$base2_json" -o "$out/analysis-$seed.json"
  echo "seed $seed done at $(date +%H:%M:%S)"
done
