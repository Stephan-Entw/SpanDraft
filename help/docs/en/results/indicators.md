# Key indicators and segment comparison

The segment with the **lowest safety factor** is closest to its strength limit. Under **Results**, expand **Additional segments** to compare values along the beam.

## Read the key indicators { #indicators }

In this example, segment 1 is S235JR (Ø 40 mm, yield strength 235 MPa). Both thinner segments are 42CrMo4 +QT (Ø 30 mm, strength value 650 MPa).

<figure class="spandraft-detail" style="--screenshot-width: 16rem"><img src="../assets/screenshots/kennwerte.png" alt="Segment 1 governs at 47.7 MPa and a safety factor of 4.92. Segment 2 has 75.5 MPa and 8.61, segment 3 has 37.7 MPa and 17.2."></figure>

Segment 2 has the highest bending stress at 75.5 MPa. Its stronger material gives it a safety factor of 8.61. Segment 1 reaches the lowest factor, **4.92**, at just 47.7 MPa. That is why the summary shows 47.7 MPa.

| Indicator | Scope |
|---|---|
| **Max. deflection** | Largest resultant deflection anywhere on the beam. |
| **Max. bending moment** | Largest resultant bending moment anywhere on the beam. |
| **Governing segment** | Segment with the lowest safety factor. |
| **Max. bending stress** | Largest stress magnitude in the displayed segment. |
| **Safety factor** | Material strength value divided by the largest stress magnitude in that segment. |

For the two beam maxima, SpanDraft combines vertical and lateral components at each position. Switching [result planes](diagrams.md) leaves these magnitudes unchanged. The [report](../report.md) lists where both maxima occur.

## Why is there no governing segment? { #zero }

If all segments have zero bending stress throughout, SpanDraft shows a stress of 0 and a safety factor of ∞. All segments appear together under **Segments**.

[What do ≤ and ≥ mean?](stress-safety.md#bounds)

[Stepped shaft example — why peak moment and peak stress occur at different positions](../model/material-cross-section.md)
