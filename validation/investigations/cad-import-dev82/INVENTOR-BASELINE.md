# DEV-82 Block 1 — Inventor baseline (work in progress)

## Comparison protocol fixed before scoring

Use stored source coordinates and entity topology, not nominal dimensions. Work in
millimetres after the selected view scale. Require exact entity identity, ring and
hole counts and explicit units/scale. For line and analytic-circle cases use an
absolute coordinate error at most 0.000001 mm and relative mechanics error at most
1e-8 (absolute 1e-9 mm² for area, 1e-8 mm⁴ for second moments, 1e-8 mm³ for
section moduli). For approximated contours the requested physical tolerance is
0.01 mm; an independently justified continuous error enclosure must be no greater
than this, and area and second moments must agree within 0.1%, centroid within
0.01 mm, section moduli within 0.2%, with convergence at 0.01, 0.005 and 0.0025 mm.
These are investigation thresholds, not a release contract. Near-zero tensor
components need an absolute scale-aware check; principal direction is scored only
when principal moments are distinguishable, using 0.01 degrees. Independent
reference uncertainty must be smaller than the applicable threshold. An unavailable
snapshot or reference is not a pass. Fixed point samples and agreement between two
readers do not establish a continuous error bound.

## Status and scope

**Incomplete baseline, no release assessment.** On 2026-12-04 the unchanged
product assemblies at `418aea7` (ACadSharp 3.8.60, .NET SDK 10.0.404,
Windows) read all 12 files as `Partial`. Each reached the final public derivation
entry point but every attempted selection was `Blocked`; no neutral snapshot or
Core mechanics was produced. Hence geometric errors, mechanics errors, axes,
convergence and determinism cannot be scored. A blocked run is not an accuracy
pass or an implementation defect. This report is an interim evidence package,
not completion of the requested Block 1.

The [manifest](INVENTOR-SHA256SUMS) contains all 12 original file hashes.
No originals or captures are committed. Every file reports AC1032 and stored
`$INSUNITS=4` (millimetres). All have a model space and two empty paper layouts
according to ezdxf on the six DXFs; the product reports the corresponding three
spaces in all twelve. The model spaces contain sheet graphics and views; being in
model space is not proof of material relevance. File-specific selections below
are investigative, not automatic layer rules.

## Reproduction

Build the [probe](Program.cs) against the checkout and pass original and scratch
directories as in the [stage 1 instructions](README.md#method-and-reproduction).
On this Windows sandbox the compiler server named pipe was denied; the successful
build used `dotnet build validation/investigations/cad-import-dev82/CadImportProbe.csproj -c Release --no-restore -m:1 -p:UseSharedCompilation=false`.
The initial restore succeeded with the cached packages. Run the resulting DLL with
the private input and private scratch output directory. Capture JSON contains CAD
geometry and metadata and must stay private. The probe tests each space, confirms
0.001 m/unit, and uses explicit per-file handle selections, excluding remaining
non-auxiliary entities. D2's section trial explicitly confirms 0.0005 m/unit,
consistent with its 2:1 view. The optional close-pair experiment proposes mutual
unique endpoint pairs within `1e-8` in candidate coordinates; it is an explicit
repair experiment, not evidence that the pairs are identical or permission for an
automatic repair. Some trials contain zero proposed repairs. No crop was tested;
selection is by entity classification. No tolerance sweep was performed.

For independent DXF inspection use ezdxf 1.4.3 and run
`python validation/investigations/cad-import-dev82/inventor-reference.py <private-input-directory>`.
Its closed-form arithmetic uses selected stored entities, not the product reader.
LibreDWG `dwgread` 0.14 decoded all six DWGs to private JSON with exit 0 and
`SUCCESS`; counts were inspected, not a complete coordinate-by-coordinate
comparison. Decoder success does not establish no information loss. The two
readers agreeing on counts is not a continuous geometry oracle, and the DXF
formulas below do not independently establish the DWG's full geometry or native
Inventor intent. DXF and DWG share a producer. No source was modified.

## Findings by source and selection

Each row applies separately to its DXF and DWG. Counts in parentheses are DXF /
DWG. All named selections reached `CandidateBlocked` without a snapshot. All
DXFs had 192 reader notices and all DWGs two; after these selections the source
reports nine / two `SourceCompletenessUncertain` findings for A–C. D1 has ten /
three and D2 eleven / four, including additional unsupported source effects.
DXF notices include unhandled detail/section view-style and cell-style records;
DWG notices identify unknown non-graphical detail and section view-style objects.
Their names alone do not prove all loss irrelevant. The refusal is consistent
with the current conservative contract; a scoped relevance mechanism is missing.

| Pair and selected entities (hex handles) | Observations and remaining work |
| --- | --- |
| A DXF, A DWG: `18F–192`, `370–373` | Two distinct 60 × 40 rectangles, one rotated 17°. Select each separately, exclude sheet and centre lines, confirm mm. No topology finding after selection; source completeness still blocks. Translation, rotation, axes and moduli are therefore unscored. |
| B DXF, B DWG: C `16F–182`; plate `183–187` | The excentric circle belongs to the separate rectangular plate, not the C. The C contains eight circular arcs and twelve lines, and the plate four lines and one circle. C has seven / five open-chain findings; experimental line endpoint joins reduce candidate findings to zero, while source completeness still blocks. Endpoint identity and resulting analytic arc validity remain unproved. Plate selection also blocks. |
| C1 DXF, C1 DWG: `16F–170` | One full ellipse and one cubic control-point spline, not two ellipses. DXF spline has 74 controls, 78 knots, no fit points or weights and flags 9. Its saved curve, topology and mechanical integral need a separately bounded independent oracle; an ideal inner ellipse is invalid as reference. |
| C2 DXF, C2 DWG: `16F–170` | Two concentric full ellipses; independent DXF values below. No snapshot or tolerance sweep, so mechanical convergence and continuous approximation bound remain untested. |
| D1 DXF, D1 DWG: exploratory `1BA–1BC` | Three visible concentric circles plus a hidden circle exist; the drawing also has a longitudinal view, dimensions, symbols and centre marks. The three-circle selection is exploratory, not a proven material region. Excluding a nested unsupported symbol yields `InvalidClassification`, `SourceUnavailable` and `UnsupportedRelevance`; source-completeness warnings also remain. Correct station and material/hole semantics require further evidence. |
| D2 DXF, D2 DWG: exploratory `1B6–1BD` | The hatched section is marked 2:1 and dimensions corroborate scale; eight visible lines form two rectangles. Confirm 0.0005 m per drawing unit and exclude other views and annotations. DXF has no candidate topology finding; DWG has one open chain, removed by one exploratory join. Nested unsupported section-symbol SOLIDs also produce two each of `InvalidClassification`, `SourceUnavailable` and `UnsupportedRelevance`. Hatch is auxiliary and does not by itself prove material semantics. |

The probe's classification attempt for unsupported symbol objects is itself
invalid; these observations must not be interpreted as proof that a supported
user decision exists. DWG pairing by handle is an investigative hypothesis,
not a complete independent verification of DWG coordinates. No confirmed new
product implementation bug is claimed. Missing scoped provenance and handling of
unsupported, demonstrably irrelevant annotations are functional gaps; the actual
refusals are contract-conformant. Missing numerical oracles and downstream results
are evidence gaps.

## Independent reference values

Values are based on the stored DXF and the entity selections above. Coordinates
are measured in mm, area in mm², second moments in mm⁴, section moduli in mm³.
Tensor signs depend on convention; the formula script prints the signed product
integral `∫(x-cx)(y-cy)dA`. Comparisons must align frame and sign convention.

* A: each rectangle is 60 × 40, area 2400, centroid at its centre, principal
  moments 720000 and 320000, principal section moduli 24000 and 16000. The
  actual rotated direction is 17° from drawing X. Selection-local translation
  must be accounted for before comparing centroids.
* B plate: 60 × 40, circle radius 2.5 at (8, 4) from the lower left. Area
  2380.365045915; centroid (30.181471741, 20.131979448); Iy 314901.309572,
  Iz 710387.612442, product integral -6968.514867. The C section has outer
  40 × 75, nominal wall 1.6 and radii 3.6/2; its actual stored arcs and
  connections still need independent integration and closure bounds.
* C2: semi-axes (40,25) and (39.5,24.5); area 101.316363078, Iy
  34642.391279, Iz 70739.290868, product zero, centroid at common centre,
  Wy 1385.695651 and Wz 1768.482272. These are exact ellipse formulas applied
  to decoded DXF values, not evidence that the approximation meets tolerance.
* D2: after 2:1 correction, rectangles 50 × 40 and 34 × 27.2; conditional on
  the indicated section representing the rectangular annulus, area 1075.2,
  centred centroid (25,20), Iy 209649.664, Iz 327577.6 and product zero.
  The hatch's actual loop semantics and the selected view must still be checked.

## Priorities, existing controls and self-review

1. **High — provenance:** use the existing stage 1 unscoped-warning and
   irrelevant/relevant-object controls as minimal reproductions. Establish
   object-specific relevance and negative controls for relevant and unlocatable
   loss before proposing any product change. Do not blanket-suppress notices.
2. **High — B joins:** isolate an independently authored line/arc junction with
   the observed near-endpoint representation, a genuine gap and an exact shared
   point. The current repair experiment alone proves neither identity nor safe
   normalization. Reuse the existing rounded-arc controls in the stage 1 report.
3. **High — source evidence:** independently verify DWG coordinates and loss;
   establish C1's saved spline continuous-curve and integral bounds. Validate D1
   material station and D2 hatch boundaries and view scale before scoring.
4. **Medium — mechanics:** after safe passage through the unchanged or separately
   reviewed pipeline, run A axes, B moments, and C2 tolerance convergence with
   continuous bounds, plus independent C1 and section modulus references. Test
   crop, scale changes and deterministic repeatability. Do not infer success
   from this blocked baseline.

The minimal new cases requested for confirmed observations have **not** been
created here; the existing controls above are prior evidence, not equivalent new
minimizations. B C-profile and C1 mechanics, D1 section semantics, full DWG
reference verification, crop, C2 convergence and full mechanical comparisons
remain open. The selected-handle probe is a reproducible diagnostic, not a complete
simulation of all plausible user decisions. Recheck all hashes after any future
runs, and do not treat this interim report as Block 1 completion.

## Local verification of this interim package

The probe and product dependencies built in Release without warnings using
single-process MSBuild and direct compilation. The selected-input probe ran to
completion on all twelve files; the independent formula script ran successfully.
All twelve original hashes matched the manifest again after the runs. Python
syntax compilation and the working-tree diff whitespace check passed. The
repository `scripts/agent verify` wrapper could not start: Git Bash failed to
create its MSYS named object with access denied. Its diff checks and an equivalent
PowerShell ignored-source scan were run separately and passed. The relevant test
project built in Release, but the attempted `CadSectionImportTests` run executed
zero tests: Microsoft Testing Platform could not connect its named pipe due to
access denial. This is a blocked test, not a pass. No CI was run. The independent
formula script provides no formal rounding-error enclosure and the C2 analytical
claim assumes the decoded full ellipse parameters and axes are valid.
