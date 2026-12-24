# DEV-82 Stage 1 · Independent inventory and practice check

The [closure assessment](PRODUCT_RESULTS.md#closure-release-matrix)
records the later evidence and current release recommendation.

**Result on 2026-12-04.** All eleven originals entered the shipping import
assemblies on `feat/DXF-Import` at
`4be852e873bb83c70159181cd1fd7fe92904aa86`, with ACadSharp 3.8.60.
Three R2000 ASCII DXFs yielded eight verified snapshots across the deliberate
variants. The other eight files produced concrete refusals. The independent
checks support the selected line rectangles and several lower-stage contracts.
Every refusal conforms to the documented [DEV-81 contract](../../../docs/CAD_IMPORT.md).
Stage 1 found no implementation defect against that contract. The false
positives come from missing scoped provenance for reader notices and
dimension pictures. Every release row below remains gated. This is the Stage 1 assessment required
by [DEV-82](https://linear.app/stephan-projects/issue/DEV-82/validierung-des-konturimports-unabhangige-fixtures-und-eigene-cad).

## Method and reproduction

The standalone [probe](Program.cs) calls the default reader, creates a
`CadImportSession` with a physical tolerance of 10 µm, and runs
`CadSectionImport.Derive` on the same immutable session for each decision set.
It tries the initial import, drawing spaces, scale confirmation, and the
file-specific decisions shown below. Proposed unit code 4 becomes an explicit
0.001 m per drawing unit. For the unitless R12 file, 1 mm per unit is an
investigative assumption consistent with its nominal width near 80. The
blocked result is independent of that assumption. The probe repeats every
successful decision set and compares the serialized neutral snapshots.
It applies the same snapshot-to-Core conversion as `CadSectionImportTests`
and asks Core to validate the geometry and compute mechanics. The final
import API is UI-free. The conversion in the probe is the existing test
handoff pattern. DEV-80 supplies separate persistence and editor evidence.

Run from the branch root with the .NET 10 SDK. The recorded run used
SDK 10.0.403 on macOS ARM64, ezdxf 1.4.3, and LibreDWG 0.15. Install the
[pinned DEV-79 Python requirements](../cad-readers/requirements.txt) in an
isolated environment, and put `dwgread` 0.15 on PATH for the independent DWG
side. The managed probe can run independently of those tools.

```sh
stage="$PWD/validation/investigations/cad-import-dev82"
input=/Users/antipin/dev/SpanDraft-DEV-79/input
scratch=$(mktemp -d)
mkdir -p "$scratch/dwg" "$scratch/controls"
(cd "$input" && shasum -a 256 -c "$stage/ORIGINAL-SHA256SUMS")
./scripts/agent build
dotnet build "$stage" -c Release -p:NuGetAudit=false
probe="$stage/bin/Release/net10.0/CadImportProbe.dll"
dotnet "$probe" "$input" "$scratch/originals"
for source in "$input"/*.dwg; do
  name=$(basename "$source")
  dwgread -O JSON -o "$scratch/dwg/$name.json" "$source" > "$scratch/dwg/$name.log" 2>&1
done
python "$stage/compare-sources.py" "$input" "$scratch/originals" "$scratch/dwg"
python "$stage/generate-controls.py" "$scratch/controls"
cp tests/SpanDraft.Tests/Fixtures/CadImport/section-profile.dxf \
   validation/investigations/cad-readers/fixtures/00-invalid.dwg \
   validation/investigations/cad-readers/fixtures/04-invalid.dxf \
   validation/investigations/cad-readers/fixtures/05-proxy.dxf "$scratch/controls/"
dotnet "$probe" "$scratch/controls" "$scratch/control-results"
```

The [manifest](ORIGINAL-SHA256SUMS) identifies the seven DXFs and four DWGs.
The five exporter logs were excluded. The 99 derivation attempts on the
originals include space and scale diagnostics. The eight successful results
were repeated separately. Product captures and independent decoder output can
contain third-party CAD geometry and metadata. Keep all captures in scratch
storage. This directory contains source, aggregate findings and hashes.

## Evidence matrix

“Carried” credits exactly the contract already exercised on an independently
defined reference. “Partial” identifies the missing seam. The base commit
retains these reader and geometry changes. DEV-81's closing CI #247 and full
Release run were recorded in Linear. Stage 1 rebuilt locally and ran 83
existing targeted tests across placement, the bridge, fit reconstruction,
candidate derivation and final import. See [DEV-79](https://linear.app/stephan-projects/issue/DEV-79/spike-dxf-dwg-reader-vergleichen-und-auswahlen),
[DEV-80](https://linear.app/stephan-projects/issue/DEV-80/core-konturquerschnitt-als-neuer-querschnittstyp),
and [DEV-81](https://linear.app/stephan-projects/issue/DEV-81/import-pipeline-dxfdwg-konturquerschnitt-ohne-ui).

| DEV-82 requirement | What transfers to the current path | Remaining evidence |
| --- | --- | --- |
| Reader, encoding and version | **Carried at extraction/placement.** DEV-79's independently authored ASCII and binary DXF and ODA-authored DWG AC1014/1015/1032 have fixed oracles. DEV-81 requalified the 3.8.60 reader on those inputs and real raw comparisons. `CadPlacementOracleTests` uses the shipped adapter and actual placement on six encodings/version fixtures. Stage 1 independently cross-checked selected outline, INSERT and SOLID handles/types in all four real DWGs. | A verified selected contour from binary DXF and modern DWG, plus independently known mechanics on intended positive format/producer paths. Reader compatibility is narrower evidence than final import. |
| Line rings, holes, ARC/CIRCLE and signed bulges | **Partial.** Stage 1 independently decoded three line-only ASCII originals and checked final vertices, topology and mechanics. Final tests verify synthetic raw rings, circular holes, directed analytic arcs and selected polyline segment identity. The public `section-profile.dxf` uses an actual file and analytic area/tensor in the bridge, with manual selection and joint handling. | That R12 file blocks at the final import gate. Its bridge result cannot cover final candidate/verification. A clean file-to-snapshot ARC/CIRCLE-with-hole and signed modern/historical bulge comparison remains. A positive ARC sector is now covered by the Stage 1 controls. |
| Rotation, mirror with 90°/270°, translated block base, tilted OCS, nesting, anisotropy and shear | **Carried through placed curves.** The DEV-79 analytical coordinates, curve types and direction feed DEV-81 placement tests, including independently stored DWG values. Final tests add raw-document reflected major arcs, sweep preservation and selective derivation. | One independently authored closed transformed contour through final projection and mechanics, including a noncircular result. Reuse the placement oracles. Avoid duplicating angle-by-angle coordinate tests. |
| Rational spline and ELLIPSE | **Carried for independent evaluator and approximation basis.** The rational endpoint and known quarter circle use reader plus placement/curve derivation, supplemented by an independent Cox-basis test. The derivation provides enclosures over whole spans. Final raw cases check physical conversion bounds, area and $I_y,I_z$ convergence. | One file-to-snapshot control-point/rational section and one thin-wall noncircular section. Compare centroid, off-diagonal inertia, principal moments/direction and signed moduli as well as area. Keep the two budgets for CAD representation and approximation distinct. |
| Fit-only and saved tangents | **Carried for narrow mathematical candidates and refusal.** DEV-81 compares complete cubic controls against an analytical example and ezdxf. ODA AC1032 supplies stored chord/tangents. DEV-79's largest sampled disagreement is one drawing pair and uses different reconstruction implementations. Stage 1 confirmed the actual R2000 pair matches in fit points and differs in representation. | Independent native-CAD continuous-curve references for each proposed producer/representation scope, including the missing/zero tangent semantics. The 56 originals are refused earlier than `FitOnlyUnqualified`. |
| Endpoint proof, near gaps, missing edges and repairs | **Carried by boundary.** DEV-79 supplies exact stored gap controls at placement. DEV-81 tests exact owner-point normalization, genuine one-bit gaps, ambiguity, repair identity and sweep, and final handoff. Stage 1 ran the reduced-angle, exact-endpoint and small true-gap controls through final import. | A CAD producer-specific rounding law plus shared-point evidence is needed only if automatic normalization of rounded nonidentical endpoints is a release requirement. A focused reproduction of the radial/multi-loop failures must be used for any later fix. |
| Explicit scale, inch, ×1000, 1:2, crop and deterministic decisions | **Partial.** The independent inch files prove raw units and placement. DEV-81 verifies scale evidence conflicts, exact space-scoped decisions, anchored crop and deterministic re-derivation. Stage 1 confirmed mm explicitly and removed frame graphics in two framed drawings by classification. An anchored crop then separated one rectangle from the other. It did not remove frame geometry by itself. Stage 1 repeated the accepted decisions. | Combine inch or ×1000 and a reference-derived 1:2 factor with the selected, approximated file case. Test changed crop/scale against the final physical budget and dimensions. Reuse decision-level coverage. |
| Lost or uninterpretable entities, invalid input and irrelevant graphics | **Carried for established refusals.** DEV-79 invalid files/proxy replay as failed/blocked through the public entry sequence. DEV-81 tests unscoped loss, abandoned placeholder provenance, clipping, and malformed reader cases. Stage 1 confirms the loss diagnostics can overstate relevance. | Pair a verified irrelevant object with a genuine relevant/unlocated negative control for any diagnostic change. Preserve guarded DWG ellipse sentinels, zero scales, invalid groups and unknown source effects as reader regressions. Reuse their existing fixtures. |
| Full mechanical contract and axes | **Carried in Core.** DEV-80 high-precision Green-integral references, near-isotropic rotations and compatibility evidence cover the stored line/arc geometry and mechanics. Its 40-case solver acceptance is downstream evidence. Stage 1 confirms principal angle, axes and directed moduli for the two real axis-aligned rectangles. | Test Y/Z ↔ U/V and a near-isotropic negative control on a complete imported file. Core numerical and persistence tests already cover the downstream contract. |
| Self-authored Inventor exports and release evidence | **Missing.** The historical Inventor example supplies useful field and workflow evidence. It has no native profile oracle delivered with it, and its topology decisions do not reach Core. | The controlled export pairs below, mechanical limits set before assessment, negative controls for fixes, release suite and CI. |

Evidence sources in the tree are the [DEV-79 report](../cad-readers/README.md),
[DEV-80 geometry validation](../../../docs/SECTION_GEOMETRY_VALIDATION.md),
[DEV-81 product contract](../../../docs/CAD_IMPORT.md) and
[fixture provenance](../../../tests/SpanDraft.Tests/Fixtures/CadImport/README.md).
The final replay exposed a real evidence seam. `section-profile.dxf` gives
two independently checkable placed outlines, but both selected instances
remain `CandidateBlocked` by 16 unscoped reader warnings in the final import.
Several warnings concern absent table records, including records from later
DXF schemas, and others concern reconstructed block or layer records. The
bridge's manual reconstruction remains valid evidence for its own path.
Use a properly authored independent file for the positive final test and
retain the historical input as a diagnostic case.

## The eleven originals

Handle labels in this section are hexadecimal unless called decimal.
`Complete` and `Partial` refer to reading. A structurally closed candidate
and a verified metre snapshot are different checkpoints. Classes below are
**D** necessary user decision, **S** correct safety refusal given the admitted
information, **I** implementation defect backed by this investigation,
**F** missing functionality, and **E** missing reference evidence.
Several cases have more than one cause. No case is classified **I**: each
observed refusal follows the documented contract, including the rule that
unscoped source-completeness warnings block.

| Original | Decisions and observed endpoint | Classification |
| --- | --- | --- |
| `1108061.dxf` · AC1015 ASCII · Complete | Model+mm. 72 LINEs, 96 ARCs, four CIRCLEs. Source analysis finds 145 open chains and four closed circles. Explicitly retained the circular geometry, moved 113 line endpoints and requested 32 added edges at ARC–ARC pairs. Two candidate cycles close, but final verification refuses ARC `163` with `InsufficientPrecision`. No snapshot. The circles alone do not represent the profile. | **D** affected endpoint joins. **S** radial representation refusal. **E** original material boundary and manufacturer nominal properties. |
| `8080.dxf` · AC1009 ASCII · Partial | Model+assumed mm. Ten legacy closed polylines, 3,066 segments including the 388 directed bulges previously checked by DEV-79. The combined historical profile fails the common-plane proof. Selecting only the apparent outer `52F` proves a plane in isolation, omits intended-looking inner rings, and still hits nine unscoped reader notices. Neither trial returns a snapshot. | **S** different stored planes and unresolved source scope. **F** no explicit evidence-backed plane reconciliation. **E** units and intended common plane/material regions. |
| `C-Profil-Inventor.dwg` · AC1032 DWG · Partial | Model+mm. Select the right-hand 40 × 75 rounded C section, handles `1AD–1C0` (8 ARCs and 12 LINEs). Exclude left elevation, frame and title geometry. Seven open chains become one closed candidate after seven explicit line-end merges, with no gaps added. Only two nongraphical style warnings still block this candidate. No snapshot. | **D** view selection and explicit joins. **S/F** the reader itself reports both style objects as `UnknownNonGraphicalObject`. The contract still treats the unscoped warnings as document-wide contour uncertainty. Scoped classification of proven nongraphical objects is missing. **E** native Inventor section reference. |
| `Profil ohne Rahmen.dxf` · AC1015 ASCII · Complete | Model+mm. Select front view instance path `79/76`, excluding exploded dimension linework where the API accepts it. The three attempted SOLID exclusions are invalid. The selected candidate has 45 open chains and 3 closed circles. No snapshot. | **F** dimension-picture provenance is missing for arrowhead SOLIDs in anonymous `*D` blocks placed by plain INSERTs. **S** refusal while their relevance is unresolved. **D/E** the front projection supplies no independently identified complete section. |
| `Profil.dwg` · AC1015 DWG · Partial | Model+mm. Tried front `89/7E` and spline side `88/77` independently. Front has 42 open chains and 3 circles. In the front attempt, exclusions for 56 out-of-view refused splines and three SOLIDs are invalid. Side retains 38 lines, two branched components and 56 `UnsupportedFitOnly` refusals. Three SOLIDs and the XRecord also block. No snapshot. | **S/F** XRecord reader warning, see below. **F/E** fit-only source semantics and contextual exclusion of unqualified out-of-view geometry. **S** relevant/unresolved losses. **D** view and projection edges. |
| `Profil.dxf` · AC1015 ASCII · Complete | Model+mm. Same view choices and three invalid SOLID exclusions. Front retains 45 open chains and 3 circles. Side preserves 56 cubic control-point splines and 38 lines in two branched components. No snapshot. The DXF control-data representation by itself cannot turn a side view into a section. | **F** dimension-picture provenance. **D/E** branches and unknown material boundary. **S** unresolved SOLIDs. |
| `Profil_ohne Rahmen.dwg` · AC1015 DWG · Partial | Model+mm, front `79/76`, exclude identifiable annotation linework, three invalid SOLID exclusions. 42 open chains and 3 circles remain, plus unsupported SOLIDs and the XRecord gate. No spline refusal in this file. No snapshot. | **S/F** XRecord reader warning. **F** dimension-picture provenance. **S** unresolved source relevance. **D/E** front projection and incomplete section evidence. |
| `Zwei Viereckprofil mit Rahmen.dxf` · AC1015 ASCII · Complete | Model+mm, retain the two four-line rectangles `EC–EF` and `F0–F3`. Explicitly exclude 45 frame/title/dimension graphics. The pair correctly asks for a material selection. Both individual choices reach Core. An anchored crop around the 50 × 60 rectangle also reaches Core. | **D** frame and auxiliary geometry, material region, and scale. Resolved. |
| `Zwei Viereckprofile Zwei Viereckprofile.dxf` · AC1015 ASCII · Complete | Same handles, relevant content and three successful trials as the previous file. A line diff shows that the two files differ only in four Julian-date header values and the fingerprint GUID. The file adds no geometry or producer evidence. | **D** same resolved decisions. |
| `Zwei Viereckprofile.dwg` · AC1015 DWG · Partial | Model+mm. Two clean four-line cycles `72–75` and `76–79`, four semantic dimensions. Attempted both explicit region choices. The sole document-wide XRecord warning prevents reaching material relationship verification. No snapshot. | **S/F** contract-conformant refusal on the XRecord reader warning. In effect it is a false positive. No shape loss found in the scoped inventory. |
| `Zwei Viereckprofile.dxf` · AC1015 ASCII · Complete | Model+mm. The same two cycles reach material selection. Each source-ring choice yields a four-line snapshot validated by Core. | **D** material region and scale. Resolved. |

For the accepted rectangles, drawing x maps to Y and y maps to Z after
subtracting the reported frame origin. The 50 × 60 mm rectangle has area
3,000 mm², centroidal Iy = 900,000, Iz = 625,000, Iyz = 0 mm⁴ and signed
moduli Wy± = 30,000, Wz± = 25,000 mm³. The other rectangle is
59.0774324579 × 53.9430901431 mm, with area 3,186.81926450 mm²,
Iy = 772,765.688522, Iz = 926,871.252544, Iyz = 0 mm⁴ and signed moduli
Wy± = 28,651.146476, Wz± = 31,378.183309 mm³.
The I1 directions are 0° and −90°, respectively, and both offer Y/Z.
The independent comparison checks the centroid relative to each reported
frame, both principal inertias, angle, signed moduli, provenance and vertices.
Its numerical comparison uses 1e-12 relative or 1e-15 absolute in SI/radians
for these simple controls. These were comparisons with the stored DXF
boundaries. Nominal design truth for the second rectangle remains outside the
corpus. The snapshots have no approximation segments or repairs, and their
reported total physical conversion bounds are below 3.2e-16 m.

## Causes and reproducible failure cases

### Fit-only is a source contract problem before it is an approximation problem

In `Profil.dwg`, all 56 splines independently decode as scenario 2, degree
3, with 3–22 fit points, no stored control polygon or knots exposed, zero
vectors in both tangent slots, and no decoded knot-parameterization field.
The product presents those zero slots as Stored and leaves parameterization
Missing at AC1015. The public pipeline reports `UnsupportedFitOnly` because
the source does not establish chord parameterization. This differs from
`FitOnlyUnqualified`, which is reserved for definitions that satisfy the
candidate's admissibility conditions but lack release qualification.
Assigning a chord default would still leave the meaning of the zero vectors
unproved. There is no evidence that the file's author specified zero
derivatives or that zero is interchangeable with absent in all writers.

The corresponding DXF contains 56 degree-3 control definitions with knots
and fit points. The handles match. Independent decoders give a maximum paired
fit-point delta of $8.04\cdot10^{-14}$ drawing units. This supports a paired
investigation. The parameter intervals, derivative conditions and resulting
whole curves still need comparison. The DEV-79 $3.88\cdot10^{-7}$ mm ACadSharp
sampled result over the pair used ACadSharp's reconstruction, while the
DEV-81 product contains a different interpolant. Span-to-chord enclosures
only bound error relative to the evaluated curve. A release decision for
fit-only needs a separate bound against native CAD, on each full interval,
before the product's physical-tolerance budget can be applied.

### Reduced ARC angles versus near gaps

The [independent controls](generate-controls.py) use radius 10 mm. The rounded
case has a line authored at 45.004° and an ARC end angle rounded to two
decimals, 45.00°. This leaves about 0.000698132 mm at the join. The true-gap
case uses a 90.0° ARC with a 0.0005 mm line offset. Both gaps are smaller
than the 10 µm physical contour tolerance of the run. Both remain open after
confirming units and record zero automatic normalizations. The contour
tolerance therefore does not act as a proximity threshold. One explicit
line-end merge in each reaches Core and preserves the arc, yielding
39.26990817 mm² and 78.53981634 mm², respectively. The exact-join 90.0°
control yields 78.53981634 mm² without a repair. The real `1108061.dxf`
supplies the corresponding case at realistic ASCII precision. Its ten-decimal
angle tokens leave joints of about $10^{-10}$ mm, and the product records no
automatic normalization there either. The one-bit and unique owner-point
boundaries are covered at candidate level by `OneBitAndOutOfPlaneGapsAreStillDistinct`
and `OwnerPointProofOnlyNormalizesAUniqueArcJoin`, and at final-import level by
`ProvenNormalizationUsesOneCanonicalArcLineJoint`. The independent coordinates and equation A = r²θ/2 define all three
checks. The positive **nonidentical** owner-point normalization case remains
covered by the existing final test, which proves identity within one affine
placement before moving the line endpoint.

In `1108061.dxf`, ARC `172` uses group 50 `233.3580718435` and group 51
`270.0000000086`. The latter disagrees with LINE `12C` by about
$9.58\cdot10^{-11}$ mm at the joint. The digits and the tight unique pairing
support inspecting it as an export discrepancy. They cannot establish
original shared-point identity. The diagnostic pairing used a 1e-8 drawing
unit search radius and mutual uniqueness to propose explicit decisions.
Neither radius constitutes a product normalization rule or a general
engineering tolerance. The approximate two-ring structure and four circles
are plausible design intent. The reference profile remains unverified.

After the repairs, the first final failure in that file is a different ARC,
`163`, with center (36.5, 15), radius 1.000000000000004 and angles 90°–180°.
The product's frame origin is approximately (−48.6000000047, −9.6599999947).
Subtraction and mm-to-m rounding of its end and center lead to an independently
recomputed radial discrepancy of $1.0842\cdot10^{-17}$ m. This exceeds the
`SectionArcs.RadialError` budget of $7.1054\cdot10^{-18}$ m before its
outward arithmetic allowance. The check correctly prevents delivery of a
snapshot it cannot represent under the current contract. Later ring
relationships, including the 32 short added ARC–ARC edges, were never
verified. A larger requested approximation tolerance does not change the
analytic radial guard. A local representation or correlated center/end
conversion warrants investigation if this path is in release scope. A
looser guard alone would move uncertainty into the section geometry.

### Missing geometry, irrelevant objects and selection scope

- **DWG XRecord warnings.** In `Zwei Viereckprofile.dwg`,
  `Profil_ohne Rahmen.dwg` and `Profil.dwg`, the reported XRecord numbers
  175, 253 and 476 are decimal. LibreDWG reads each record's
  `VTR_0.000_0.000_1.000_1.000_SUNID` payload, its group 360 reference to
  decimal 105, and the target `SUN` with that record as owner. This is
  lighting metadata. ACadSharp 3.8.60 reports, for example,
  `XRecord with handle 175 reference with handle 105 not found.` The
  referenced SUN object exists in the file, so the unresolved reference is a
  reader-level miss on nongraphical metadata. `AcadSharpReader.ReaderNotice`
  turns every warning into unscoped contour-completeness uncertainty. The
  documented contract keeps such warnings blocking, so the block of the clean
  two-rectangle drawing conforms to the contract and is a false positive in
  effect. It is not an implementation defect. Preserve the refusal when
  classification evidence is unavailable. Add scoped provenance only where an
  independent negative control can prove the object's role.
- **Inventor view styles.** A second decoder identifies the reported
  `ACDBSECTIONVIEWSTYLE` and `ACDBDETAILVIEWSTYLE` as nongraphical
  objects at handles 69 and 6B. ACadSharp reports both as read as
  `UnknownNonGraphicalObject`. The warning still blocks by contract. The 127 selected inventory types/handles agree after mapping
  `POLYLINE_2D` to `POLYLINE`. LibreDWG also reports buffer overflows
  on this file despite its successful exit. Its inventory and style
  evidence are scoped observations. Native Inventor remains the authority
  for the expected contour and style/export behavior.
- **SOLID dimension graphics.** The framed `Profil` files carry SOLIDs
  `154,15D,15E` through paths `89/158` and `89/162`. The unframed
  files carry `D9,E2,E3` through `79/DD` and `79/E7`. These nested
  inserts reference anonymous dimension-picture blocks such as `*D8` and
  `*D9` through plain INSERTs, without an owning DIMENSION entity. The source preserves triangular
  arrowhead graphics, including the repeated fourth corner for SOLID
  `D9` in the independent decoder. The placed instances are not associated
  with a recognized dimension-picture role. Ordinary classification marks
  attempted exclusions invalid. Raw and placement loss diagnostics still
  block the chosen space. The evidence supports a context-specific
  annotation provenance gap. A blanket rule treating SOLID as annotation
  would also suppress filled material or unknown geometry.
- **Loss inventory scope.** The independent decoder and the product agree on
  127, 251, 109 and 28 distinct handles and normalized types for the scoped
  geometric/INSERT/SOLID inventory in the four DWGs. That comparison covers
  existence and type, with specific independent field checks above. It
  cannot establish that all geometry survived every writer, that every
  reference graph is complete, or that a projection represents a section.
  The historical `05-proxy.dxf` control does demonstrate the opposite
  relevance case. Unknown graphics with a retained adjacent LINE still
  block. `04-invalid.dxf` reports `UnsupportedVersion`, and the truncated
  `00-invalid.dwg` reports `ReaderFailed`. Neither creates a session.
- **R12 planes.** ezdxf exposes the ten distinct stored elevations in
  `8080.dxf`, from 1999.999999999932 to 2000.000000000034. In the product the
  first selected-plane refusal reports about $9.71\cdot10^{-11}$ drawing
  units against about $1.99\cdot10^{-27}$ of arithmetic allowance. This
  is a property of the supplied loops, including when their intended common
  elevation is likely 2000. It is not evidence that the importer misread
  `POLYLINE` elevation. Independently qualify the legacy warning scope
  and require a common source plane or a separately specified and validated
  explicit reconciliation. Selecting one ring cannot substitute for the
  complete profile.

The core architectural decision to keep the reader separate from placement,
curve evaluation and Core mechanics holds up. The weakest boundary is loss
provenance. A typed reader/adapter path should distinguish contour evidence
from resolved nongraphical owners and associate contextual losses with
stable source instances early enough to inform selection. Keep exceptions
tied to source kind, ownership and independently verified negative controls.
Also examine the final ordering. The code constructs metre rings and
validates their relationships before applying a material-region selection.
A distant or irrelevant contour can affect the common frame, precision or
validity. Where a user can positively scope the full outer ring and all
relevant interior geometry, validate that scope without forcing unrelated
rings into the proof. Then distinguish source fidelity, explicit user
displacement and physical curve/conversion bounds in the handoff contract.
These are review findings and proposed work, with no architecture or safety
policy change in Stage 1.

## Provisional release matrix

| Format / geometry | Stage 1 disposition | Evidence still needed for a Go |
| --- | --- | --- |
| AC1015 ASCII DXF, planar LINEs, known irrelevant annotations, one selected ring | Best candidate. Three originals and eight variants reached Core with independent stored-geometry checks. **Release pending**. | Self-authored clean and annotated export with native dimensions, negative source-loss control, and full gate. |
| AC1015+ ASCII DXF, analytic ARC/CIRCLE, holes and signed modern bulges | Positive analytic ARC sector and strong separate-stage evidence. **Release pending**. | Clean reader-to-snapshot thin or offset hole case with directed arcs/bulges. Explicit decisions for nonidentical endpoints. Radial refusal remains in force. |
| AC1009 ASCII DXF, directed legacy POLYLINE/bulges | Validated placement input and direction. Both the real file and hand-authored bridge file block at the final gate. **No Go for historical workflow**. | Clean legacy file through all stages. Decide whether to support real drawings with proved ancillary warnings or distinct loop elevations. |
| Binary DXF, supported planar primitives | Independently covered at extraction/placement. **Release pending**. | Positive closed contour with archive/encoding matched to the independent ASCII oracle. |
| DWG AC1032, supported planar primitives and blocks | Synthetic lower stages covered. Real Inventor candidate blocked by style diagnostics. **No Go on the observed export**. | Clean synthetic and independently known Inventor equivalents, targeted metadata diagnosis and relevant-loss negative control. |
| DWG AC1014 / AC1015 | Reader oracle exists. The three AC1015 originals block. **No Go on observed exports**. | For each advertised version, verified closed section and scoped loss checks. Older DWG can remain outside the first release. |
| ELLIPSE, anisotropic/sheared conics, control-point or rational SPLINE | Bounds and independent evaluator evidence transfer. **Release pending per codec**. | File-to-snapshot path, thin-wall mechanics and scale/crop comparisons. DWG ambiguous ellipse sentinels remain blocked. |
| Fit-only DXF or DWG, unknown/unlocated geometry, unsupported effects, uncertain clipping | **No Go** for relevant or unresolvable paths. | Fit-only needs a separate scoped qualification. Document and exercise negative refusals for the other paths. |

## Stage 2 proposal in priority order

1. **Close the highest-value selection and source-loss seam.** Reuse the
   already known rectangle DXF/DWG pair and scoped XRecord, style and SOLID
   facts. Build one small independent pair with valid closed geometry and
   proved nongraphical/annotation context, then one relevant or unlocated
   counterexample under the same conditions. Reuse the existing proxy and
   broken-source fixtures where they cover the same assertion. Define the
   distinction between an identical joint, a proof-backed common point,
   explicit repair, and unknown source geometry. Make a minimal reduction
   for the ARC 163 radial refusal before changing the implementation.
2. **Close the remaining codec-to-snapshot seams.** Start with a single
   independent known profile per intended encoding, preferably the same
   authored geometry in ASCII DXF, binary DXF and an independent modern DWG
   conversion. Include four lines plus a hole and an analytic directed
   ARC/bulge, with one transformed closed copy at a distinct position.
   Add a small R12 directed-bulge closed contour only if included in first
   release scope. Carry the established DEV-79 placement oracles forward.
   Run one independently known non-right-angle rotation with a zero/noise
   control, and one selected approximation case under changed crop and
   inch or 1:2 scale. Use exact/measurable reference dimensions for scale
   and test a missing edge where it changes the closed outcome.
3. **Close approximation mechanics once per distinct curve model.** Use a
   thin elliptical annulus and a closed rational/control-point spline
   section with known geometry. Predeclare metrics for area, centroid,
   $I_y,I_z,I_{yz}$, both eigenvalues, axis designation and angle, and
   both directed moduli. Use dimensionless normalization for near-zero
   quantities and make angle limits conditional on the principal moment
   gap. Use a monotone requested tolerance ladder and verify the actual
   independently measured errors and conservative physical bounds. Set
   mechanical acceptance limits from intended use and wall thickness
   before scoring. A candidate reference ladder for a 0.5 mm wall is 5,
   1.25, 0.3125 µm. A first-order two-sided wall error is of order
   $2\delta/t$, so 0.3125 µm suggests 0.125% as the wall-only scale of
   relative error, to be supplemented by integration, export and support
   budgets. This is planning rationale, with no release tolerance adopted.
4. **Defer fit-only qualification unless needed for initial scope.** With
   native reference data, compare the product candidate's complete Bézier
   pieces or enclosed curve intervals and stored derivative conditions.
   Distinguish interpolation, reparameterization, reconstruction and
   physical approximation error. Bracket absent, zero and nonzero tangent
   behavior by writer/format. A control-point export is a practical
   alternative when supported. Evaluate another runtime reader only if a
   specific coverage gap survives these checks.

Reuse DEV-80 mechanics and persistence evidence and DEV-81's unit,
determinism, placement, resource and cancellation regressions. Stage 2 is
the independent reference gate. Own Inventor export practice belongs to
Stage 3, with defect changes and release assessment in Stage 4. The design
review can select a staged ASCII-first scope while the wider work is pending.

## Inventor export request for Stage 3

Use native models with rights to retain the exports. Keep dimensions in
millimetres and use a fully constrained 2D sketch in XY or the planar cut
specified below. Record Inventor version/build, template, exact export target
and version, root drawing space, units, data scaling, and any changes in
mapping or spline conversion. Keep the native sketches/parts, export
configuration when available, and a short coordinate/view-selection note.
The primary comparison uses model coordinates at full size and normal
analytic curves, with spline-to-polyline conversion off if the exporter
offers it. Use AutoCAD-format DXF and AutoCAD Drawing DWG (prefer the
AutoCAD 2018 family/AC1032 where selectable). A native Inventor Drawing DWG
is a separate writer/format case. Autodesk documents both model- and
layout-space exports, Data Scaling, mapping modes and Model Geometry Only.
Choose Closest AutoCAD Mapping for the baseline if offered. Record the
actual option names and resulting encodings. Export Sketch As DXF can emit
R12, so use modern drawing export for a DXF that must retain SPLINE or
ELLIPSE. [Autodesk format table](https://help.autodesk.com/cloudhelp/2026/ENU/Inventor-Help/files/GUID-4EE5D88C-E6B9-48BB-9CC5-7CC7098FF473.htm)
· [Autodesk DWG export options](https://help.autodesk.com/cloudhelp/2025/ENU/Inventor-Help/files/GUID-0BA0F188-8990-4054-BBEB-41C38F6982F2.htm)

| Priority | Native geometry and reference | Export |
| --- | --- | --- |
| Required A | 60 × 40 rectangle at origin with corners (0,0), (60,0), (60,40), (0,40). A = 2400 mm², centroid (30,20) mm, $I_y=320000$, $I_z=720000$ mm⁴, $I_{yz}=0$, $W_y^\pm=16000$, $W_z^\pm=24000$ mm³. With drawing x→Y and y→Z, $I_1=I_z$ belongs to the axis parallel to drawing y. A second nonoverlapping copy rotated 17° counterclockwise about its centroid, then translated +140 mm along drawing X. For that copy, about centroidal axes parallel to drawing x/y: $\int Z^2\,dA=354192.485489$, $\int Y^2\,dA=685807.514511$, $\int YZ\,dA=+111838.580694$ mm⁴ (convert to the product sign convention), extreme fibre distances 27.897246261 (Z) and 34.536576773 (Y) mm. Principal values stay 320000 and 720000 mm⁴, rotated by 17°. Keep a dimension or known reference length across each. | One isolated DXF/DWG pair containing both disjoint regions, 1:1, model space. Compare rigidly mapped centroid, tensor, axis directions and moduli. |
| Required B | Rounded C section at X=0…40, Y=0…75, external corners R3.2 and inner rounded rectangle inset 1.6 on all four sides with R1.6. Open a 25 mm slot in the right wall centered at Y=37.5 (Y=25…50). One boundary, eight quarter arcs and twelve lines. Add a separate 60 × 40 plate with R5 circular hole at (12,11) relative to its lower-left corner, at least 50 mm away from the C. | One full-size model-space DXF/DWG pair, clean views, with analytic arcs retained. The hole is independently checked by signed rectangle-minus-disk integration. The C uses signed rounded rectangles and slot subtraction. If Inventor has an R12 sketch or planar-face export that emits directed bulges, retain one small companion export and record the actual entity type. |
| Required C | Concentric thin elliptical annulus, centered at (0,0), outer semiaxes (40,25), inner (39.5,24.5) mm aligned with X/Y, closed outer and hole. Reference A = $\pi(ab-a_i b_i)$, $I_y=\pi(ab^3-a_i b_i^3)/4$, $I_z=\pi(ba^3-b_i a_i^3)/4$, and centroid/Iyz zero. Directed support distances are 25 and 40 mm about the coordinate axes. Numerically A = 101.316363078 mm², $I_y=34642.391279$, $I_z=70739.290868$ mm⁴. Draw the inner boundary as an independent ellipse, not with Offset: an offset of an ellipse is not an ellipse and exports as a spline. | One modern full-size DXF/DWG pair preserving ellipses if available. If an ellipse arrives as a spline, keep the original file and record that representation. Record whether exported curves are exact conics or already approximated. |
| Required D | Reuse B's C section, extruded 100 mm in the normal direction, on one A4 landscape sheet. Include a distinct projected side elevation, section A–A, frame/title block, dimensions 40, 75 and 1.6 mm and visible hatching. Set the section's view scale to 1:2 while supplying the true section dimensions. Record view placement and which edges belong to the section. | One DXF/DWG pair with full sheet content and dimensions retained, Model Geometry Only off, Sheet Content Only on if offered. Choose the export option retaining the 1:2 drawn view without rescaling it to full size, and record its actual root space. Retain the DXF/DWG export mapping configuration or screenshots. Only add an alternative mapping if the first export cannot distinguish annotation classes or scale. |
| Conditional E | Open cubic fit curve through (0,0), (15,8), (35,12), (60,0) mm, with reciprocal variants of unconstrained endpoints and saved endpoint directions (1,1) and (1,−1). Close using the straight baseline. Record the exact native definition or obtain a full-curve CAD evaluator trace with units and parameter domain, with knots/weights/control points when exposed. | Modern DWG/DXF direct export with no pre-tessellation. Repeat at R2000 DWG only if that fit-only scope is sought. Export a separate control-point version if Inventor can author it without changing the locus. If Inventor writes only a control polygon, treat the case as control-point reference and obtain a genuinely fit-only export from a CAD producer for the conditional qualification. |

For every shape provide native profile region area, perimeter, centroid in the
sketch frame, centroidal tensor and product moment convention, principal
values and principal directions, plus extrema in both signed normal
directions of each reported bending axis. When Inventor does not report
section modulus directly, derive each $W^\pm=I/c^\pm$ from independent
support distances or the dimensioned exact geometry. Record unit exponents
and coordinate origins, axis directions and numeric precision. Inventor's
`Profile.RegionProperties` API supplies area, centroid, centroidal moments
and principal information, with adjustable accuracy. The native sketch or
an analytic calculation should establish support distances and curve
properties. For arc and spline exports also record curve type/order,
endpoints, centers, radii, sweep, fit or control representation and notable
parameters. For full-curve comparison retain the native evaluator or analytic
coefficients so the investigation can enclose all parameter intervals.
A finite sample table is useful for alignment and diagnostics.
[Autodesk RegionProperties API](https://help.autodesk.com/cloudhelp/2025/ENU/Inventor-API/files/RegionProperties.htm)

User input needed at the review boundary is the Stage 2 scope decision
(initial ASCII-only or DWG and legacy targets too, and whether fit-only
belongs in the initial scope). For Stage 3, provide A–D and their reference
data. E can wait for an explicit fit-only decision. If available, provide
native CAD or manufacturer reference values for the historical C and 80 mm
profiles, and clarify which `Profil` view was meant as the material
section. Those inputs are optional for a controlled initial scope.

Deliver each shape as one folder named after its row, for example `A-rectangles`.
It contains the native part or drawing, the DXF and the DWG, the export
configuration file or screenshots of every export dialog page, and a short
text file with the Inventor version/build, the reference values listed above
and the view or coordinate notes. State in that text file that the geometry
is self-authored and may be committed to the repository.

## Independent review of Stage 1

A second agent reran the investigation on 2026-12-04 from the unchanged base
commit with the same tool versions. The checks used the documented commands
against the eleven originals verified by the manifest.

- All 99 derivation attempts reproduced with identical statuses and finding
  counts. The eight verified snapshots repeated identically. The independent
  comparison passed for all eight trials.
- The independent DWG inventories, the XRecord→SUN relation, the 56 fit-only
  spline variants, the ten R12 elevations and the ARC 163 radial residual of
  $1.0842\cdot10^{-17}$ m against a guard of $7.1054\cdot10^{-18}$ m
  reproduced. The product's 8080 plane evidence reports a deviation of
  $9.709\cdot10^{-11}$ drawing units against an allowance of
  $1.995\cdot10^{-27}$.
- The diagnostic controls reproduced: three ARC controls verified with the
  stated areas and preserved arcs, the proxy control blocked, both invalid
  files failed without a session, and both `section-profile.dxf` instances
  blocked on 16 unscoped reader warnings.

Corrections from this review:

- The XRecord, view-style and dimension-picture blocks were reclassified from
  implementation defects to contract-conformant refusals with missing scoped
  provenance (**S/F**). The reader message shows that ACadSharp did not
  resolve the existing SUN object.
- The ARC section now states that both synthetic gaps lie below the contour
  tolerance. It also names the real ten-decimal case and the tests covering
  the one-bit and owner-point boundaries.
- The crop result was stated more narrowly, and the duplicate framed DXF was
  characterized by its actual byte differences.
- The Inventor request gained reference values for the rotated copy and the
  elliptical annulus, an instruction against an offset inner ellipse, and a
  delivery list.

## Critical self-review

- I exercised each original through the same public derivation API used by
  the current UI-free implementation. Classification, crop, regions and
  explicit joins were probe decisions. A verified contour of auxiliary
  geometry or a subset of a suspected material boundary would overstate
  success, so such diagnostic trials are reported separately.
- The eight accepted original trials describe two geometries in three files,
  including duplicated content and two equivalent crop paths. This supports
  the declared line-only result and gives limited producer breadth.
- The independent source comparison verifies scoped inventories and analytic
  properties of stored vertices. It cannot certify all DWG objects, prove
  designer intent, bound the real fit-only curves, or determine whether the
  radial failure is the only downstream obstacle in `1108061.dxf`. The
  Inventor independent decoder overflow makes the native reference particularly
  important. Some `Profil` view and annotation classifications rely on
  geometry and instance context, rather than a native CAD view designation.
- The 10 µm run, targeted existing tests and diagnostic controls are
  **locally verified**. No new CI result is claimed for this investigation,
  and no release path is fully accepted. Stage 1 ends at this review.

See [Inventor baseline interim results](INVENTOR-BASELINE.md) for the twelve later exports and outstanding Block 1 evidence.
See the [independent architecture investigation](ARCHITECTURE.md) for causal
isolation on those exports, independent controls and the proposed scoped
import contract.
