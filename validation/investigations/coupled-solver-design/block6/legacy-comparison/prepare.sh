#!/bin/bash
# Usage: prepare.sh <baseline-copy> <final-copy> <evidence-dir>
# Inserts the scratch-only capture hooks and the corpus driver into two isolated source copies: the baseline a4e9d7f
# (git archive) and the final state (rsync of the worktree without bin, obj and .git). Never run it on a worktree.
set -euo pipefail
E=$3
for t in "$1" "$2"; do
  python3 - "$t/src/SpanDraft.Solver" <<'PY'
import sys
root = sys.argv[1] + '/'
for name, old, new in [
    ('EulerBernoulliBeamSolver.cs', '    public BeamSolution Solve(BeamModel beam)\n    {',
     '    public BeamSolution Solve(BeamModel beam) => LegacyCapture.Public(beam, SolveCore);\n\n    private BeamSolution SolveCore(BeamModel beam)\n    {'),
    ('Kernel/SolverKernel.cs', '    internal static BendingResult Solve(MechanicalInput input)\n    {',
     '    internal static BendingResult Solve(MechanicalInput input) => LegacyCapture.Kernel(input, SolveCore);\n\n    private static BendingResult SolveCore(MechanicalInput input)\n    {')]:
    s = open(root + name).read()
    if 'LegacyCapture' not in s:
        assert s.count(old) == 1, name
        open(root + name, 'w').write(s.replace(old, new))
PY
  cp "$E/LegacyCapture.cs" "$t/src/SpanDraft.Solver/Kernel/LegacyCapture.cs"
  mkdir -p "$t/validation/dotnet/LegacyDriver"
  cp "$E/LegacyDriver.csproj" "$t/validation/dotnet/LegacyDriver/LegacyDriver.csproj"
  cp "$E/LegacyDriver.Program.cs" "$t/validation/dotnet/LegacyDriver/Program.cs"
done
