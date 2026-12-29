#!/usr/bin/env bash
# Prints the `filter` and `assemblies` of one part of the family mods' tests, as step outputs.
# Usage: test-part.sh <part>, a name of the matrix in .github/workflows/mods-tests.yml.
#
# A part takes the iiex test classes whose names start with one of its words, less those an earlier part takes;
# `rest` takes every class no other part does, and `bbm` the Bagge Blower's tests.
set -euo pipefail

parts=('ColdBlast' 'C' 'Sh' 'S' 'B' 'P A' 'H I J K L' 'D E F G' 'R T')
root='FullyQualifiedName~IronIndustryExpanded.'
part="${1:?part}"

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
