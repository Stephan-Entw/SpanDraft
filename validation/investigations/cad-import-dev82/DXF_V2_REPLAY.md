# DXF-V2 replay of the import evidence

The import pipeline of `feat/DXF-Import` at `9557e61` was moved to the current
section kernel. This record repeats the [product evidence](PRODUCT_RESULTS.md)
with the unchanged criteria. The historical documents in this directory keep
their original wording, including the bending axis choice that no longer exists.

Environment: macOS arm64, .NET 10.0.14, Python 3.15, ACadSharp 3.8.60.

## Originals

All eleven files of [ORIGINAL-SHA256SUMS](ORIGINAL-SHA256SUMS) were available and
match their hashes. Each ran at 0.01, 0.005 and 0.0025 mm with the recorded
selections, 318 attempts in total.

| Section | Result at 0.01 mm | Independent check |
| --- | --- | --- |
| Historical front, DXF, framed and unframed | 13 holes, 1270.350577 mm² | Passed at all three tolerances, same deviations as recorded |
| Historical front, DWG, framed and unframed | 13 holes, 1270.350577 mm² | Equal to the DXF result. LibreDWG decoding not repeated |
| 1108061 | 5 holes, 2686.587655 mm² | Passed at all three tolerances, same deviations as recorded |
| 8080, all ten polylines | 9 holes, 2,678 lines, 16 arcs, 5,952 chords, 1549.119496 mm² | Area +0.002602 % against the independent integrals, +0.000212 % at 0.001 mm |
| C-Profil-Inventor, DWG | No hole, 8 arcs, 311.167432 mm² | Equal to the recorded reference. LibreDWG decoding not repeated |
| Two rectangles, three DXF files | 3000 mm² and 3186.819264 mm² | Passed at all three tolerances |
| Two rectangles, DWG | 3000 mm² and 3186.819264 mm² | Equal to the DXF result |

The product deviates from the recorded pipeline in two selections. The C section with
explicit joins was refused because of its tangent joints and now gives the same
area as the qualified repair. The outer 8080 polyline alone differs in the
eleventh digit of its error bound, because bulge centres are computed from
their first vertex.

## Axis expectations

The recorded axes used the import deviation. The current kernel uses the stored
geometry alone. The rectangles and the repaired C section have Y and Z. The
fronts have U and V as before. 1108061 carries a coordinate residue with a
product moment of about −1e-4 mm⁴ at 1.9e6 mm⁴ and is therefore reported with U
and V. Its section moduli were checked in the reported directions.

## Distance from the drawing origin

The real profiles 1108061, 8080, C-Profil-Inventor and the unframed front were
moved by up to 1.6e9 mm. The reference is the import of the same moved and rounded
coordinates after the exact shift back, which contains the rounding of the file and
nothing else.

| Pipeline | Behaviour |
| --- | --- |
| Before | All arcs of 1108061, 8080 and the front became polygons from 1.6e4 mm. 1108061 was refused from 1.6e5 mm and 8080 from 1.6e7 mm. |
| Now | Every case is verified at every distance. Areas of 1108061, 8080 and the C section agree with the reference to about 1e-11 relative. |

In the front, the selection of polygonal contours still varies with the last bit of the
turned block coordinates. Areas then differ by 0.011 mm², within the certified
contour error of 0.0022 mm.

## Tangent joints

200 random decimal contours per row, dimensions to 0.01 mm:

| Contour | Refused before | Refused now |
| --- | ---: | ---: |
| Slot, upright | 4 | 0 |
| Slot, turned by 0.3 rad | 4 | 0 |
| Rounded rectangle, upright polyline | 122 | 0 |
| Rounded rectangle, turned by 0.3 rad | 4 | 0 |
| Rounded rectangle, LINE and ARC | 146 | 0 |

## Not repeated

- The twelve Inventor exports of [INVENTOR-SHA256SUMS](INVENTOR-SHA256SUMS) were not
  available. This leaves A, B, C1, C2, D1 and D2 with the 2:1 scale open as originals.
  Repository fixtures cover their geometry families.
- The independent DWG decoding with LibreDWG.
- The manual acceptance of the window.
