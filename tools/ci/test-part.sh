#!/usr/bin/env bash
# Prints the `filter` and `assemblies` of one part of the family mods' tests, as step outputs.
# Usage: test-part.sh <part>
#        test-part.sh --list [iiex|bbm|ppex|smex]   the parts of one mod, or of all, as the step output `parts`, a JSON array
#
# A part takes the iiex test classes whose names start with one of its words, less those an earlier part takes;
# `rest` takes every class no other part does. `bbm`, `ppex` and `smex` each take the tests of that mod.
set -euo pipefail

parts=('ColdBlast' 'C' 'Sh' 'S' 'Be Br' 'B' 'P A' 'H I' 'J K L' 'D E F G' 'R' 'T')
root='FullyQualifiedName~IronIndustryExpanded.'
part="${1:?part}"

if [ "$part" = --list ]; then
  case "${2:-}" in
    '') names=("${parts[@]}" rest bbm ppex smex) ;;
    iiex) names=("${parts[@]}" rest) ;;
    bbm|ppex|smex) names=("$2") ;;
    *) echo "test-part.sh: no mod '$2'" >&2; exit 2 ;;
  esac
  printf -v list ',"%s"' "${names[@]}"
  echo "parts=[${list#,}]"
  exit 0
fi

case "$part" in
  bbm) own=BaggeBlower ;;
  ppex) own=PipesAndPowerExpanded ;;
  smex) own=SteelmakingExpanded ;;
  *) own='' ;;
esac
if [ "$own" ]; then
  echo "filter=FullyQualifiedName~$own."
  echo "assemblies=$own\.Tests"
  exit 0
fi

taken=''
for p in "${parts[@]}" rest; do
  if [ "$p" = "$part" ]; then
    own="$root"
    if [ "$p" != rest ]; then
      own=''
      for word in $p; do own="$own|${root}Tests.$word"; done
      own="(${own#|})"
    fi
    echo "filter=$own$taken"
    echo 'assemblies=IronIndustryExpanded\.Tests'
    exit 0
  fi
  for word in $p; do taken="$taken&FullyQualifiedName!~IronIndustryExpanded.Tests.$word"; done
done
echo "test-part.sh: no part '$part'" >&2
exit 2
