# Stepped shaft

This shaft rests on two supports. The bearing seats at the ends are 30 mm in diameter and the middle portion is 40 mm. The three segments show how a change of section affects which segment governs.

[Download the example](../assets/examples/abgesetzte-welle.spandraft)

<figure class="spandraft-sketch"><a href="../assets/screenshots/beispiel-welle.png"><img src="../assets/screenshots/beispiel-welle.png" alt="Shaft with shoulders at 100 and 300 mm and a point force at 150 mm."></a></figure>

| Input | Value |
| --- | --- |
| Segments | Ø 30 mm × 100 mm long · Ø 40 mm × 200 mm long · Ø 30 mm × 100 mm long |
| Material | 42CrMo4 +QT in all segments |
| Supports | Pin A at 0, roller B at 400 mm |
| Load | Point force F1 = −5,000 N at 150 mm, self-weight off |

## Why does segment 1 govern?

The largest bending moment occurs under the force in the thicker segment 2. At the shoulder at 100 mm, segment 1 has a smaller section modulus. Despite the lower moment, this gives the highest nominal stress. See [Compare segments](../results/indicators.md).

!!! warning "Stress concentration at the shoulder"

    SpanDraft calculates the nominal stress *σ* = *M* / *W* in the segment. The actual shoulder produces a local stress concentration that depends on the fillet radius. The calculation excludes this effect.

## Try it

- In [Beam sections](../projects/segments.md), increase the diameter of segment 1 to 36 mm. Segment 2 now governs under the force, with about 74.6 MPa compared with 68.2 MPa in segment 1.
- In the starting model, reference F1 to segment 2. The distance from the shoulder is 50 mm. Check the right support’s [end reference](../model/positions.md) before extending segment 1 by 20 mm. The force moves to 170 mm.
