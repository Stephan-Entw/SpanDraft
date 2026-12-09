set -euo pipefail
out=$1
scripts=$(cd "$(dirname "$0")" && pwd)
for v in reference pruning reuse combined; do
 dir="$out/$v"
 python3 "$scripts/cost.py" "$dir"
 (cd "$dir" && dotnet build Probe.csproj -c Release --no-restore --disable-build-servers -m:1 -nr:false -p:UseSharedCompilation=false --tl:off) >"$out/$v-cost-build.log" 2>&1
 for m in ordinary-14-scalar ordinary-14-coupled; do
  dotnet "$dir/bin/Release/net10.0/SpanDraft.Numerics.Tests.dll" perf "$out/$m-$v-cost.json" 3 6 "$m" 2>"$out/$m-$v-cost.txt"
 done
done
