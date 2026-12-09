#!/bin/bash
set -euo pipefail
repo=$(git rev-parse --show-toplevel)
scripts=$(cd "$(dirname "$0")" && pwd)
mkdir "${1:?Pass a new output directory}"
out=$(cd "$1" && pwd)
git -C "$repo" archive 814d6c1 | tar -x -C "$out"
cp "$repo/validation/investigations/dev96-block2d-performance/"{Program.cs,Probe.csproj} "$out/"
cp "$scripts/ResidualProbe.cs" "$out/"
cd "$out"
python3 - <<'PY'
from pathlib import Path
p=Path('Probe.csproj')
p.write_text(p.read_text().replace('../src/','src/').replace('<OutputType>Exe</OutputType>',
    '<OutputType>Exe</OutputType><EnableDefaultCompileItems>false</EnableDefaultCompileItems><DefineConstants>FULL_RESULTANTS;CURRENT</DefineConstants>')
    .replace('<ItemGroup>','<ItemGroup><Compile Include="Program.cs;ResidualProbe.cs" />',1))
p=Path('Program.cs')
s=p.read_text()
anchor='        // One result file per invocation.'
assert s.count(anchor)==1
p.write_text(s.replace(anchor,'''        if (args[0] == "residual")
        {
            var results = Cases().Where(s => s.Id.StartsWith("near-moment-")).ToDictionary(s => s.Id, s =>
            {
                var input = (ManualCompatibleInput)Adapt(s.Beam);
                return new[] { ResidualProbe.Run(input, false, false), ResidualProbe.Run(input, true, false),
                    ResidualProbe.Run(input, false, true) };
            });
            var baseBeam = Cases().Single(s => s.Id == "near-moment-52").Beam;
            var extra = Beam(baseBeam.Length.Meters, baseBeam.Segments, baseBeam.Supports,
                [..baseBeam.Loads, F(1, Math.ScaleB(1, -50))]);
            var control = (ManualCompatibleInput)Adapt(extra);
            results.Add("sub-ulp-net-load", new[] { ResidualProbe.Run(control, false, false),
                ResidualProbe.Run(control, true, false), ResidualProbe.Run(control, false, true) });
            File.WriteAllText(args[1], JsonSerializer.Serialize(results, Json));
            return 0;
        }
'''+anchor))
PY
dotnet build Probe.csproj -c Release --disable-build-servers -m:1 -nr:false -p:UseSharedCompilation=false -p:NuGetAudit=false --tl:off
dotnet bin/Release/net10.0/SpanDraft.Numerics.Tests.dll residual "$out/residual.json"
python3 "$scripts/check.py" "$out/residual.json"
