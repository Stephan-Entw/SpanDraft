#!/bin/bash
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
root=$(mktemp -d /private/tmp/dev96-radial.XXXXXX)
echo "$root"
for variant in before after; do
  dir="$root/$variant"
  mkdir "$dir"
  git archive 442ebdf41327091abde245618955d7dcf5b9a40b | tar -x -C "$dir"
  cp validation/investigations/dev96-block2d-performance/{Program.cs,Probe.csproj} "$dir/"
  if [ "$variant" = after ]; then
    cp src/SpanDraft.Solver/Kernel/Stress/{AlgebraicBracket.cs,ContourSupport.cs} "$dir/src/SpanDraft.Solver/Kernel/Stress/"
  fi
  python3 - "$dir" <<'PY'
from pathlib import Path
import sys
p=Path(sys.argv[1])/'Probe.csproj'
p.write_text(p.read_text().replace('../src/','src/').replace('<OutputType>Exe</OutputType>','<OutputType>Exe</OutputType><EnableDefaultCompileItems>false</EnableDefaultCompileItems><DefineConstants>FULL_RESULTANTS;CURRENT</DefineConstants>').replace('<ItemGroup>','<ItemGroup><Compile Include="Program.cs" />',1))
PY
  (cd "$dir" && dotnet build Probe.csproj -c Release --disable-build-servers -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false --tl:off) >"$root/$variant-build.log" 2>&1
done
for model in ordinary-14-coupled ordinary-4-coupled ordinary-14-scalar; do
  for variant in before after after before; do
    out=$(mktemp "$root/$variant-$model.XXXXXX")
    rm "$out"
    dotnet "$root/$variant/bin/Release/net10.0/SpanDraft.Numerics.Tests.dll" perf "$out" 4 8 "$model"
  done
done

for variant in before after; do
  dir="$root/$variant"
  python3 - "$dir" <<'PY'
from pathlib import Path
import sys
p=Path(sys.argv[1])/'src/SpanDraft.Solver/Kernel/Stress/ContourSupport.cs'
s=p.read_text()
needle='    internal bool IsRadial'
i=s.index(needle)
s=s[:i]+'''    private static long brackets, rejected;
    static StressFiber() => AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        Console.Error.WriteLine($"radial brackets={brackets} rejected={rejected}");

'''+s[i:]
for needle in ['return AlgebraicBracket.Of(a, RadiusSquared', 'return AlgebraicBracket.Of(a, numerator']:
 if needle in s: s=s.replace(needle,'brackets++;\n        '+needle,1)
s=s.replace('            return null;\n        brackets++;','        {\n            rejected++;\n            return null;\n        }\n        brackets++;',1)
p.write_text(s)
PY
  (cd "$dir" && dotnet build Probe.csproj -c Release --no-restore --disable-build-servers -m:1 -nr:false -p:UseSharedCompilation=false --tl:off) >"$root/$variant-count-build.log" 2>&1
  for model in ordinary-14-coupled ordinary-4-coupled ordinary-14-scalar; do
    dotnet "$dir/bin/Release/net10.0/SpanDraft.Numerics.Tests.dll" accept "$root/$variant-count-$model.json" 0 1 "$model" 2>"$root/$variant-count-$model.txt"
  done
done
