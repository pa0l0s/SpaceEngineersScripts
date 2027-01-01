#!/bin/bash
# run.sh [path to Program.cs]: the tests of LaserScout, built once and run in 4 processes side by side (JOBS=n for another number).
# Prints compile errors, failed tests and a summary line for each part; exit code 1 when a part failed or a test was left out.
here="$(cd "$(dirname "$0")" && pwd -W)"; jobs="${JOBS:-4}"
src=(); [ -n "$1" ] && src=("-p:Src=$(cygpath -aw "$1")")
out="$(dotnet build "$here/sim.csproj" -nologo -v quiet "${src[@]}" 2>&1)" || { echo "$out" | grep -v warning | grep -v '^[[:space:]]*$'; exit 1; }
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
# Every test method of Tests*.cs, dealt out in turn.
mapfile -t names < <(cd "$here" && grep -hoE '^public class \w+|^    public void \w+' Tests*.cs | awk '$2=="class"{c=$3} $2=="void"{print c"."$3}')
[ ${#names[@]} -gt 0 ] || { echo "no tests found"; exit 1; }
pids=()
for ((j = 0; j < jobs; j++)); do
  f=""; for ((i = j; i < ${#names[@]}; i += jobs)); do f="$f${f:+|}FullyQualifiedName=${names[i]}"; done
  [ -n "$f" ] || continue
  dotnet test "$here/sim.csproj" --no-build -nologo -v quiet --filter "$f" --logger "console;verbosity=minimal" --logger "trx;LogFileName=p$j.trx" --results-directory "$(cygpath -w "$tmp")" > "$tmp/$j.txt" 2>&1 &
  pids+=($!)
done
code=0; for p in "${pids[@]}"; do wait "$p" || code=1; done
cat "$tmp"/*.txt | grep -v warning | grep -v '^[[:space:]]*$' | grep -v 'sim.dll (.NETFramework\|Łączna liczba plików'
# A filter that matches nothing is no error for dotnet: every method must have a result.
for n in "${names[@]}"; do grep -qE "testName=\"$n[\"(]" "$tmp"/*.trx || { echo "not run: $n"; code=1; }; done
echo "results: $(cat "$tmp"/*.trx | grep -o '<UnitTestResult ' | wc -l), exit $code"
exit $code
