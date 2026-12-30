#!/bin/bash
# run.sh [path to Program.cs]: the tests of src/TrafficControl. Prints compile errors, failed tests and the summary line; exit code of dotnet test.
# Without an argument it runs twice: first the laser tests on a copy of the script with RepairAsk off (obj/norepair, not in git), then everything on the script as it is.
here="$(cd "$(dirname "$0")" && pwd -W)"
run() {
    out="$(dotnet test "$here/sim.csproj" -nologo -v quiet --logger "console;verbosity=minimal" "$@" 2>&1)"; code=$?
    echo "$out" | grep -v ": warning " | grep -v '^[[:space:]]*$'
    return $code
}
if [ -n "$1" ]; then run "-p:Src=$(cygpath -aw "$1")"; exit $?; fi
tmp="$here/obj/norepair"
rm -rf "$tmp"; mkdir -p "$tmp/TrafficControl" "$tmp/Modules"
cp "$here/../../src/TrafficControl/Program.cs" "$here/../../src/TrafficControl/TrafficControl.csproj" "$tmp/TrafficControl/"
cp "$here"/../../src/Modules/*.cs "$tmp/Modules/"
sed -i 's/static readonly bool RepairAsk = true;/static readonly bool RepairAsk = false;/' "$tmp/Modules/Service.cs"
grep -q 'static readonly bool RepairAsk = false;' "$tmp/Modules/Service.cs" || { echo "run.sh: RepairAsk not found in Service.cs"; exit 1; }
echo "--- RepairAsk off: the laser base end"
run "-p:Src=$(cygpath -aw "$tmp/TrafficControl/Program.cs")" --filter "FullyQualifiedName~LaserBaseEnd"; first=$?
echo "--- the script as it is"
run; second=$?
exit $((first > second ? first : second))
