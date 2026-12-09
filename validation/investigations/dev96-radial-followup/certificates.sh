set -euo pipefail
out=$1
for variant in reference pruning reuse combined; do
  dir="$out/$variant"
  python3 - "$dir" <<'PY'
from pathlib import Path
import sys
p=Path(sys.argv[1])/'Program.cs'
s=p.read_text()
anchor='        // One result file per invocation.'
assert s.count(anchor)==1
p.write_text(s.replace(anchor,'''        if (args[0] == "certificates")
        {
            foreach (var scenario in Cases().Where(s => s.Id is "ordinary-14-scalar" or "ordinary-14-coupled"
                or "ordinary-4-coupled"))
            {
                var certificates = Solver.Solve(scenario.Beam).FindInstalledEngineeringExtrema()!;
                Console.WriteLine(scenario.Id);
                Console.WriteLine(certificates.Resultants);
                foreach (var stress in certificates.Stresses)
                    Console.WriteLine(stress);
            }
            return 0;
        }
'''+anchor))
PY
  (cd "$dir" && dotnet build Probe.csproj -c Release --no-restore --disable-build-servers -m:1 -nr:false -p:UseSharedCompilation=false --tl:off) >"$out/$variant-certificates-build.log" 2>&1
  LC_ALL=C dotnet "$dir/bin/Release/net10.0/SpanDraft.Numerics.Tests.dll" certificates >"$out/$variant-certificates.txt" 2>"$out/$variant-certificates-counters.txt"
  cmp "$out/reference-certificates.txt" "$out/$variant-certificates.txt"
done
