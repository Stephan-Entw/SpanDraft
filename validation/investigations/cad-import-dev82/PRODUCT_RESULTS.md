# DEV-82 product-path verification

Base `d0f04e4`. Status **locally verified for the demonstrated DXF paths,
DWG acceptance blocked, CI pending**. The decisions and thresholds are the
ones in the [target architecture](TARGET_ARCHITECTURE.md) and
[Inventory baseline](INVENTOR-BASELINE.md#comparison-protocol-fixed-before-scoring).

## Implementation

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
