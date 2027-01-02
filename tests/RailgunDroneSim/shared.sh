#!/bin/bash
# shared.sh [new]: the tests of FiteBriteDrone with RailgunDrone, in parallel groups, about 5 minutes. Prints compile errors and only what differs from
# Shared/expected.txt (tests of what RailgunDrone does not have, or does otherwise on purpose): + fails and should not, - passes now. Exit code 1 then.
# new: writes that list anew, after every + has been looked at.
here="$(cd "$(dirname "$0")" && pwd)"; out="$(mktemp -d)"
if ! dotnet build "$(cygpath -aw "$here/Shared/shared.csproj")" -nologo -v quiet > "$out/build" 2>&1; then
  grep -v "warning" "$out/build" | sort -u; echo "build failed, no test was run"; exit 1
fi
t() { dotnet test "$(cygpath -aw "$here/Shared/shared.csproj")" --no-build -nologo -v quiet --logger "console;verbosity=minimal" --filter "$2" > "$out/$1.txt" 2>&1; }
groups=("TestsRadio" "TestsPilot" "TestsSupply" "TestsAboard" "TestsScreens TestsShip" "TestsFinal TestsRescue"); rest=""; i=0
for g in "${groups[@]}"; do
  i=$((i+1)); f=""; for c in $g; do f="$f|FullyQualifiedName~$c."; rest="$rest&FullyQualifiedName!~$c."; done
  t $i "${f#|}" &
done
t 0 "${rest#&}" & wait
cat "$out"/?.txt | grep -E '^(Powodzenie|Niepowodzenie|Passed|Failed)!'
if [ "$(cat "$out"/?.txt | grep -cE '^(Powodzenie|Niepowodzenie|Passed|Failed)!')" != 7 ]; then echo "a group did not finish: $out"; exit 1; fi
cat "$out"/?.txt | tr -d '\r' | sed -nE 's/^  (Niepowodzenie|Failed) (.*) \[[^]]*\]$/\2/p' | LC_ALL=C sort > "$out/failed"
if [ "$1" = new ]; then cp "$out/failed" "$here/Shared/expected.txt"; wc -l < "$out/failed"; exit; fi
LC_ALL=C comm -3 --output-delimiter=$'\t' "$out/failed" <(tr -d '\r' < "$here/Shared/expected.txt") | sed -E 's/^\t/- /; t; s/^/+ /' > "$out/diff"
cat "$out/diff"; [ ! -s "$out/diff" ]
