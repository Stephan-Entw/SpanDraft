# DEV-82 · Experimental verification of the target architecture

Base `f813e13`. The [causal investigation](ARCHITECTURE.md) remains the
record of the unchanged import outcomes. This continuation tests provenance,
preserved topology and controlled repairs. Commit scope is investigation only.

**Recommendation.** Keep one reader. Establish dependency completeness for
the selected occurrences before admitting any presentation loss. Prepare
one explicit outer ring and its holes, then use one conversion pass that
proves a topology-preserving approximation. Keep Core as the final verifier
of the delivered CAD-independent geometry. Start with line-only ASCII DXF.
Treat each other encoding and geometry family as a separate vertical gate.

## 1. Reader provenance

The public API probe read the 12 Inventor exports and 11 historical files
with ACadSharp 3.8.60 and verified both manifests. No private captures are
published. `NotificationEventArgs` has only `Message`, `NotificationType`
and `Exception`. Every observed callback sender was a reader, never
the subject. After reading, `CadDocument.TryGetCadObject`, the root and
extension dictionaries, block/entity inventories, `Owner`, `Reactors`,
dictionary entries and typed references recover some structural context.
A recovered handle identifies a built object and should be correlated with
source identity where available. It cannot bind an unscoped event by itself.
An `UnknownNonGraphicalObject` exposes its class and common object fields
but does not preserve arbitrary outgoing payload references in the probe.

| Encoding | Verified observations | Consequence |
| --- | --- | --- |
| ASCII DXF | A's retained placeholders `69` and `6B` have their expected dictionary parents. The separate group-code inventory established the standard reference uses of these styles, the cell-style object and the unnamed text style. The synthetic pair below has identical **loss** events for two distinct dependency paths. A known wrong-type filter also decodes with no notices. | Public object inspection plus sparse source records already available at the DXF adapter can establish a narrow dependency proof. Event-to-record binding in general is unproved. A present dictionary is insufficient clipping evidence. |
| Binary DXF | The independently encoded same-class and wrong-type controls give the same graph and outcomes. Transcoded private A matches the ASCII severity census and placeholder handle/owner census. The independently transcoded historical rectangle reads `Complete`. This was a modern control encoding and did not requalify binary R12. | Reuse the same graph rules, with binary record boundaries and identity. Recognized record context still needs proof independent of the number and order of events. |
| DWG | Both named styles survive on A and the other healthy Inventor files. The historical XRecord warning contains two decimal handles in prose, but the independently decoded XRecord→SUN relation is the evidence for its meaning. The independently authored R2000 control conversions retain the intended dictionary slot edges per LibreDWG. All three are refused by ACadSharp with `EndOfStreamException`, before a usable public object graph. The public ODA modern fixture decodes successfully. | The healthy corpus proves partial style ownership recovery. A successfully decoded DWG with the controlled unknown dependency remains a qualification gap. Failure of the generated R2000 controls proves rejection of those files only. It does not show that the public DWG graph detects an unknown filter in a usable document. |

### Same class, different dependency

`reader-controls.py` authors a model-space INSERT of a four-line block.
The same unknown class is either in a root display entry with a reference
to a text style, or in the selected INSERT extension chain
`ACAD_FILTER → SPATIAL` with an outward group-340 reference to a LINE.
That second object deliberately cannot supply a valid clipping filter.
The source record proves the two different references. The public
object graph exposes the incoming dictionary paths in both ASCII and
binary, but does not expose the unknown objects' group-340 targets. The
three loss events are identical. An informational notice contains the
different group value as text. It still provides no structured source link.

Removing only the style-message diagnostics in the isolation harness
allows **both** variants to yield the same four-edge snapshot. The root
case is a positive control for an independently authored display-only
relationship. It is not evidence that arbitrary root entries are safe.
The selected-clip case is a false acceptance under that ablation. The
known XRecord placed at the same clip slot retains its outgoing LINE
reference and verifies through the normal adapter path with `Complete`
and zero notices, in both DXF encodings. In
[`GeometryExtraction.Clipping`](../../../src/SpanDraft.Import/Reader/GeometryExtraction.cs),
`Insert.SpatialFilter == null` plus a non-null extension dictionary means
“no clip”. A present `SPATIAL` entry resolving to the wrong class is therefore
erased as a dependency. **Check declared geometry-bearing slots before
reclassifying any reader notices.** Continue to distinguish absent,
resolved, missing target and wrong target. Graph traversal must cover
declared references, including unresolved ones, and keep source identity
separate from any replacement reader handle.

### Minimal upstream experiment

Keep the existing event and add optional immutable context to its args,
with an overload that preserves the current constructor. Carry the
existing context through builder forwarding. The first proposed slice is
the unknown-object and reference-resolution paths, plus a DXF table-entry
notice where identity is lost. No context means reconstruction from reliable
source evidence or a conservative unresolved classification.

```text
ReadNoticeContext {
    reason: UnsupportedRecord | RecordReadFailed | ReferenceUnresolved
    subject: { section, sourceRecordPosition?, storedHandle?, classOrType }
    ownerHandle?
    reference?: { roleOrGroup, storedTargetHandle, expectedType? }
}
```

In the pinned [DXF object reader](https://raw.githubusercontent.com/DomCR/ACadSharp/3a6bc59164f23529a4367a204c22710e821ea4df/src/ACadSharp/IO/DXF/DxfStreamReader/DxfObjectsSectionReader.cs),
the first unknown notification precedes reading common codes. Capture the
record start and bind buffered messages on leaving that record. Even
without a CLASS or handle, preserve the section and original record token.
In the pinned [DWG object reader](https://raw.githubusercontent.com/DomCR/ACadSharp/3a6bc59164f23529a4367a204c22710e821ea4df/src/ACadSharp/IO/DWG/DwgStreamReaders/DwgObjectReader.cs),
the handle queue and object map already know the source handle and offset.
Pass them on both the unlisted-class notification and its failure path.
In reference resolution, report the owner and requested target before
discarding the failed link. Format-local offsets need a documented unit,
since a DWG object offset is not a file byte address. A bounded list of
unresolved known links can travel with the object result. For opaque payload
refs use “unavailable”, with no assertion of an empty reference set.

Upstream suitability is **plausible**. The change describes parser facts,
does not affect the geometry API or expose SpanDraft terminology, and needs
an ASCII/binary sibling test plus DWG failure and forward-binding tests.
Keep classified impact in the SpanDraft adapter. Prototype the patch
against the pinned source as part of the reader slice only if source record
evidence cannot close that slice. No fork was compiled in this investigation.
A persistent fork adds repeat qualification, packaging and maintenance.
The pinned [MIT license](https://raw.githubusercontent.com/DomCR/ACadSharp/3a6bc59164f23529a4367a204c22710e821ea4df/LICENSE)
permits modification and redistribution with the required notice. DEV-81's
dependency record also identifies the embedded dependency notice. Keep the
independent GNU LibreDWG CLI test-only.

## 2. Topology and repair

[`KernelProbe`](kernel/Program.cs) compiles the existing import sources in
an isolated executable. It reads the same four C files and uses the existing
`BoundedVector`, `SplineDefinition.PlaceSource`, `Bezier`, homogeneous
`Blend` and conic placement bounds. It encloses every C1 Bézier control at
the original span and its first dyadic halves. The exact reference checks
2,565 scalar enclosures per C1 and 18 per C2. No enclosure was violated.
This tests actual reusable numeric primitives. The topology proof itself
is a separate small rational reference, not a shipping interval port.

[`topology-proof.py`](topology-proof.py) adopts the same positive-weight
convex-hull and subdivision ideas as the existing spline derivation.
For these planar full ellipses it constructs exact rational quarters from
the placed center and both basis vectors. That representation is new.
The current conic (M h^2/8) bound certifies a chord error by itself.
It can enclose an arc in an inflated capsule, but an independent capsule
for every piece cannot prove exact shared endpoints or tangential clearance.
Rational quarters give a reusable hull and exact cardinal joins for this
family. Arbitrary arc sweeps and OCS/affine uncertainty require an additional
bounded representation proof. Exact circular arcs should remain exact in
output when the handoff can preserve their support and sweep.

### Why a passing certificate preserves topology

1. A strictly monotone projection for each source piece follows from a
   nonconstant ordered list of projected Bernstein controls with positive
   weights. It rules out a self-intersection inside a single certified
   piece. Subdivision then finds self-intersections between different parts
   by testing nonadjacent pairs.
2. The convex hull contains both the curve and its chord. Axis-aligned
   bounds and a separating projection prove strict disjointness of
   nonadjacent hulls. For consecutive pieces, one line through their
   shared endpoint strictly separates every other control on the two
   sides. This allows a smooth tangent with opposite outgoing directions
   and prevents a second intersection. A shared endpoint alone proves
   neither fact.
3. Linear homotopy from each curve to its endpoint chord stays in its
   hull and keeps the monotone projection. Thus the whole closed chain
   and its disjoint rings remain simple through conversion. The exact
   containment calculation on chords transfers back to source rings.
   The deviation bound is separate. The convex hull lies within the
   requested distance of the finite chord and the projected path covers
   the chord, bounding both directions of geometric distance.
4. Failed predicates cause only the involved pieces to subdivide. Work
   and depth are bounded. Exhaustion yields `unproved`, never acceptance.
   Coincident curves, interior stationary points, cusps and narrow tangent
   configurations can exhaust sufficient predicates even on valid geometry.
   Exact intersection witnesses can improve the diagnosis independently.

| Independent case | Outcome |
| --- | --- |
| Touching ellipse from the prior counterexample | Unproved and therefore rejected. The exact support contact is (6,4) mm, also a dyadic boundary of a rational quarter. The old polygon path had accepted it. |
| Cleared and crossing versions | Cleared proved with one hole. Crossing unproved and rejected. The known analytic crossing and exact touch distinguish the oracle even though the bounded prototype returns the same conservative refusal. |
| Cubic positive rational control and exact tangent line join | Proved. A separate cubic with an interior self-crossing at parameters 1/4 and 3/4 is rejected. Another cubic has an extra intersection with the adjacent straight closure at parameter 1/2 and is rejected. |
| Thin wall and nesting | Concentric ellipses with a 1 µm semiaxis difference at a 10 µm request required local refinement to 406 pieces per ring. Nested line rings preserved two holes and the separate material island. |
| C1 DXF and DWG | Both saved planar control splines and outer ellipses certified as disjoint simple nested rings at 10 µm. Each uses 240 outer and 404 inner proof pieces, after 7 passes and 7,643 broad-phase candidate comparisons. |
| C2 DXF and DWG | Both saved full ellipse pairs certified as nested. Each uses 240 and 238 proof pieces, 7 passes and 2,780 comparisons. |

The measured exact Python runtime was roughly 0.6 s per C1 and 0.12 s per
C2 on this Windows run. The sweep of active boxes avoids scanning all pairs
on these inputs, but worst-case overlap remains quadratic. Limit active
pieces, pair tests, subdivision depth and retained data. Cancel between
work items. A bounded production implementation still needs correlated
endpoint certificates, interval-predicate tests and a measured budget at
scale. Full-ellipse interpretation, unit weights and these particular
placement frames are part of the verified C scope. Neither this run nor
pointwise convergence certifies mechanical error on C1 or C2.

### Controlled repairs

Keep three different quantities. **Numerical error** encloses evaluation
and coordinate conversion of the same geometry. **Repair displacement**
bounds a consciously changed source curve against its pre-edit curve.
**Approximation deviation** bounds conversion of that prepared geometry
to the final representation. Numerical uncertainty may make a repair
unprovable. No amount of approximation tolerance authorizes an edit.

[`repair-proof.py`](repair-proof.py) consumes the earlier selected chains.
It explicitly confirms a laboratory cap of 0.0001 mm in physical units.
The value tests independence from the 0.01 mm approximation request and
does not propose a product default. Line edits retain both old and new
endpoints and bound displacement of all intermediate points by convexity.
For B only, replace the near-cardinal angle endpoints with the corresponding
exact cardinal angle values, preserving the support and directed quarter.
The maximum continuous positional edit is bounded by the radius times the
maximum lifted endpoint-angle change, using a rational enclosure of π
relative to the captured raw radians. Attribute DXF decimal-to-binary angle
conversion to the numerical budget of a shipping path. Construct joints
on the circle and move LINEs to those joints. Validate the entire repaired
ring and check the remaining line–circle root analytically near each join.

| Case | Result of the proposed edit |
| --- | --- |
| B C-section DXF and DWG | Upper bounds about `1.05e-13` and `1.98e-14` mm. Both repaired source rings prove simple, with 164 proof pieces each and no second adjacent intersection. The old DXF failure was on independently represented projected coordinates. This corroborates a correlated quarter representation, not blanket snapping or acceptance of the old projected predicates. |
| D2 DXF and DWG | Bounds 0 and `2.84e-14` mm physical at 2:1, respectively. Both repaired line-ring pairs pass strict containment and exact signed area agrees with 1075.2 mm². |
| Historically reported ARC 163 | The raw DXF stores a cardinal 90°–180° arc. Exact source decimal center/radius give exact radial incidence. Independently rounding the Y coordinate reproduces a nonzero radial residual of about `4.44e-16` mm in the source frame. This differs from the earlier final metre-frame residual. Treat correlated evaluation or representation as numerical work. This single arc proof does not qualify the other repairs and whole historical profile. |
| Historical 8080 and rounded-angle controls | The minimax translation of the ten distinct stored elevations to a common horizontal plane is `5.1e-11` drawing units. A small displacement at assumed units does not admit a plane reconciliation or confirm the intended material. The radius-10 rounded-angle control has a gap of about 0.000698 mm, above the experiment's edit cap and below the chord budget. |
| Negative and positive controls | An explicitly moved real 0.05 µm gap closes and fully validates with the 0.1 µm repair cap. A 0.5 µm edit fails that cap despite fitting within 10 µm. An exactly tangent line has no second circle root. A near-tangent intruding line does, and cannot pass just because its endpoint move fits a cap. |

A repair decision should carry document revision, occurrence and endpoint
IDs, original and proposed primitive parameters, chosen method, confirmed
scale, and its own physical cap. Verify the entire set atomically, including
noncollapse, endpoint degree, sweep, coplanarity, intersections, containment
and Core validity, then report actual displacement and any inserted edges.
Known analytic primitives with explicit bounded trimming or source-local
endpoint edits suffice for the first repair slice. Arbitrary arc refits,
plane projection and batches of bridging edges need their own qualified
contracts. A change to scale, source revision, or the involved selection
invalidates the associated confirmation. A user-confirmed bounded design
edit needs no proof that formerly distinct points were mathematically equal.

## 3. Target pipeline and removals

Use the four responsibilities below as data contracts. They need no new
assembly, generalized workflow engine, or reader-neutral UI object hierarchy.
`PrepareSection` may retain and reuse placement by session/revision rather
than immediately replacing the existing shared placement cache.

```text
Read(source, format) → Inventory(revision, spaces, entities, dependency records, issues)
PrepareSection(inventory, decisions) → NeedsDecision | Refused | PreparedSection
ConvertSection(prepared, precisionBudget) → Refused | SectionSnapshot + Evidence
ValidateAndMeasure(sectionGeometry) → Core result or geometric refusal
```

- **Reader/adapter.** `RawCadDocument` remains the immutable inventory. A
  record carries source identity before assignment of raw or placed IDs.
  Keep the graph of geometry-bearing references and their declared
  resolution state. Keep one issue per fact with subject or unknown scope,
  plus the original diagnostic for inspection. Technical failure, cancellation
  and resource limits still prevent a usable result. Impact is evaluated
  against the chosen section and its dependencies.
- **Preparation and selection.** Use placement for lightweight preview and
  conservative bounds. `Decisions` refers only to the same immutable
  revision, space, structural INSERT occurrence IDs and directed source
  endpoint IDs. A crop proposes whole occurrences. Explicit outer and hole
  membership or a proved unambiguous in-scope hierarchy is required. A
  user may identify independent unselected occurrences, while possibly
  missing geometry remains unresolved. Resolve relevant INSERT paths,
  scale, plane, repairs and unit evidence. Build one selected joint graph.
  `PreparedSection` contains ordered prepared primitive chains, a local
  correlated geometry representation, the common frame, confirmed metres
  per unit, source IDs, actual repair edits and accepted scope evidence.
- **Conversion.** Consume each unique prepared definition once per revision
  and conversion request. Emit exact primitives where supported. For
  approximated primitives, refine the same pieces for geometric error
  and topology. Verify source-to-output correspondence, the selected
  hierarchy, and final projection/scale rounding against the requested
  physical bound. Shared endpoint identity survives conversion and is
  unrelated to serialization indices. Valid prepared geometry can still
  refuse if output precision is insufficient. Core gets only the existing
  ordered CAD-independent line/arc geometry and tolerance metadata.
- **Core.** The application bridge constructs Core `SectionContour` and
  `SectionGeometry`, then asks the existing `ContourSectionDefinition`
  for mechanics. Preserve the final simple-contour and hole checks for all
  Core callers. The bridge publishes a usable section only after Core
  accepts. CAD record and repair provenance is separate from the core
  geometry. No CAD types or interval dependencies enter Core.

The later UI can render approximate preview from inventory or preparation,
highlight issue scope and show changed endpoints, scale and displacement.
Preview points must not become decision IDs. Use one immutable decision
object with revision-aware cancellation and stable occurrence IDs when
re-preparing. Source omissions, ambiguity and a refused conversion have
separate presentation states. Preserve broad inventory for selection without
requiring every displayed object to undergo final geometric verification.

| Existing components and repeated work | Proposed change and preserved contract |
| --- | --- |
| `AcadSharpReader`, `CadReadLog.ReaderNotice`, `DxfSource`, `CadExtraction`, `GeometryExtraction.Clipping` | Keep one bounded read and source inventory. Add typed dependency evidence and absent vs broken slot handling. Replace “all warning classes become unscoped loss” for proved presentation cases only. Keep fatal and unknown-impact paths. |
| `CadImportSession.Create`, `CadPlacement`, `Expansion` | Retain transforms and stable occurrence IDs. Reuse broad cached placement for preview if useful. Defer selected spline validation and selected geometric effects until the scope is resolved. Preserve budgets and all ancestor dependencies. |
| `SourceTopologyRun.Graph` and `EndpointGraph` followed by `CandidateChains.BuildChains` | Keep one endpoint-incidence index and ordered-chain derivation. Reuse the edge traversal, closure, branch and stable-ID checks. Replace the first eager full-space components/findings with the selected graph. Where preview needs connectivity, use the same builder in preview mode without demanding a second graph on finalization. |
| `SourceClassification.Classify`, `RawFindings`, `PlacementFindings`, `CandidateCrop.Select` replay the same occurrence's failures | Merge scope admission and geometric availability at preparation. Project one structured issue into the selected scope once. Retire duplicated `InvalidClassification`, `UnsupportedRelevance`, `SourceUnavailable` and `SourceCompletenessUncertain` for one failed occurrence, keeping distinct causes distinct. Exclusion of an identified occurrence is independent of permission to use its geometry. |
| `PlaceSource` in `SourceClassification`, `CandidateRun.Index` and `CurveDerivationRun.Spline` | Make one validated prepared curve state and forward it with the endpoints. Eliminate the two repeated validations and independent endpoint recomputations. Reuse `SplineDefinition`, homogeneous control validation and adaptive subdivision. Keep fit-only gating and selected unit, sweep, clip and placement checks. |
| `CadSourceTopologyResult` → `CadContourCandidateResult` → `CadSectionImportResult` nest stages and duplicate `Curves`, `Nodes`, `Chains`, `Findings` and statuses | Inventory/preview, preparation and final result remain observable. Eliminate the nested full-space topology result from final derivation and the duplicate endpoint and graph payloads. Keep lightweight experimental or compatibility projections only while existing callers and test contracts migrate. |
| `SectionImportRun` approximates all candidates, then `SectionRegions.SelectRegion` does pairwise validation and resolves `OuterBoundarySource` | Put the material choice and possible-hole inclusion before the shared frame and final conversion. Retire late global region selection and the all-ring frame. Keep the source topology certificate and exact final predicates where representation changes still need them. |
| `SectionRegions.Disjoint`, `LineArc`, `Contains` and Core `GeometryTopology` partly duplicate line/arc output checks | Use the Import proof for source-to-output correspondence. On an exact-line path with identical source joints, no repair and a proven affine/projective conversion, reuse the final Core validator as the topology test when injectivity and rounding equivalence have been demonstrated. Keep final Core validation on every path. Retire duplicated output intersection/containment checks only after paired guard tests show equivalent decisions. Preserve exact analytic sweep checks and continuous-curve separation evidence outside Core. |

This removes a full connectivity pass and two validations per selected
spline in the proposed pipeline, and it avoids processing unselected
curves in final geometry conversion. Those are design changes, not
implemented savings. Exact lines need no general curve-enclosure engine
for an initial release. The hull proof adds necessary work for curves
only where presentation would otherwise change topology. Early selection
reduces common-case complexity, while bounding uncertainty and worst-case
work preserves numerical safety. Retaining document-wide verification
keeps today's false positives. A second runtime reader retains the hard
ownership, material and topology questions while doubling qualification.

## Hypotheses

| Hypothesis | Assessment |
| --- | --- |
| The public callbacks alone can bind warnings to a source object in all three encodings. | **Disproved.** The shape of the API and same-class controls show the missing binding. |
| The public graph plus targeted source/dependency evidence can support a narrow presentation classification. | **Confirmed for the tested DXF paths and specific retained DWG style records.** A reusable DWG qualification under a valid unknown geometry-bearing record remains **unresolved**. |
| Class names or a successfully retained native dictionary are enough to permit an import. | **Disproved.** Recognized and unrecognized wrong-type filter targets demonstrate two silent paths to the same wrong acceptance once general notices are out of the way. |
| Existing chord deviation alone proves topology. | **Disproved.** The touching ellipse remains the counterexample. |
| Bounded control primitives and adaptive subdivision can support a full certificate on the admitted families. | **Confirmed for tested planar lines, full ellipses and positive-weight pieces in the reference implementation.** General arc intervals, production interval correlation and worst-case cost remain **unresolved**. |
| A confirmed repair requires proof of original point equality. | **Disproved.** The true-gap control validates after a separately bounded, selected edit. B and D2 provide whole repaired-ring evidence. |
| Scoped preparation can replace duplicate validation and global region selection while retaining Core safety. | **Unresolved at implementation level.** Code tracing and the prior disjoint/elevated-ring counterexamples confirm the duplicate work and its side effects. Migration equivalence, preview behavior and measured savings still need the vertical tests. |

## Vertical migration and acceptance for the 23 files

1. **ASCII line slice.** First guard declared geometry-bearing slots,
   including a *notice-free* wrong-type clip. Recover source binding
   for precisely proven presentation records. Prepare one section and
   hand off both A rectangles and the three already-supported historical
   ASCII rectangle files. Require regular unchanged public entry points,
   source-edge identity, deterministic shape, units/scale, no repairs,
   correct Core centroid, tensor and signed moduli. Reuse A's closed form
   and the historical stored-edge formulas. Require no lost-edge,
   phantom-hole, broken clip or unknown-dependency acceptance.
2. **Binary and DWG line slices.** Reuse the proof and replay the binary
   controls and independent binary fixture. If necessary add typed
   upstream reader context to establish origin and ownership in DWG.
   Require a usable independently authored DWG unknown-dependency negative
   and a positive display-only case, with encoder/decoder provenance.
   The converted R2000 outputs that fail wholly cannot satisfy that gate.
   Qualify A AC1032 and the historical AC1015 DWG rectangle separately.
3. **Analytic circles, repairs and selected drawing views.** Start with B's
   plate, then exact-quarter B C and D2 at 2:1. Protect radii/sweep and keep
   repair records. Confirm resolved scope, topology, full Core mechanics
   and negative tangency/second-root/oversized edit cases. Use B plate's
   rectangle-minus-disk oracle, D2's rectangular-annulus oracle and an
   independent Green-integral oracle on the agreed repaired B curves.
4. **Continuous curves.** Port the narrow C2 proof and the C1
   control-spline proof to the bounded kernel. Use C2's analytic ellipse
   tensor and support distances. For C1 use bounded independent integration
   of the saved ellipse and spline, including extrema and moduli. Require
   topology at every requested tolerance plus the previously declared
   physical and mechanics criteria. Ensure touching, crossing and
   single-span self-crossing cases refuse, and separated thin walls pass
   or report bounded unresolved work. Keep fit-only separate.
5. **Explicitly review exclusions.** Preserve historical negative cases
   and avoid declaring every sheet importable. Use the complete CI gate
   and publish acceptance per encoding/version/geometry before UI release.

Expected outcomes below are first useful scope after the stated milestone.
**Accept** requires the independent oracle and normal product path.
**Hold** means unresolved evidence or a required decision. **Refuse**
means the supplied choice is technically or semantically inadequate.
The successful experiments are prerequisites for some rows, not their
product acceptance.

| Practice file | Expected result and independent check |
| --- | --- |
| A DXF | **Accept** each explicit rectangle after ASCII reader/clip slice. 60 × 40, area 2400 mm², principal 720000/320000 mm⁴, rotated 17° selects U/V. |
| A DWG | **Accept after DWG gate**, with the same mechanics and its own independently decoded line endpoints. |
| B DXF | **Accept plate** with one offset disk removed. **Accept C conditionally** after confirmed correlated-quarter repair and independent mechanics on that specific curve set. Refuse unrepaired open C. |
| B DWG | **Accept plate** after DWG/arc gates. **Accept C conditionally** with independent repaired-curve mechanics and full topology. Refuse unrepaired open C. |
| C1 DXF | **Hold** until the interval port and bounded saved-spline integral and support oracle. The inner boundary is a spline. |
| C1 DWG | **Hold** for the same proof and DWG scope gate. Independently decoded knots and controls are available. |
| C2 DXF | **Accept after continuous-curve gate** using analytic nested ellipses. Area reference 101.316363078 mm² and complete tensor/orientation/moduli. |
| C2 DWG | **Accept after DWG and continuous-curve gates** using the stored DWG ellipses and analytic formulas. |
| D1 DXF | **Hold** pending positive cut/station and material membership. Refuse treating the automatic end projection as the section. |
| D1 DWG | **Hold** for cut/station and DWG scope. Two end-view candidates are not a mechanical reference. |
| D2 DXF | **Accept the selected cut** after occurrence scope and confirmed 2:1, with outer and inner rectangular rings and area 1075.2 mm². |
| D2 DWG | **Accept the selected cut conditionally** after DWG scope and one recorded bounded endpoint repair. Same analytic annulus, corroborated by the stored hatch. |
| `1108061.dxf` | **Hold** for the full selected material boundary and all explicitly confirmed repairs. ARC 163 can preserve exact cardinal incidence. Retain the refusal for the current unqualified batch of joins/bridges. |
| `8080.dxf` | **Refuse** the combined section with genuinely different stored planes and unconfirmed units. One outer ring alone is not the intended perforated profile. |
| `C-Profil-Inventor.dwg` | **Hold** for DWG scope, exact repair/topology and an independent C reference. A right-view material hypothesis is available. |
| `Profil ohne Rahmen.dxf` | **Refuse** projected front-view linework as the selected cross-section. Require an independently established complete cut. |
| `Profil.dwg` | **Refuse** current front projection and branched side view. Preserve separate fit-only and potential geometry-loss refusals. |
| `Profil.dxf` | **Refuse** front projection and branched side view as selected material sections even with control-point splines. |
| `Profil_ohne Rahmen.dwg` | **Refuse** current front projection. Resolve the SUN warning separately from section completeness. |
| `Zwei Viereckprofil mit Rahmen.dxf` | **Accept** selected 50 × 60 and 59.0774324579 × 53.9430901431 mm rectangles after excluding sheet graphics. Use independent stored-edge mechanics. |
| `Zwei Viereckprofile Zwei Viereckprofile.dxf` | **Accept** the same stored geometry and mechanics. Keep as an original replay, with no extra geometry coverage credited. |
| `Zwei Viereckprofile.dwg` | **Accept after AC1015 provenance gate** and independent DWG edge/analytic rectangle comparison, including the SUN reference attribution. |
| `Zwei Viereckprofile.dxf` | **Accept** both explicit regions. Preserve known stored-edge tensor, centroid and signed moduli. |

## Reproduce and review

Run on Windows from the repository root with .NET 10, Python 3.10+ and
LibreDWG 0.14 binaries. Reuse the private capture directory produced
by the previous investigation. The [capture instructions](ARCHITECTURE.md#evidence-and-reproduction)
are needed only if those captures are missing.

```powershell
& 'validation/investigations/cad-import-dev82/replay-target.ps1' `
    -Inventor '<private Inventor directory>' -Practical '<private DEV-79 input directory>' `
    -ArchitectureCaptures '<previous private Inventor isolation captures>' `
    -LibreDwgBin '<LibreDWG 0.14 Windows binary directory>'
```

The runner writes only to ignored investigation scratch and build
directories. The reader probe reads originals through read-only streams
and rechecks all original hashes. The reference scripts consume the
unmodified earlier results for B, C and D2. They do not rerun or rescore
the completed baseline. The generated inputs and their DWG conversions
are independent controls, not user geometry. The standalone topology
reference implements exact rational arithmetic for the tested types.
It does not prove that the existing interval library will certify all
the same predicates at the same depth. It also does not qualify final
metre coordinates for the proposed repairs. Diff, ignored-source and
the relevant existing CAD import regression checks remain separate.

**Critical self-review.** The strongest counterexample is the silent
known wrong-type DXF filter. It defeats a policy that reasons only from
diagnostic text, severity or even a typed notice. Disclose the public
DWG coverage gap rather than deriving a generalized pass from successful
style lookup on six pairs. The geometry prototype proves accepted cases
with sufficient predicates and reports unresolved cases honestly. Its
exact arithmetic and hand-picked B cardinal edits are reference evidence,
not universal strategies. The 23 outcomes are proposed acceptance
decisions, not a new release matrix of observed product successes.

**Local verification.** The reproduction runner and Python syntax checks
passed. Both investigation executables built in Release without warnings.
The existing `SpanDraft.Tests.Cad*` filter passed 834 tests. The repository
diff and ignored-source checks passed. CI and product qualification remain
separate gates.
