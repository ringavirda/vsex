#!/usr/bin/env bash
# Prints the `filter` and `assemblies` of one part of the family mods' tests, as step outputs.
# Usage: test-part.sh <part>
#        test-part.sh --list [iiex|bbm]   the parts of one mod, or of both, as the step output `parts`, a JSON array
#
# A part takes the iiex test classes whose names start with one of its words, less those an earlier part takes;
# `rest` takes every class no other part does, and `bbm` the Bagge Blower's tests.
set -euo pipefail

parts=('ColdBlast' 'C' 'Sh' 'S' 'Be Br' 'B' 'P A' 'H I' 'J K L' 'D E F G' 'R' 'T')
root='FullyQualifiedName~IronIndustryExpanded.'
part="${1:?part}"

if [ "$part" = --list ]; then
  case "${2:-}" in
    '') names=("${parts[@]}" rest bbm) ;;
    iiex) names=("${parts[@]}" rest) ;;
    bbm) names=(bbm) ;;
    *) echo "test-part.sh: no mod '$2'" >&2; exit 2 ;;
  esac
  printf -v list ',"%s"' "${names[@]}"
  echo "parts=[${list#,}]"
  exit 0
fi

if [ "$part" = bbm ]; then
  echo 'filter=FullyQualifiedName~BaggeBlower.'
  echo 'assemblies=BaggeBlower\.Tests'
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
