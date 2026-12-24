# DEV-82 product-path verification

The [closure release matrix](#closure-release-matrix) records the current
recommendation. The earlier product runs below document their respective
baselines.

Base `d0f04e4`. Status **locally verified for the demonstrated DXF paths,
DWG acceptance blocked, CI pending**. The decisions and thresholds are the
ones in the [target architecture](TARGET_ARCHITECTURE.md) and
[Inventory baseline](INVENTOR-BASELINE.md#comparison-protocol-fixed-before-scoring).

## Implementation

The [manual acceptance guide](MANUAL_ACCEPTANCE.md) lists the consolidated
preview settings and identifies the original results superseded by later
qualified selections and repair decisions.

The [product contract](../../../docs/CAD_IMPORT.md) describes the reader,
preparation, conversion and Core measurement. The final path skips the
preview graph, uses the one directed graph for repaired joints and reuses a
validated spline definition and its placed endpoints. Known occurrence loss
is reported at the occurrence, and document-level loss remains visible.
Separated closed rings can leave the selected scope before the common-plane
and conversion checks. The approximation certificate includes the final
chords and replaces repeated line-only intersection checks for the covered
pairs. Exact line and arc output still passes the existing Core geometry
operations. The application bridge adds no assembly and packages the
existing reader dependency with its package and embedded-code notices.

## Original files at 0.01 mm

“Verified” below means that the product bridge built and measured a Core
section and the listed independent oracle passed. “Blocked” includes a
selection requiring further decisions. The deliberately excluded views of
technical sheets are outside the measured section.

| Original | Result with the agreed selection |
| --- | --- |
| A DXF | Verified both 60 × 40 mm rectangles, including the 17° principal-axis case. |
| A DWG | Blocked by the unresolved view-style loss notices in the pinned reader. |
| B DXF | Verified the eccentric-hole plate and the C section with eight confirmed quarter repairs. The open C section and the unqualified join batch were refused. |
| B DWG | Blocked by view-style loss for both choices. |
| C1 DXF | Verified the outer ellipse and saved control-point spline hole. |
| C1 DWG | Blocked by view-style loss. |
| C2 DXF | Verified both nested ellipses as one perforated section. |
| C2 DWG | Blocked by view-style loss. |
| D1 DXF | No section. The end-view trial still requires a material choice and independent cut or station evidence. |
| D1 DWG | Blocked by view-style loss and the missing cut or station evidence. |
| D2 DXF | Verified the selected 2:1 cut with one rectangular hole and identified SOLID symbols excluded. |
| D2 DWG | Blocked by view-style loss, including with the proposed endpoint edit. |
| `1108061.dxf` | No section. The repair batch still reaches an arc representation precision refusal. |
| `8080.dxf` | No section. The combined profile has separate stored elevations, additional source uncertainty and unconfirmed physical units. |
| `C-Profil-Inventor.dwg` | Blocked by DWG loss evidence. The right view still needs its own repair and mechanical reference. |
| `Profil ohne Rahmen.dxf` | The selected front projection gives no closed material section. |
| `Profil.dwg` | Blocked by source loss and unqualified fit-only or projected geometry. |
| `Profil.dxf` | The selected front projection and branched side view give no section. |
| `Profil_ohne Rahmen.dwg` | Blocked by source loss, including the SUN reference, and unresolved front-projection completeness. |
| `Zwei Viereckprofil mit Rahmen.dxf` | Verified both stored rectangles and the smaller rectangle using the anchored crop. |
| `Zwei Viereckprofile Zwei Viereckprofile.dxf` | Verified the same two contours and crop. This replay contributes no additional geometry family. |
| `Zwei Viereckprofile.dwg` | Blocked by the AC1015 XRecord reference to SUN. |
| `Zwei Viereckprofile.dxf` | Verified both stored rectangles. |

Both A rectangles also pass through an independently transcoded modern
binary DXF. This does not widen the binary R12 or general DWG scope.

## Independent mechanics and cost

The [checker](check-product.py) reads ASCII group codes directly and
compares source handles, geometry, scale, area, centroid, the complete
centroidal tensor, principal directions and both signs of section modulus.
The B C-section reference integrates its repaired line and circular-quarter
path with Green's identities and analytical support extrema. It bounds the
independently computed source edit by approximately `1.0e-13 mm`. The shipped
path reported `1.053e-13 mm` of repair bound and approximately
`2.53e-13 mm` of separate metre representation error. The cap in the
per-file trial is the confirmed experimental `0.0001 mm`.

C1 uses exact rational polynomial integration of the independently decoded
saved, unit-weight spline spans. The outer ellipse supplies analytic support
extrema. C2 uses closed-form ellipse moments and support. Both cases meet
the predeclared accuracy thresholds at all three requests. Area and tensor
errors decrease from the coarsest to the finest request. C2 has a plateau
between the first two requests because they retain the same dyadic chords.
Repeated decisions in one immutable session give the same snapshots.

| Section at 0.01 mm | Independent area (mm²) | Relative area error | Tensor error divided by largest principal moment | Chords | Observed time through Core |
| --- | ---: | ---: | ---: | ---: | ---: |
| B repaired C | 310.0686702 | 3.7e-14 | 3.8e-14 | 0 | 15 ms |
| B plate | 2380.365046 | 2.9e-15 | 3.8e-15 | 0 | 4 ms |
| C1 | 102.6748772 | 5.2e-4 | 5.1e-4 | 904 | 106 ms |
| C2 | 101.3163631 | 2.6e-5 | 5.1e-5 | 1024 | 108 ms |
| D2 cut | 1075.2 | 1.3e-15 | 1.6e-15 | 0 | 1 ms |

These are individual Windows x64 .NET 10 observations after placement.
The first A result takes about 42 ms in a new process and its following
rotated result about 1 ms. The two curved cases at 0.0025 mm take about
0.19–0.26 s. Estimated retained and charged import data for the two curved
cases at 0.01 mm is about 1.8–2.0 MB. These values exclude decoder peak
memory and are not latency guarantees.

## DWG and remaining gates

The production reader uses the existing ACadSharp 3.8.60 progress API to
recover the original INSERT extension-dictionary declaration. This
recovers more evidence than the materialized object graph alone.
Independently authored controls converted by ODA File Converter to AC1032
are readable. LibreDWG confirms the declared `SPATIAL` slot with either a
proxy referring to a LINE or an XRecord referring to a LINE. Both refuse
through the product API. The root-display control preserves a proxy
reference to a STYLE and is conservatively refused by the pinned reader.

The [minimal investigation patch](dwg-dependency-prototype.patch) was
built against ACadSharp `3a6bc591` and CSUtilities `07a173b3` outside the
repository. It adds a read-stage view of dictionary keys and bounded opaque
handle payloads. On A it recovered the six slots of each view-style payload,
all null or references to STYLE or LTYPE. On the two modern proxy controls
it recovered the distinct LINE and STYLE targets. Queueing XRecord handle
targets allowed the historical AC1015 target to be read as a SUN owned by
its XRecord. This is diagnostic evidence on the prototype. The pinned
production binary has no equivalent API for those payloads or for this
unvisited SUN target. The remaining DWG acceptance cases require a
supported route to that evidence and independent end-to-end reruns.

Quarter repair remains scoped to one horizontal line-and-quarter ring.
Unproved mixed analytic and approximated junctions, more general plane
repairs, fit-only splines and drawings without a complete material-cut
decision remain outside the verified scope. The tests exercise missing
or wrong-type clips, provenance controls, an actual gap and a smaller
repair cap, tangency, extra circle roots, a cubic loop, a second adjacent
spline intersection, a thin wall and distinct planes at the selected
material footprint. A full qualification was not obtained.

## Local repository verification

The Windows Release solution and its six test modules passed. The Python
tooling suite passed 71 tests. The independent Solver suite passed 469 tests
and the acceptance run passed its source-hash check and all cases. The
Solver run used the exact Git archive bytes of the unchanged sources and
references because the Windows worktree had CRLF endings in hashed inputs.
No reference changes were needed.

The staged diff, ignored-source, third-party notices, toolbar icons and
offline help asset checks passed. The additional app-icon byte check
reported the same PNG and ICO mismatch on the unchanged `d0f04e4` archive
on Windows. The macOS app-icon check remains part of CI.

## Reproduction

Build `CadImportProbe.csproj` in Release. The regular invocation takes an
originals directory and an external capture directory. Run the Inventor
case at `--tolerance-meters 0.00001`, then `0.000005` and `0.0000025`.
Pass the originals and the three capture directories to `check-product.py`.
Use `--practice <originals> <captures>` for historical rectangles, and
`--binary-a <ASCII original> <binary-product capture>` for the binary
replay. Verify originals against the two SHA-256 manifests.

Use the [control generator](reader-controls.py) with the rectangle seed
from [architecture-control.py](architecture-control.py). Convert the three
reader controls with ODA in ACAD2018 DWG mode without audit. Decode each
with LibreDWG and name the JSON files `<control>-libredwg.json`. Run the
regular probe on the modern DWGs and pass the two output directories to
`check-product.py --dwg-controls`.

To reproduce the separate reader experiment, apply the patch with
`git apply --unidiff-zero` to the pinned ACadSharp source checkout, initialize
its pinned CSUtilities submodule and build for `net10.0`. Subscribe to
`DwgReader.OnProgress` and read `PrototypeDictionaryEntries` and
`PrototypePayloadHandles` at `ReadStage.Read`. Resolve targets using
read-stage source handles and compare with the independent decoder. Keep
the patched binary and all captures outside this repository.

## Experimental consistent analytic arcs on historical 8080

The archived experiment used the original listed in
[ORIGINAL-SHA256SUMS](ORIGINAL-SHA256SUMS). The centre-radius adjustment
and its dedicated probe mode were retired during consolidation.
The probe selects the ten closed model-space polylines and runs at
0.001 m per drawing unit, with a contour tolerance of 0.01 mm and an XY
plane tolerance of 0.0001 mm. It retains reader notices and uses no
connection repairs or circular approximation. The experiment mapped import IDs to DXF handles and recorded both source
segment indices for every ARC–ARC joint.

Of 388 arcs, 210 passed the original conversion and were identical with the
option enabled. Of the 178 radial refusals, 177 received an analytic
representation. Core constructed all 387 individually available arcs. The
bounded search for zero-based segment 599 of handle `52F` found no radius
and centre pair satisfying both radial guards and the Core radius checks.

Maximum adjustment bounds were 1.388e-17 m for centre change, 1.171e-17 m for
radius change and 7.612e-17 m over the whole adjusted arc. The largest full
per-arc conversion bound was 3.016e-16 m, plus a separate plane bound of
1.021e-13 m. A completed section error bound was unavailable.

All 136 ARC–ARC joints had distinct supports and a nonzero exact squared
radial residual on **each** support. For example, the joint from segment
63 to segment 0 of handle `3F7` had exact residuals
`-35995324055124573 / 2^120` and `-256440705826040689 / 2^128` square
metres. A small nonzero radial residual passes distance-based individual
checks while failing the equality required by the joint predicate. The
failed joints occurred on handles `3F7`, `451`, `49F` and `4ED`
(32 each), and `439`, `445`, `493` and `4E1` (two each).

The full product entry point stopped on the radial refusal at `52F:599`
before material validation and Core section construction. The expected
outer boundary and nine holes remain unverified. The separate joint scan
establishes an additional blocker under the existing exact predicate.

## Selective circular approximation on historical 8080

Run the Release probe with
`--selective-arc-approximation <original DXF> <external JSON report>`.
It selects all ten closed polylines, keeps the previous analytic conversion,
and applies the existing chord subdivision only to circular arcs in contours
with an analytic radial refusal or an unproved shared arc point. This run uses
the same confirmed scale and XY plane tolerance as above and no connection
repairs. The report records separate placement and product-import timings.

| Contour tolerance (mm) | Exact lines | Analytic arcs | Approximation chords | Stage 5 bound (mm) | Existing blocker |
| ---: | ---: | ---: | ---: | ---: | --- |
| 0.01 | 2,678 | 16 | 5,952 | 0.002409572 | Import data budget while creating projected hull controls |
| 0.001 | 2,678 | 16 | 16,000 | 0.000240958 | Two million pair visits in the approximation topology proof |
| 0.0001 | 2,678 | 16 | 51,200 | 0.000024350 | Import data budget while creating projected hull controls |

These counts describe the input to topology refinement. The pre-refinement
conversion bound was 1.713e-13 mm at all three tolerances, alongside the
independent plane bound of 1.021e-10 mm. The three product calls returned
`ResourceFailure / ResourceLimit` before material classification or Core.
No final topology, section error bound or Core property deviations can be
reported. The resource limits and geometric validation were retained.

Run `python arc-approximation-reference.py <original DXF> <probe report>`
for the independent reference obtained from line and circular-arc Green
integrals on the stored vertices and bulges. Taking `52F` as the outer
boundary and the other nine contours as holes gives 1549.079190 mm²,
centroid at the DXF origin to the displayed precision, and centroidal
`Iy = 1147291.231544 mm⁴`, `Iz = 1147291.231849 mm⁴` and
`Iyz = -0.0000581340 mm⁴`. This calculation assumes the intended roles
of those contours.

### Topology resource trace at 0.01 mm

The table uses zero-based refinement passes and the section run's estimated
data charges in bytes. Its available budget was 259,823,744 bytes after the
placement and candidate charges. Control hulls are the projected control
arrays, including exact lines and excluding the 16 analytic arcs, whose
entries carry bounds without control arrays.

| Pass | Segments | Source approximation hulls | Projected control hulls built | Geometric pair tests | Early exclusions | Charge on entry | After hulls | After pair tests | After subdivision | Segments split |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 0 | 8,646 | 5,952 | 8,630 | 7,652 | 113,432 | 8,023,648 | 15,559,872 | 15,661,248 | 17,461,440 | 1,056 |
| 1 | 9,702 | 7,008 | 9,686 | 9,764 | 126,205 | 17,461,440 | 25,960,736 | 26,162,720 | 29,489,952 | 2,104 |
| 2 | 11,806 | 9,112 | 11,790 | 13,972 | 151,667 | 29,489,952 | 39,908,096 | 40,312,064 | 46,702,720 | 4,208 |
| 3 | 16,014 | 13,320 | 15,998 | 22,388 | 202,589 | 46,702,720 | 60,958,560 | 61,766,112 | 74,278,368 | 8,412 |
| 4 | 24,426 | 21,732 | 24,410 | 39,212 | 304,413 | 74,278,368 | 96,205,952 | 97,820,672 | 122,575,552 | 16,820 |
| 5 | 41,246 | 38,552 | 41,230 | 72,852 | 508,021 | 122,575,552 | 159,842,976 | 163,072,416 | 212,317,216 | 33,640 |
| 6 | 74,886 | 72,192 | 39,981 partial | 0 | 0 | 212,317,216 | 259,823,664 at refusal | — | — | 0 |

The sweep processed 1,572,167 candidate visits and sent 165,840 to geometric
tests. Early exclusions cover expired active entries, wholly analytic pairs,
and disjoint bounding boxes. The two-million-visit limit was still available
when the data budget blocked the next 592-byte hull charge. The six completed
passes charged 99,904,512 bytes for hull construction. These per-pass hulls
become unreachable after each proof call, but their estimates remain in the
cumulative `Charge` counter, alongside the charges for marked splits and
replacement ring data. The counter measures estimated charges and is distinct
from process memory consumption.

Every subdivision came from an unsuccessful separation test for nonadjacent
segments. The control ordering and adjacent-pair proofs produced no splits.
For example, the retained minor arc `6F:616` and the approximated arc
`451:31` are on different contours. In the original DXF XY coordinates the
end vertex of `451:31` is approximately (-21.653152112, -14.232237167) mm.
Exact rational calculations from the stored decimal DXF values place it on
the arc side of the chord of `6F:616`, opposite the circle centre (signed
chord determinants -8.048080414 and +36.821408814 mm²). The point also lies
strictly inside the supporting disk by 29.001583115 mm² in squared radius.
It therefore lies inside the convex hull of the retained arc. The strict
linear projection separation tested by `Separate` cannot succeed for any
subdivision retaining that endpoint. The hull overlap by itself does not
establish an intersection of the actual curves.

The resource costs amplify this repeated proof failure. Pair filtering or
different accounting of temporary hulls would leave the demonstrated pair
unprovable by the current predicate. This investigation retained the proof
and the limits and stopped before proposing a different geometric predicate.

### Radial separation at 0.01 mm

Reproduce the product run with
`--selective-arc-approximation <original DXF> <external JSON report> 0.00001`.
Temporary topology tracing confirmed that all four previously unproved
chord pairs from `451:31` against analytic `6F:616` passed the new radial
test. The test only handles nonadjacent pairs with an approximated source
hull and an analytic circular support. The projected positive-weight
control hull encloses the source. The stored and predicate endpoints
enclose the output chord separately. The test adds the analytic conversion
and repair allowances to each radial distance upper bound and requires a
strict inequality. This direct enclosure of both curves requires no
additional chord error allowance. The XY projection already encloses
in-plane numerical errors. Vertical reconciliation does not change it.

The first proof pass certified all pairs with the same 121,084 visits and
7,652 geometric pair tests as the baseline first pass. It marked zero
splits, compared with 1,056 in the baseline first pass. The previous run
completed six passes and reached 74,886 segments before the data budget
stopped the seventh pass. The new run retained 8,646 segments, including
2,678 exact lines, 16 analytic arcs and 5,952 chords. The section run had
charged 15,559,872 bytes after the proof, and the final total estimate
including placement and candidate calculation was 27,785,984 bytes. The
existing limits were retained.

The regular product entry point verified one outer contour (`52F`) and nine
holes with Core in about 2.04 s, excluding the initial placement. The final
contour error bound was 0.002409571490 mm. Compared with the independent
reference, area was 1549.119495595 mm² (+0.040305358 mm², +0.002602%).
Centroidal `Iy` and `Iz` each increased by 14.289354 mm⁴ (+0.001245%).
The changes in both principal moments were also 14.289354 mm⁴ at this
precision. `Iyz` changed by +6.806e-10 mm⁴. After translating back to DXF
coordinates, both centroid coordinate differences were below 6e-15 mm
relative to the computed reference.

## Automatic product replay on feat/DXF-Import

Use the Release probe with `<originals directory> <capture directory>
--automatic`. The investigative selection recipes supply confirmed
millimetres, drawing ratios and the previously qualified repair consents.
No technical preparation flags are used by the automatic API. For the
historical 8080 original use `--automatic-8080 <DXF> <JSON output>` and the
independent `arc-approximation-reference.py` checker. At the time of this
baseline, this mode explicitly approved the eligible XY shift. The updated
authorization replay is recorded below.

Both 8080 results were Verified including Core, with outer handle 52F and
nine holes. Both retained 2,678 analytic lines and 16 analytic arcs.

| Contour tolerance (mm) | Chords | Total error bound (mm) | Area delta (mm²) | Iy and Iz delta (mm⁴) | Through Core (s) |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 0.01 | 5,952 | 0.002409572 | +0.040305358 | +14.289354 each | 2.19 |
| 0.001 | 16,000 | 0.000240957 | +0.003282326 | +1.069287 each | 4.01 |

The 0.01 mm run reproduced the previous topology, chord count and error
bound. The 0.001 mm run now passes using the radial proof, which was absent
from the earlier resource-limited run at this tolerance. The geometric
error bounds include the XY displacement and are distinct from the area
and inertia differences against the independent DXF integrals. The JSON
records runtime through Core as well as placement time. These measurements
from before the final authorization change include plan preparation and the
approved run and exclude user response time.

Qualified replays covered both rectangle variants, the eccentric-hole
plate, both C sections, ellipse and spline contours, the framed and
unframed historical profiles in DXF and DWG, multiple-section drawings,
D2 at 2:1 and 1108061. Across 33 qualified replay paths the reported
Core properties and hole counts matched the consolidated results. D1 retained 119 available analytic preview curves in
each format with partial placement coverage and remained a reader and
preview check. Independent full-section mechanics are unavailable for the
historical front profiles, C-Profil-Inventor and 1108061.

### Final authorization replay based on 36014ec

Run the same automatic reference commands. The 8080 mode now calls the
automatic product path once per tolerance with no approval object. Starting
preparation authorizes the existing qualified XY projection. Its measured
displacement and all downstream validations remain in the result. The
desktop preview uses valid visible units and scale, shows indicative XY
dimensions from the selected preview bounds before preparation and still
requires revision-bound consent for actual connection repairs.

All 33 previously qualified paths reproduced the same Core properties, hole
counts and complete error summaries, including D2 with millimetres and 2:1.
The sum of the measured import times for those paths was 1.56 s on the
baseline and 1.57 s on the updated local run. These are elapsed-time
observations rather than a performance acceptance criterion.

| 8080 contour tolerance (mm) | Authorization requests | Result | Prior → updated time through Core |
| ---: | --- | --- | ---: |
| 0.01 | None | Verified, one outer contour and nine holes | 2.19 → 2.04 s |
| 0.001 | None | Verified, one outer contour and nine holes | 4.01 → 4.04 s |

Both 8080 runs matched the prior segment counts, Core properties and
complete error summaries. Compared with the independent DXF integrals, the
area deviations remain +0.002602% and +0.000212% respectively. The time
comparison excludes initial read and placement. D1 remains a reader and
preview check. The independent full-section reference gaps listed above
remain open.

## Closure comparison criteria

The remaining comparisons use the [predeclared Inventor investigation
criteria](INVENTOR-BASELINE.md#comparison-protocol-fixed-before-scoring).
The scope is the selected material boundary in the stored drawing, with
millimetres confirmed at 1:1, in the source XY frame. Exact paths use
1e-6 mm for coordinates and 1e-8 relative for mechanics with the stated
absolute floors. Approximated paths require the continuous 0.01 mm
physical enclosure, 0.01 mm centroid agreement, 0.1% for area, tensor and
principal moments and 0.2% for directional section moduli. Use 0.1% of the
largest reference principal moment as an absolute floor for approximated
tensor components near zero. These limits retain the existing study's
mechanical accuracy targets and physical contour budget.

Require unique closed source cycles, matching outer and hole membership and
a verified product topology. Source endpoint differences up to 1e-6 mm
may be included as explicit straight connectors in the reference integral.
This is the existing exact-path coordinate limit, below the product's
connection limit and four orders below the contour budget. Missing,
ambiguous or materially displaced endpoints require separate intent
evidence. Compare the principal direction modulo 180 degrees only when
the tensor perturbation divided by the principal eigenvalue gap supports
the existing 0.01 degree criterion. Otherwise compare principal values and
evaluate section moduli in the reported directions using independent
support distances. This avoids assigning a unique direction to an
approximately isotropic tensor.

## Independent closure results

The [closure checker](check-closure.py) reads ASCII group codes directly and
DWG geometry from LibreDWG 0.14 JSON. LibreDWG returned exit 0 for each of the
three DWGs. It supplies the stored entities for the chosen sections only.
For each historical front, the two selected INSERTs have unit scales, zero
rotation and insertion points coinciding with their respective block bases.
The six centre marks are excluded. The right-hand C uses its 20 model-space
entities and 1108061 uses the 172 stored contour entities. The source cycles
are assembled by unique mutual endpoint proximity, with the largest closing
segment below 1e-10 mm. Independent winding checks at boundary witnesses
confirm the outer and hole assignments, which match the verified product
rings by source handle. Signed Green integrals of the original lines
and circles or arcs yield the mechanics. Analytic circle supports and line
endpoints supply extreme fibre distances. The bound compares retained
analytic segments and uses endpoint displacement plus sagitta for the
polygonal segments, with complete directed angular coverage checked.
The product's separate topology and total physical error checks still apply.

All six exports passed at 0.01, 0.005 and 0.0025 mm. The three significant
digits shown for the bounds are rounded up. Values for the four historical
fronts agree to the shown precision, with each DWG decoded independently.
Centroids are expressed in drawing XY at the selected physical scale.
Moment order is Iy, Iz, Iyz and then I1, I2. The four moduli follow the
positive and negative sides of axis 1, then axis 2.

| Stored material section | Outer + holes | Area (mm²) | Centroid (mm) | Centroidal and principal moments (mm⁴) | Section moduli (mm³) |
| --- | --- | ---: | --- | --- | --- |
| Historical front, framed and unframed, DXF and DWG | 1 + 13 | 1270.372339 | (129.287754, 193.872569) | 666805.376, 668173.795, +449235.392 / 1116725.499, 218253.672 | 20296.496, 20265.902, 8743.092, 8584.487 |
| C-Profil-Inventor DWG, right view | 1 + 0 | 311.167432 | (220.943060, 123.581486) | 259930.334, 82607.952, ≈0 / 259930.334, 82607.952 | 6931.476, 6931.476, 3676.673, 4711.872 |
| 1108061 ASCII DXF | 1 + 5 | 2686.516392 | (≈0, ≈0) | 1899748.840925, 1899748.840929, −0.000097 / 1899748.841024, 1899748.840830 | 34597.244 on each side in the reported directions |

| Section at 0.01 mm | Independent continuous bound (mm) | Area delta (mm²) | Centroid distance (mm) | Maximum absolute tensor or principal delta (mm⁴) | Maximum relative modulus error |
| --- | ---: | ---: | ---: | ---: | ---: |
| Historical front, worst of four | 0.00112 | −0.0217623 | 0.0004792 | 50.691 | 0.00299% |
| C-Profil-Inventor | 2.17e-13 | +1.05e-11 | 5.43e-14 | 1.08e-8 | 4.0e-12% |
| 1108061 | 0.00121 | +0.0712624 | 6.11e-12 | 28.817 | 0.00170% |

The bounds for the front and 1108061 fell to 0.000280 and 0.000302 mm
at the finest request. The finest area and moment deviations were smaller
than at the coarsest request. Intermediate deviations were nonmonotone
for some quantities as individual boundary contributions changed. The
principal gap of 1108061 is about 0.000194 mm⁴ on a 1.90e6 mm⁴ scale.
The principal direction is unscored and the principal values and directional
moduli pass. The C section stays analytic at all three requests.

These are references for the chosen stored drawing regions. Native Inventor
or manufacturer nominal properties, use of arbitrary views as cuts and
automatic interpretation of frame and view graphics are outside the evidence.
The earlier 33 reference replays and the user's manual acceptance of the
rectangle, 8080, historical profile and D2 carry forward. The application
change in this closure is the menu label.

## Closure release matrix

Go qualifies the stated path after the full CI gate. Restricted Go
qualifies only the listed codec, geometry and decisions. No-Go identifies
an intentional refusal or the missing evidence for a wider claim.
The reader is ACadSharp 3.8.60. See the [DEV-79 reader audit](../cad-readers/README.md),
the [DEV-81 product contract](../../../docs/CAD_IMPORT.md) and the
[DEV-82 manual selections](MANUAL_ACCEPTANCE.md). The exact and approximate
criteria above apply to their respective independent section references.
Reader and placement tests use the separate limits in the reader audit.

| Format and path | Reader and geometry evidence | Preparation and decisions | Independent evidence and recommendation |
| --- | --- | --- | --- |
| ASCII DXF AC1015 and AC1032, exact planar sections | Stored LINE, ARC and CIRCLE contours through Core, including A and B, historical rectangles and D2 | Choose one region and required holes, exclude identified annotations, enter units or view ratio. Confirm qualified compound repairs where offered. D2 uses 2:1. | Analytic rectangles, eccentric hole, repaired C and rectangular cut. **Go** for these demonstrated families. |
| ASCII DXF AC1032, stored curved C1 and C2 | Closed planar ELLIPSE and saved cubic control-point SPLINE through Core | Select the two material contours and scale. The pipeline bounds approximation. | Analytic ellipses and exact rational integration of the stored unit-weight spline spans with three tolerances. **Go** for these demonstrated representations. General rational SPLINE qualification remains at evaluator and bound level. |
| ASCII DXF AC1009, 8080 legacy directed POLYLINE and bulges | Stored direction oracle and ten closed rings through Core at 0.01 and 0.001 mm | Select all ten rings, verify mm, authorize bounded XY reconciliation by starting preparation. Selective polygonal conversion keeps valid analytic arcs in other rings. | Independent original-DXF integrals and continuous product error certificate. **Restricted Go** for this legacy geometry and qualified XY path. Earlier and other untested legacy versions, binary R12 and general projection remain outside this scope. |
| ASCII DXF AC1015 historical fronts and 1108061. DWG AC1015 for the two historical fronts | DXFs complete, DWGs partial with selected occurrence resolved. Four front exports and 1108061 reach Core. | Select material outlines and holes, omit frame, adjoining views and centre marks, set mm at 1:1, confirm proposed connections. Only affected closed contours use certified chords. | Independent six-export closure study including arc and chord bounds. **Restricted Go** for these selected stored sections and the measured repair paths. The unsupported side view and arbitrary partial DWG coverage remain excluded. |
| Binary DXF AC1032, A rectangles | Both the plain and turned rectangles reach Core after independent transcoding | Select one region and confirm scale. | Independent stored-line and analytic section reference carried from A, with separately verified binary input. **Restricted Go** for the demonstrated modern binary planar LINE path. Reader-only controls for other geometry or versions do not widen it. |
| DWG AC1032, Inventor A, B, C1, C2, D2 and historical right-hand C | Selected contours reach Core even with partial document coverage. D1 has preview coverage only. | Confirm view, region and scale. Confirm the bounded repair for the C sections and DWG D2 where required. | A uses independently decoded endpoints, B/C1/C2/D2 carry the qualified geometry and mechanics references with the counterpart check, and the historical C has its own DWG integral. **Restricted Go** for these selections with scoped ancillary evidence. A general DWG dependency/completeness claim remains **No-Go**. |
| DWG AC1015 detached rectangle and DWG AC1014 R14 | The selected R2000 rectangle reaches Core. R14 and R2000 reader and placement fixtures preserve their audited fields. | Require explicit region and units and preserve unresolved dependency diagnostics. | The R2000 rectangle adds successful replay and independent handle inventory. Scope here carries only the separately checked R2000 fronts above. R14 has no independently qualified final section. **No-Go** for broad historical DWG support. |
| Transformed blocks, independently authored placement controls in ASCII DXF AC1015, binary DXF and ODA DWG AC1014, AC1015 and AC1032, plus AC1009 bridge | Translation and rigid orientation through the A rectangles and historical front translation paths. AC1009 bridge exercises a mirrored, 90° turned and raised analytic profile with independently known Core properties and explicit test-local endpoint choices. Placement oracles cover nesting, offset bases, tilted OCS, mirror at 90°/270°, anisotropy and composed shear. | Known selected occurrence, verified units, actual repairs require consent. | **Restricted Go** for independently measured selected rigid/translation cases above. **No-Go** for advertising arbitrary nested, reflected, tilted, anisotropic or sheared sections through automatic preparation. The lower-stage oracles and bridge do not qualify that whole path. |
| Fit-only SPLINE, DXF or DWG | Stored fields and narrow reconstruction tests, with product refusal when relevant | A selection may proceed where the spline is proven outside it. | Continuous native reference and producer-specific meaning of tangents remain unqualified. **No-Go** where the spline contributes to the section or relevance is unresolved. |
| Combined necessary plane and connection repair, relevant loss, unknown effects and D1 | Combined repair and unresolved relevance remain blocked. D1 AC1032 DXF/DWG retains 119 analytic preview curves each. | Establish material cut and resolve real scope conflicts. Starting preparation authorizes qualified plane reconciliation alone. | **No-Go** for combined repair, unresolved coverage or a D1 section. D1 remains a reader and preview check. These boundaries block affected candidates. They do not block release of the listed qualified paths. |

## Windows CI closure

- **Help menu.** Runs [#254](https://github.com/Stephan-Entw/SpanDraft/actions/runs/47523848606/job/145685836279),
  [#255](https://github.com/Stephan-Entw/SpanDraft/actions/runs/47540270386/job/145736745077)
  and [#256](https://github.com/Stephan-Entw/SpanDraft/actions/runs/47541385263/job/145740211173)
  show the extra CAD menu item and its German header in both cultures.
  Windows reproduced both failures. The menu now uses the existing
  localization resource and the test checks the complete ordered menu
  using literal labels for each culture. The document/window assertions
  and the CAD preview-window test pass. Giving English the German string
  again failed only the English row at the CAD menu position.
- **Activation IPC.** In #255 the second request returned null. The
  original test passed 30 of 30 bounded Windows repetitions, so the exact
  CI interleaving remains unconfirmed. The hook awaits the first served
  connection while the replacement listener already exists. The original
  test released its empty probe as the hook completed and started the
  next request as soon as the probe connected. A diagnostic run that
  waited for a handoff of the already-disposed probe timed out on Windows,
  showing why probe connection alone is an insufficient checkpoint.
  The corrected test keeps the same probe connected through a valid
  request and Retry response before sending a further valid request
  through BrokerClient. The broker and timeout values stay as before.
  Moving listener creation after the hook failed the corrected test at
  the endpoint reachability assertion. The corrected test passed 30 of
  30 Windows repetitions and the 14-test activation class passed.

## Closure reproduction and disposition

On Windows, start from `3303cc1` with the closure changes. From the
repository root use the solution Release build and the xUnit runners:

```powershell
dotnet build SpanDraft.sln --configuration Release --no-restore -m:1 -p:UseSharedCompilation=false
dotnet tests/SpanDraft.Desktop.Tests/bin/Release/net10.0/SpanDraft.Desktop.Tests.dll -class '*DesktopDocumentTests' -class '*CadImportPreviewTests'
dotnet tests/SpanDraft.Platform.Tests/bin/Release/net10.0/SpanDraft.Platform.Tests.dll -class '*ActivationTests'
dotnet tests/SpanDraft.Tests/bin/Release/net10.0/SpanDraft.Tests.dll -class '*CadSectionImportTests' -class '*CadImportSectionBridgeTests' -class '*CadFitSplineTests'
```

For the IPC repetition, invoke the Platform runner with
`-method '*NextListenerExistsBeforeAServedConnectionIsReleased'`
30 times, recording each exit code. For repository completion checks
run `bash scripts/agent verify diff` and
`bash scripts/agent verify ignored-sources`.

For the independent closure study use a private input directory containing
only the six source files in the closure table and a separate private
output directory. Build the [probe project](CadImportProbe.csproj) in
Release and set `$probe` to its Release DLL. Decode the three DWGs with
LibreDWG 0.14 as shown and retain each decoder log. The checker verifies
the [original hashes](ORIGINAL-SHA256SUMS) and reports the reference values
and signed deltas to stdout. Keep captures and decoder output in the private
working directory.

```powershell
$stage = 'validation/investigations/cad-import-dev82'
dotnet build "$stage/CadImportProbe.csproj" --configuration Release
if ($LASTEXITCODE) { throw 'Probe build failed' }
$probe = "$stage/bin/Release/net10.0/CadImportProbe.dll"
foreach ($file in Get-ChildItem -LiteralPath $inputDir -Filter '*.dwg') {
  dwgread -O JSON -o "$scratch/$($file.Name).json" $file.FullName *> "$scratch/$($file.Name).log"
  if ($LASTEXITCODE) { throw "LibreDWG failed for $($file.Name)" }
}
$tolerances = [ordered]@{'0.01'='0.00001'; '0.005'='0.000005'; '0.0025'='0.0000025'}
foreach ($mm in $tolerances.Keys) {
  dotnet $probe $inputDir "$scratch/$mm" --automatic --tolerance-meters $tolerances[$mm]
  if ($LASTEXITCODE) { throw "Probe failed at $mm mm" }
  python "$stage/check-closure.py" $inputDir $scratch "$scratch/$mm" $mm
  if ($LASTEXITCODE) { throw "Reference comparison failed at $mm mm" }
}
```

The closure checker rejected independent perturbations of the reported area,
hole roster and output coordinates. Windows Release, the 7 targeted Desktop
tests, 14 activation tests and 91 targeted CAD tests passed. The repository
diff and ignored-source checks passed. The existing recovery tests emit
two xUnit1031 warnings on a rebuild. The added tolerance option belongs to
the investigation probe. The shared test infrastructure and CI gate are
unchanged.

**Recommendation: restricted Go for the demonstrated import scope, locally
verified and CI pending.** Defer completion of DEV-82 until the closure
evidence has been accepted and the full CI run for the eventual commit
is green. The unchecked transform combinations and format/geometry
extensions remain outside that scope. Broad DWG completeness and the
combined necessary plane/connection repair would require additional
evidence or product work before expanding the scope.
