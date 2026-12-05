# DEV-82 product-path verification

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
