# DEV-82 · CAD import architecture investigation

The smallest change that can unblock both A rectangles is to distinguish
proven presentation loss from possible boundary loss at the reader/adapter
boundary. Keep ACadSharp 3.8.60 and the existing explicit entity selection,
units and geometry checks for this first increment. An isolated experiment
reaches the unchanged snapshot and Core path for all four A selections
without repairs. The regular path still blocks all twelve originals.

The broader design should validate an explicitly scoped section. Resolve
which placed occurrences belong to the section before planarity, repairs,
approximation and material validation. Keep unlocated possible boundary loss
blocking for any selection it could affect. A separate finding concerns
approximated curves. The current pipeline can certify a polygonal hole
whose analytic source touches the outer boundary.

## Evidence and reproduction

Base `64b3faf` on `feat/DXF-Import`, Windows, .NET SDK 10.0.404. See the
[interim Inventor baseline](INVENTOR-BASELINE.md) for selections, thresholds
and references, the [Stage 1 report](README.md) for already verified controls
and historical readers, the [current contract](../../../docs/CAD_IMPORT.md)
and [DEV-82](https://linear.app/stephan-projects/issue/DEV-82/validierung-des-konturimports-unabhangige-fixtures-und-eigene-cad).

The [target architecture verification](TARGET_ARCHITECTURE.md) continues
this evidence with reader dependency controls, executable topology and
repair proofs, and the 23-file acceptance matrix.

The probe uses the real reader, raw adapter, placement and final derivation.
The experimental option repeats the same selection after separating the
identified notices in a copy of the immutable raw diagnostics. Each
counterfactual is marked `DIAGNOSTIC` in the capture. A second counterfactual
for D drops only specified SOLID source records and their entity-scoped
diagnostics. The exact strings and handles identify experiments on this
corpus. They are unsuitable as product eligibility rules.

The independent checker reads DXF group pairs directly, uses the official
[LibreDWG 0.14 Windows build](https://github.com/LibreDWG/libredwg/releases/expanded_assets/0.14)
for DWG, and uses closed-form rectangle mechanics. It checks all twelve
original hashes, the scoped DWG entity types and selected numeric fields,
the A snapshots and the control outcomes. The A comparison uses each
format's own stored line endpoints, the placement frame and the 60 × 40 mm
reference. It checks the full tensor, direction modulo 180°, signed section
moduli, hole count, provenance and deterministic repeat. DWG comparisons
of serialized scalars allow `1e-12` relative or absolute error for decoder
output. This resolution supports the inventory and A geometry comparison.
It cannot establish exact endpoint identity or small-gap intent.

Run from the repository root in PowerShell with Python 3.10+ and
`dwgread` 0.14 on PATH. The investigation uses no Python packages. All
captures and decoder logs stay in ignored private scratch storage.

```powershell
$stage = 'validation/investigations/cad-import-dev82'
$originals = 'C:/dev/Inventor-Testdateien'
$work = "$stage/bin/architecture"
dotnet restore "$stage/CadImportProbe.csproj"
dotnet build "$stage/CadImportProbe.csproj" -c Release --no-restore -m:1 -p:UseSharedCompilation=false
$probe = "$stage/bin/Release/net10.0/CadImportProbe.dll"
python "$stage/architecture-control.py" "$work/controls"
dotnet $probe $originals "$work/private-inventor" --isolate
dotnet $probe "$work/controls" "$work/control-results" --isolate
New-Item -ItemType Directory -Force "$work/private-dwg" | Out-Null
foreach ($file in (Get-ChildItem -LiteralPath $originals -Filter '*.dwg')) {
    $id = ($file.Name -split ' ')[0]
    dwgread -O JSON -o "$work/private-dwg/$id.json" $file.FullName *> "$work/private-dwg/$id.log"
    if ($LASTEXITCODE -ne 0) { throw "dwgread failed for $id" }
}
python "$stage/check-architecture.py" $originals "$work/private-inventor" "$work/control-results" "$work/private-dwg"
```

Omit `--isolate` to run only the original probe. The isolation run includes
116 unchanged baseline attempts, 40 additional diagnostic attempts and 17
separate control trials. Three standalone DXFs also exercise the regular
path for the closed rectangle, real gap and tangent ellipse. Existing ARC,
bulge, transforms, fit-only, resource and solver qualification were carried
forward at their original scope.

## From reader to refusal

**Shared cause.** `AcadSharpReader.Read` retains unknown entities and unknown
non-graphical objects. `CadReadLog.ReaderNotice` maps every reader warning,
error, unsupported and unimplemented event to
`ContourCompletenessUncertain` with an empty scope.
`CadExtraction.Extract` copies these diagnostics into `RawCadDocument`.
`SourceClassification.RawFindings` treats an unscoped loss as relevant
even with an explicit space and an explicit four-edge selection.
`CandidateRun.Derive` inherits that blocked state.
`SectionImportRun.Run` returns `CandidateBlocked` before region resolution,
physical approximation or the Core handoff. The final API does not consult
`CadReadStatus.Partial` directly. A partial read is useful for inventory
and preview, but the impact assigned to these notices makes it act like a
document-wide acceptance gate.

- **DXF, all six.** Nine of 192 reader notices carry this impact. Six refer
  to the two detail/section view-style objects and their subclasses, two to
  `CELLSTYLEMAP` and its subclass, and one to a nameless `STYLE` record.
  The byte-level check finds the three objects only in `OBJECTS`, each
  referenced from an owning dictionary by the inspected standard handle
  groups. The unnamed text style is in `TABLES` and has seven matching
  standard references, all `LTYPE` group 340. This can affect presentation
  and linetype glyphs. It does not erase the selected standalone LINE
  endpoints. The check covers standard 330–369 handle references in these
  files. Extended/private payloads and rule generalization remain outside
  that claim.
- **DWG, all six.** Both warnings identify saved unknown non-graphical
  detail and section view-style objects. LibreDWG reads each as an object
  owned by a dictionary that references it. It independently locates the
  selected entities in model space and agrees on their checked fields,
  including the C1 control points and knots. The reader lacks style payload
  semantics. There is no observed loss of the selected boundary records
  from those warnings. The older XRecord→SUN warning in Stage 1 is a
  different event and should get its own provenance proof if addressed.
- The reader can also report genuine graphical loss or silent value
  replacement. Retain the DXF inventory and required-field checks, DWG
  sentinel guards, unknown ownership, missing block/clip dependencies and
  omitted-diagnostic guards. A usable document is neither a proof of
  material completeness nor a reason to require a complete document.

The trace starts in [AcadSharpReader.cs](../../../src/SpanDraft.Import/Reader/AcadSharpReader.cs),
passes through [CadExtraction.cs](../../../src/SpanDraft.Import/Reader/CadExtraction.cs),
[SourceClassification.cs](../../../src/SpanDraft.Import/Topology/SourceClassification.cs)
and [CandidateRun.cs](../../../src/SpanDraft.Import/Topology/CandidateRun.cs),
and exits at [SectionImportRun.cs](../../../src/SpanDraft.Import/Topology/SectionImportRun.cs).

**D-specific cause.** D1's SOLID `848` is placed by INSERT `84F`. D2's
SOLIDs `1A2` and `1AE` are placed by `1B5`. LibreDWG independently
decodes the triangles and verifies the owner block for each occurrence.
`GeometryExtraction.Geometry` falls back to `RawUnsupported`.
`CadExtraction.ExtractEntity` reports `UnsupportedEntity` with
`GeometryUnavailable`. The placement refusal is
`SourceGeometryUnavailable`, and `SourceTopologyRun` rejects the explicit
exclusion as `InvalidClassification`. This yields `UnsupportedRelevance`,
`SourceUnavailable` and a space-scoped `SourceCompletenessUncertain` per
SOLID in addition to the invalid decision. There is geometry lost at the
adapter boundary for those occurrences, plus a missing way to resolve an
identified out-of-scope occurrence. The diagnosis here does not imply
SOLIDs are generally annotation. `CadExtraction` already recognizes
pictures referenced by DIMENSION and has an INSERT guard for those blocks.
These SOLIDs are drawing-role occurrences reached by plain INSERTs.
In A each encoding has twelve raw SOLIDs, ten in dimension pictures and
two in ordinary definitions. None is placed among the selected model-space
inventory. The current placement/scoping of uninstantiated definitions
already works for A. See [GeometryExtraction.cs](../../../src/SpanDraft.Import/Reader/GeometryExtraction.cs),
[Expansion.cs](../../../src/SpanDraft.Import/Placement/Expansion.cs) and
[SourceTopologyRun.cs](../../../src/SpanDraft.Import/Topology/SourceTopologyRun.cs).

## Per-file causality

In the table, a diagnostic result means an experiment with at least one
source gate isolated. A downstream `Verified` enum in those captures is
not an accepted import or release result. A–C have only the shared notice
gate in the selected closed cases, with B's C-profile exception as shown.

| File | Unchanged selected path | Result after isolating the shared notice gate and remaining cause |
| --- | --- | --- |
| A DXF | Nine unscoped notices. Both four-LINE candidates close. | Both reach Core. Four unchanged edges, no holes, no repairs or approximation. |
| A DWG | Two unscoped notices. Both candidates close. | Same outcome, independently checked against the DWG line records. |
| B DXF | Nine notices. The C has seven open chains. The separate plate with eccentric hole closes. | Plate reaches Core. Seven explicit line-end merges close the C graph, then `SectionRegions.LineArc` cannot prove separation of the adjacent ARC `171` and LINE `174`. |
| B DWG | Two notices. The C has five open chains. The separate plate closes. | Plate reaches Core. Five explicit line-end merges also get the C to Core. Join intent and mechanically faithful C geometry remain unproved. |
| C1 DXF | Nine notices. The ellipse and cubic control-point spline survive selection. | Snapshot and Core reached with one hole. Approximation uses 256 outer and 196 inner chords. Independent stored-spline shape and mechanics still need an oracle. |
| C1 DWG | Two notices. Same geometry types, including 74 spline controls and 78 knots independently decoded. | Same diagnostic topology. No fit-only issue in this file. |
| C2 DXF | Nine notices. Two full ellipses survive selection. | Snapshot and Core reached with one hole. 256 chords per ring. Area 101.306191343 mm² versus analytic 101.316363078 mm². |
| C2 DWG | Two notices. Both ellipses independently decoded. | Same diagnostic topology and rounded area. Single tolerance run only. |
| D1 DXF | Nine notices plus the identified nested SOLID. | Notice isolation alone still blocks. Removing that SOLID experimentally exposes two selectable regions among the three circles. The intended station and which ring is material remain undecided. |
| D1 DWG | Two notices plus the same nested SOLID. | Same structural outcome. No end-view material intent inferred from a visible circle or hatch alone. |
| D2 DXF | Nine notices plus two nested SOLIDs. Eight section lines close. | After separate SOLID isolation the 2:1 trial reaches Core with one hole and area 1075.2 mm². |
| D2 DWG | Two notices plus two nested SOLIDs and one open chain. | After SOLID isolation the open chain remains. An explicit merge of LINE `1B6` end into LINE `1B7` start gets to Core, also at 1075.2 mm². LibreDWG independently shows the stored X coordinates differ by roughly one binary64 step at this magnitude. HATCH `1C7` has an outer and inner path whose eight straight edges match the section lines within `1e-10` drawing units. This supports the indicated annulus and view choice. It does not settle a general repair or scale policy. |

For A both format pairs give area 2400 mm², principal moments 720000 and
320000 mm⁴ and principal moduli 24000 and 16000 mm³ on both sides. The
coordinate-aligned rectangle uses Y/Z. The rotated rectangle uses U/V and
has drawing-aligned `Iy=354192.485489`, `Iz=685807.514511`,
`Iyz=111838.580694` mm⁴ in the product convention. The result is a tight
causal isolation of the A blockade.

For B DXF, an isolated copy of the import assembly logged the failing edge
pair immediately before the `InvalidBoundary` throw inside
`SectionRegions.SelectRegion`. To reproduce, copy the import project and
its source directories into ignored scratch, add a log to that branch
printing `boundaries[i][a]`, `boundaries[i][b]` and `adjacent`, then build
and replace the import DLL in a **copy** of the probe output. Resolve source
IDs 15 and 18 through the capture. The common vertex was approximately
`(0.0364, 0.0036000000000000008)` m and the other line-end Y was
`0.0036` m. The projected/re-enclosed points make the second-root test
near the shared tangent indeterminate. `LineArc` accepts exact proved
tangency or a proved miss by the other root. It cannot certify this case
from the independently rounded coordinates. This is a conservative
representation refusal after the proposed joins. It is not proof of a
real crossing or grounds for increasing a tolerance. Verify source-local
correlation and arc invariants on a focused fixture before changing it.
The ARC 163 radial guard previously reported on a different file has a
different failure location. The line-end movements in the B DXF trial
span about `1.42e-14` to `9.95e-14` mm and all five DWG movements are
about `1.42e-14` mm. The D2 DWG movement is about `5.68e-14` drawing units.
See [SectionRegions.cs](../../../src/SpanDraft.Import/Topology/SectionRegions.cs)
and [SectionArcs.cs](../../../src/SpanDraft.Import/Topology/SectionArcs.cs).

## Independent controls and required checks

The generator authors group codes and geometry without ACadSharp's writer.
The codec reads the aggregate control drawing `Complete` even though it
contains unsupported SOLIDs. The probe constructs small named variants
using this decoded geometry. Removal, diagnostic injection, displacement
and modified support are explicit experiment inputs.

| Control | Observed result and implication |
| --- | --- |
| Four exact rectangle edges, with and without a text label inside | Both give 2400 mm². An admitted semantic annotation need not participate, even inside the footprint. |
| Missing edge or one real 0.5 µm endpoint gap | Both demand a decision with an open chain at the 10 µm contour approximation budget. Bounded approximation provides no join permission. |
| Missing scale confirmation | Selection waits even with a closed ring. Units govern section area and inertia by the second and fourth powers of length. |
| Same rectangle with a 10 × 10 mm hole vs explicitly excluding the inner loop | Both paths can finish today, with areas 2300 and 2400 mm². An outer ID alone cannot define complete material. A hole decision must be explicit or come from complete, unambiguous in-scope containment. |
| Same SOLID type inside the intended section and 100 mm farther away | Current instance exclusion fails for the inside graphic. A crop around the rectangle also blocks on the distant graphic, since its footprint is unavailable to the adapter. Quarantining the independently located distant occurrence in the diagnostic input preserves the area. A type-only skip would treat both occurrences the same. |
| Unlocated possible missing hole and unavailable selected edge | Both block despite explicit scope and scale. The former still has a closed visible boundary. This separates completeness from closure. |
| Late outer-ring choice plus disjoint self-crossing ring or elevated valid ring | The former blocks in `SelectRegion`, the latter in common plane proof. The same outer ring succeeds alone. The extra rings must be considered for scope and containment, but need not enter proof of the selected section once their exclusion is established. |
| Analytic ellipse touches, clears or crosses an outer straight edge | The touching and cleared cases both reach Core. The crossing control blocks with `BoundaryRelationshipUnproved`. Touch is an independent counterexample to using chord topology as source topology. |

For the touching case the inner ellipse has semiaxes 10 and 5 mm. Its
support contact with the outer edge `3x + 8y = 50` is exactly `(6,4)` mm
since `3(10 cos t) + 8(5 sin t) ≤ 50` with equality at
`(cos t, sin t) = (3/5, 4/5)`. The chord polygon has 128 segments with a
reported total bound of 4.518 µm. It leaves a positive polygonal gap at
the contact. The clear/cross cases move that edge by ±0.125 mm along X
and preserve closure. `SectionImportRun` checks the physical approximation
budget and runs `SectionRegions` on the generated metre rings.
`SectionContour` and `SectionGeometry` in Core validate the same delivered
representation. Neither step proves separation of the saved ellipse from
the outer edge. If the contract requires preserved source material topology,
this is an implementation gap and a false acceptance. The polygon and its
mechanical computation can themselves be valid. This distinction matters
before widening curve release. The standalone tangent DXF reproduces the
same geometry, numerical bounds and mechanics through the regular path.
See [SectionContour.cs](../../../src/SpanDraft.Core/Sections/Geometry/SectionContour.cs)
and [SectionGeometry.cs](../../../src/SpanDraft.Core/Sections/Geometry/SectionGeometry.cs).

## Assessment of responsibilities

| Current dependency | Assessment |
| --- | --- |
| Reader → raw inventory → placement | Keep one bounded immutable read and original field provenance. Record where a diagnostic occurred and what can be affected, separately from its severity. Preserve incomplete occurrences with stable identity. A reader does not know which section the user intends. |
| Placement → source classification and topology | `CadImportSession.Create` places all spaces before decisions. `SourceTopologyRun` can validate a spline and look for unsupported width, clip and placement effects before deciding whether the occurrence is excluded. Placement inventory and preview may be broad. Numeric evaluation and blocker propagation should be driven by the chosen scope. Needed ancestor transforms, xrefs and clips are part of that scope. |
| Classification and source graph → crop → candidate graph | The current crop can exclude supported curves with a proved spatial relation. It cannot settle an unsupported occurrence with no conservative bounds, and the source blocked flag survives later selection. Use space, occurrence IDs and anchored whole-entity crop to determine scope first. Candidate normalization and repair then need one connectivity graph. Retain the current source graph only where necessary for preview or evidence. |
| Candidate → plane and scale → approximation → region selection | The current frame and approximation budget include all remaining rings, and `OuterBoundarySource` is honored after checking all pairwise relations. Select an outer component and candidate holes before the final frame and physical approximation. A component should be bypassed only after disjoint scope or explicit exclusion of an identifiable occurrence. Early selection does not authorize discarding potential holes. A local frame should preserve drawing orientation when that orientation is part of the selected reference, as in A's 17° example. |
| Approximation and final import → Core | One representation proof should connect the admitted source to the delivered lines/arcs. Core keeps ownership of final section validity and mechanics. The exact primitive predicates in `SectionRegions` and Core partially overlap, but serve different entry points today. Share or remove the redundant output checks only after proving equivalent coverage. Core must retain validation for manually authored and persisted sections. A CAD-only witness or tolerance belongs outside Core. |

`SplineDefinition.PlaceSource` is currently called in source classification,
candidate indexing and curve derivation. Pass one validated selected-curve
definition forward when those stages are combined. Keep early placements
cached if preview requires them. Use a scoped view over that inventory for
final verification and charge the investigation and runtime budgets for all
work they still perform. Avoid an independent validity flag at each stage.
Report a source issue once with evidence and project it into the selection
result with the affected occurrence, rather than producing up to four
blockers for the same SOLID.

## Alternatives

Effort below is relative to the existing code and includes negative controls.
No option changes unsupported formats or resource limits by implication.

| Approach | Effort and components | Consequence |
| --- | --- | --- |
| Preserve the document gate and require clean exports | Low engineering effort and high recurring workflow cost. Existing reader and validation stay. | Export instructions might rescue A for one producer and configuration. They leave the twelve original inputs blocked and make presentation data a dependency of mechanics. Useful as an optional input workflow. |
| Broadly accept `Partial`, silence warning families or infer relevance from layer/type/name | Low initial effort, repeated maintenance in classification. | Both verified-outside and potentially relevant SOLIDs would receive the same treatment. An open contour might still be caught, while a lost hole yields a valid but incorrect solid section. Reject this design. |
| Bind proven presentation diagnostics at the adapter and keep the existing downstream contract for the first increment | Low to medium, depending on reader notification provenance. A touches reader, adapter and import regressions. | Unblocks A if scope qualification reproduces. B plate and C1/C2 should reach their later geometric gates. This is the smallest change and leaves D's occurrence and late-ring problems to the next increment. |
| Explicit, selection-first contract with a single loss assessment and geometry pass | Medium incremental effort across placement inventory, source topology, crop, candidate and final import. Core stays independent. | Removes the need to infer material intent from an entire sheet. Outside/unselected quantities stop changing the validation frame. It needs a clear distinction between selecting a crop, selecting complete boundary occurrences and confirming hole membership. |
| Replace the reader or add a runtime fallback | High effort across dependencies, field/placement normalization, version qualification, packaging and failure semantics. | Useful only for a demonstrated selected-geometry or ownership gap that the pinned reader cannot expose. A's edges and the checked DWG shapes are already decoded. A second reader cannot decide material intent or fix the downstream tangent and approximation issues. Keep LibreDWG as an independent test tool. |

Building a global geometry relevance engine for every unresolved record
would add more state and producer-specific cases. Favor explicit scope
and a short, evidence-based set of presentation/dependency classifications.

## Proposed import contract

1. **Read and inventory.** Return drawing spaces, placed-occurrence identities
   or the data to derive them, dimensional evidence, and typed diagnostics.
   Classify each issue as presentation-only, bound to an occurrence or
   dependency, or a possible loss whose scope is unknown. A failed
   framing, resource or read integrity check still stops the session.
   A partial document is eligible for selection.
2. **Confirm one section scope.** Choose the root space, use a crop to
   propose whole occurrences, and select an outer boundary together with
   its holes. Automatic hole collection is permitted only with complete
   inventories and clear containment within this scope. Known annotation
   can be excluded by its use and ownership, and an identified unsupported
   occurrence can be excluded with a reliable outside proof or an explicit
   decision when it can be located and understood. A bare anchor or a
   name does not locate a footprint. A possibly missing edge, hole or
   transform that can affect the scope still blocks. Explicit confirmation
   never turns an unlocated decoder loss into a known irrelevant object.
3. **Prove one selected geometry.** Apply the required placements and
   whole-element crop decisions, verify selected geometry and source
   dependencies, assemble the joint graph, require one plane and confirm
   physical scale. Retain exact primitives, the current evidence threshold
   for automatic endpoint identity, and explicit recorded repairs. Use
   directly proved local relationships or conservative curve enclosures
   to reject touching, crossing and uncertain selected boundaries. For an
   approximation, carry its existing piece bounds into the separation
   predicates, refining where beneficial and refusing unresolved topology.
   Positive clearance of unrelated pieces alone does not establish a
   valid shared junction or guarantee a simple source piece. Those facts
   need their existing analytic proof or an explicit eligibility limit.
   Use one physical deviation budget and keep repair displacement distinct.
4. **Validate and hand off.** Deliver one immutable metre outer ring and
   its holes with source IDs, scale, frame and bounds. Apply Core's ordinary
   geometry and mechanics validation before claiming a usable imported
   section. The neutral snapshot remains independent of CAD libraries.

For A, apply only step 1's narrow diagnostic change and reuse today's
explicit exclusions, topology, projection and Core handoff. Require
reader-side structured context or independently corroborated source record
identity, version and dependency type for the admitted events. A small
adapter bridge for the pinned version is acceptable if its scope is
proved and its failure mode remains conservative. Preserve the original
notices visibly. If reliable attribution cannot be established from the
pinned API and source evidence, obtain typed reader events or narrowly
improve the adapter/reader boundary before enabling that format. The
experiment's string matching is a replay mechanism, not this proof.

## Implementation order and acceptance

1. **A through unmodified public entry points.** Add a narrow adapter
   change and tests with one self-authored line rectangle per target
   encoding, including an independently authored or converted modern DWG.
   Replay both originals and both selections, all with confirmed mm and
   four original edges. Require a regular snapshot and successful Core
   validation, no repairs or curve approximation, full A geometry,
   provenance, tensor, axis and modulus checks at the baseline tolerances,
   and deterministic repeat. Keep true warning text and severity available.
   Negative controls must include a lost selected edge, a potentially
   lost hole despite a closed outer ring, an unlocated warning of matching
   severity, and a broken selected transform/ownership dependency. Use a
   genuine unknown graphical fixture for at least one of these, in addition
   to injected diagnostic cases. Missing scale and a real sub-tolerance gap
   remain refusals or pending decisions. Test versions/formats separately.
2. **Scoped occurrences and ordering.** Resolve selection and relevant
   failures in one place. Move the final frame and derivation after scope
   resolution. Reduce duplicate topology work and diagnostics once existing
   preview and test contracts have equivalents. The same outer rectangle
   must yield the same selected geometry, frame and mechanics when a
   disjoint bad ring, a different-plane ring and an out-of-scope unsupported
   occurrence are added. The same objects in the selected scope, a straddling
   object, an unknown block or clip inside it, and an undecided hole must
   not produce a verified section. Test nesting with a real hole and an
   island. Test stale occurrence IDs and decisions when crop or scale changes.
   Revisit both D2 files with hatch and view scale evidence, and D1 only for
   a positively identified cut view. No need to support SOLID as an import
   primitive simply to scope known graphical occurrences.
3. **Exact joins and arc boundary proof.** Qualify the B plate first using
   the independent rectangle-minus-disk result. Isolate B's tangent
   condition from its storage gaps. Compare a constructed exact tangent
   joint, the same joint at a translated origin, its real near-gap variant,
   and a second intersection near the join. Keep the existing rounded-angle
   controls. Use the independent D2 hatch/line endpoint evidence to test
   explicit repair, with a matching real-gap negative. Revisit ARC 163
   separately. Do not repair by proximity or relax a shared tolerance.
4. **Continuous-curve topology and mechanics.** Preserve C1/C2 as scoped
   candidates and gate their acceptance on the touching/cleared/crossing
   source controls and a separation proof coupled to approximation. Check
   source boundary topology at several tolerances. Apply the established
   C2 analytic oracle and a bounded stored-spline oracle for C1, with
   physical deviation and mechanical criteria declared before scoring.
   Fit-only remains a separate release decision.
5. **Release gate.** Reuse the established DEV-79–81 regressions, add
   product-path integration tests for each changed contract and close
   DEV-82 by format/version/geometry coverage. Complete CI before release
   or starting the import UI gate. Reader qualification and these
   diagnostic trials keep their narrower status.

## Critical self-review

- The intervention is deliberately narrow enough to establish necessity
  for A in this corpus. It removes specific notices only in experimental
  inputs. It does not establish a generally safe warning conversion rule.
  The binary decoder and ASCII inspection independently support the scope
  interpretation on the supplied exports. Neither audits all proprietary
  relationships or certifies every file of the same version.
- The private probe selects occurrences by recorded IDs. It measures the
  intended candidates with explicit scales and retains visible side
  effects as decisions or refusals. It does not test user interaction.
  D's removal trial withdraws entire SOLID definitions only after observing
  one occurrence for each in the test space. That is stronger than an
  occurrence exclusion and is deliberately confined to the experiment.
- B's joins and the D2 DWG join were diagnostic. The checks cannot
  distinguish every writer rounding effect from a real stored gap.
  B's DXF near-tangency result is a traced numeric refusal. A material
  error or a product arithmetic defect has not been proved there.
- C1/C2 numbers are a single-tolerance downstream observation. The ellipse
  touching case establishes a source-topology gap independently. This
  justifies keeping curve release separate from the A increment.
- The evidence and tooling are local. No original, pair-specific geometric
  dump or decoder capture belongs in the commit. The reports preserve
  only selected identifiers, derived results, independent controls and
  reproduction instructions. No product or test-gate change is required
  for this investigation.

## Local verification

The Release probe built without warnings. A fresh replay and the Python
checker passed, LibreDWG exited successfully on all six DWGs and all twelve
original hashes matched afterward. The existing `CadSectionImportTests`
passed all 26 tests. The repository diff and ignored-source checks passed.
This investigation is locally verified. CI and product acceptance remain
separate gates.
