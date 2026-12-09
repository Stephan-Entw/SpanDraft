#!/bin/bash
set -euo pipefail
repo=$(git rev-parse --show-toplevel)
base=647a49a451ce93cbfcc35fddf8d3bc10e4e0c4b7
out=${1:?Pass a new output directory}
mkdir "$out"
out=$(cd "$out" && pwd)
mkdir "$out/source"
git -C "$repo" archive "$base" | tar -x -C "$out/source"
cp "$repo/validation/investigations/dev96-block2d-performance/"{Program.cs,Probe.csproj} "$out/source/"
python3 "$repo/validation/investigations/dev96-engineering-profile/instrument.py" "$out/source"
cd "$out/source"
dotnet build Probe.csproj -c Release --disable-build-servers -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false --tl:off
for item in ordinary-14-coupled ordinary-4-coupled ordinary-14-scalar; do
  dotnet bin/Release/net10.0/SpanDraft.Numerics.Tests.dll perf "$out/$item.json" 2 5 "$item" 2>"$out/$item.profile"
done
