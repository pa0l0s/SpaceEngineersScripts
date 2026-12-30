#!/bin/bash
# run.sh [path to Program.cs]: the tests of the laser link (ShipLaser + LaserLink.cs). Prints compile errors, failed tests and the summary line; exit code of dotnet test.
here="$(cd "$(dirname "$0")" && pwd -W)"
src=(); [ -n "$1" ] && src=("-p:Src=$(cygpath -aw "$1")")
out="$(dotnet test "$here/sim.csproj" -nologo -v quiet --logger "console;verbosity=minimal" "${src[@]}" 2>&1)"; code=$?
echo "$out" | grep -v "warning" | grep -v '^[[:space:]]*$'
exit $code
