#!/bin/bash
set -euo pipefail
repo=$(git rev-parse --show-toplevel)
out=${1:?Pass a new output directory}
mkdir "$out"
out=$(cd "$out" && pwd)
git -C "$repo" archive 647a49a451ce93cbfcc35fddf8d3bc10e4e0c4b7 | tar -x -C "$out"
cp "$repo/validation/investigations/dev96-block2d-performance/"{Program.cs,Probe.csproj} "$out/"
cd "$out"
patch -s Program.cs "$repo/validation/investigations/dev96-accuracy-contract/diagnostic.patch"
python3 - <<'PY'
from pathlib import Path
p=Path('Probe.csproj')
s=p.read_text().replace('../src/','src/').replace('</PropertyGroup>','<DefineConstants>FULL_RESULTANTS;CURRENT</DefineConstants></PropertyGroup>').replace('<OutputType>Exe</OutputType>','<OutputType>Exe</OutputType><EnableDefaultCompileItems>false</EnableDefaultCompileItems>').replace('<ItemGroup>','<ItemGroup><Compile Include="Program.cs" />',1)
p.write_text(s)
PY
dotnet build Probe.csproj -c Release --disable-build-servers -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false --tl:off
dotnet bin/Release/net10.0/SpanDraft.Numerics.Tests.dll diagnostic "$out/diagnostic.json"
DEV96_DIAGNOSTIC="$out/diagnostic.json" python3 "$repo/validation/investigations/dev96-accuracy-contract/check.py"
