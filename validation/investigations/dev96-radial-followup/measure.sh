#!/bin/bash
set -euo pipefail
scripts=$(cd "$(dirname "$0")" && pwd)
cd "$(git rev-parse --show-toplevel)"
mkdir "${1:?Pass a new output directory}"
out=$(cd "$1" && pwd)
for variant in reference pruning reuse combined; do
  dir="$out/$variant"
  mkdir "$dir"
  rev=442ebdf
  case "$variant" in pruning|combined) rev=35d3092;; esac
  git archive "$rev" | tar -x -C "$dir"
  cp validation/investigations/dev96-block2d-performance/{Program.cs,Probe.csproj} "$dir/"
  case "$variant" in reuse|combined) python3 "$scripts/variants.py" "$dir" "$variant";; esac
  python3 - "$dir" <<'PY'
from pathlib import Path
import sys
p=Path(sys.argv[1])/'Probe.csproj'
p.write_text(p.read_text().replace('../src/','src/').replace('<OutputType>Exe</OutputType>','<OutputType>Exe</OutputType><EnableDefaultCompileItems>false</EnableDefaultCompileItems><DefineConstants>FULL_RESULTANTS;CURRENT</DefineConstants>').replace('<ItemGroup>','<ItemGroup><Compile Include="Program.cs" />',1))
PY
  (cd "$dir" && dotnet build Probe.csproj -c Release --disable-build-servers -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false --tl:off) >"$out/$variant-build.log" 2>&1
done
for model in ordinary-14-coupled ordinary-14-scalar ordinary-4-coupled; do
  for round in 1 2; do
    order="reference pruning reuse combined"
    if [ "$round" = 2 ]; then order="combined reuse pruning reference"; fi
    for variant in $order; do
      echo "$model $round $variant"
      dotnet "$out/$variant/bin/Release/net10.0/SpanDraft.Numerics.Tests.dll" perf "$out/$model-$variant-$round.json" 3 6 "$model"
    done
  done
done

bash "$scripts/cost.sh" "$out"
bash "$scripts/certificates.sh" "$out"
