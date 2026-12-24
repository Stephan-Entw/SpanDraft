# Run independent solver validation

See [VALIDATION.md](../docs/VALIDATION.md) for the comparison contract and
reviewed evidence. The standalone .NET validation solution and the
product solution build independently. Only reference regeneration
requires Python or the external solvers. This catalog primarily validates
historical scalar mechanics; the independent rational coupled oracle and
global certification tests are part of the product Numerics and Product
modules. See the [global bending evidence matrix](../docs/VALIDATION.md#global-bending-evidence).

## Acceptance against checked-in references

Run the complete product tests and the separate validation solution from
the repository root. On macOS, `./scripts/agent test` can replace the two
product commands. The agent's `verify validation` command reports whether
Core or Solver changes require the separate validation commands.

```sh
dotnet build SpanDraft.sln --configuration Release
dotnet test --solution SpanDraft.sln --configuration Release --no-build --no-restore
dotnet build validation/SpanDraft.Validation.sln --configuration Release
dotnet test --solution validation/SpanDraft.Validation.sln --configuration Release --no-build --no-restore
dotnet run --project validation/dotnet/SpanDraft.Validation.Runner --configuration Release --no-build -- compare \
  --report validation/results/local-run/acceptance.json
```

Use a fresh `compare` without `--actual` for acceptance. For diagnostic
comparison with `--actual`, the export must use the current public solver,
exact source hash, complete case catalog and current input hashes.
The runner returns nonzero for failed or incomplete applicable checks.
Relative deviation is JSON null for a zero reference.

The reviewed V14 native-field evidence is
[v14-native-fields.json](results/v14-native-fields.json). Its
[reproduction script](investigations/v14_native_fields.py) writes to
that fixed path, so run it in a separate checkout.

## Regenerate and review candidates

Use CPython 3.9.6 and the hashed dependency lock. Pandas is present for
IndeterminateBeam's import dependency.

```sh
python3 -m venv validation/python/.venv
validation/python/.venv/bin/python -m pip install pip==25.2
validation/python/.venv/bin/python -m pip install --require-hashes \
  -r validation/python/requirements.txt
validation/python/.venv/bin/python validation/python/generate_references.py \
  --output validation/results/local-run/references

dotnet run --project validation/dotnet/SpanDraft.Validation.Runner -- export \
  --output validation/results/local-run/spandraft.json
dotnet run --project validation/dotnet/SpanDraft.Validation.Runner -- compare \
  --references validation/results/local-run/references \
  --actual validation/results/local-run/spandraft.json \
  --report validation/results/local-run/acceptance.json

validation/python/.venv/bin/python validation/python/audit_references.py \
  --directory validation/results/local-run/references \
  --against validation/references \
  --report validation/results/local-run/reproduction.json
```

Use a fresh output directory per regeneration. `results/local-run/` is
ignored. The generator refuses to overwrite references or write into
`references/`. The audit compares reproduction ignoring generation
timestamps and calibrates external results against analytical cases.
The full generator returns 1 when it reproduces V14's historical
PARTIAL extraction metadata. Its references are still generated, and
the separate acceptance comparison applies the
[documented V14 exception](../docs/VALIDATION.md#current-acceptance).
The reproduction audit returns zero when reproduction and calibration match.

Review provenance, coverage, convergence and comparison results before
explicitly promoting candidates. Retain FAIL and PARTIAL evidence.

```sh
validation/python/.venv/bin/python validation/python/promote_references.py \
  --from validation/results/local-run/references --reviewed
git diff -- validation/references
```

Neither tests nor CI promote candidates. Promotion makes no commit.

## Layout

- `cases/` contains the neutral SI inputs used by every adapter.
- `references/` contains checked-in goldens with input hashes and provenance.
- `python/` contains independent adapters and reference tooling.
- `dotnet/` contains public solver comparisons, tests and the runner.
- `results/` contains reviewed reports and ignored local output.

## CAD reader investigation

[DEV-79](investigations/cad-readers/README.md) records the DXF/DWG reader decision and the standalone synthetic regression procedure. It runs separately from solver validation.

## CAD import investigation

[DEV-82](investigations/cad-import-dev82/README.md) holds the independent section references of the CAD import, and the [DXF-V2 replay](investigations/cad-import-dev82/DXF_V2_REPLAY.md) their results on the current section kernel. The original drawings are private and not part of the repository.
