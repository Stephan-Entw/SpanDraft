# Cantilever beam

A cantilever is fixed at one end. Here a distributed load and self-weight act along its full length. Rotate the section to see how deflection and bending stress change while the load and section geometry stay the same.

[Download the example](../assets/examples/kragarm.spandraft)

## Starting model at 0° { #initial }

<figure class="spandraft-window"><img src="../assets/screenshots/kragarm-skizze.png" alt="Original 1,500 mm cantilever with fixed support, distributed load q1 and self-weight g."></figure>

| Input | Value |
|---|---|
| Beam | *L* = 1,500 mm, one segment |
| Section | Rectangle 40 × 80 mm, orientation 0° |
| Material | S235JR |
| Support | Fixed support A at 0 mm |
| Loads | Distributed load q1 = −2,000 N/m and [self-weight](../loads/self-weight.md) *g* = −246 N/m, both over the full length |

## Change the orientation { #experiment }

Change only the **Orientation** of the single segment. Keep the length, section, material, support and loads unchanged. Experiment in the open project without saving over the example file.

1. Select the segment under **Model** or open **File → Beam sections …**.
2. In **Orientation**, choose **0°** or **90°**. For **45°**, choose **Other angle…** and enter 45 in **Installation angle**. See [Set the orientation](../projects/orientation.md#change).
3. **Apply** recalculates the results for the new orientation. Reopen the segment to try the next angle.

### Compare the three orientations { #comparison }

The rectangle turns relative to the vertical load.

<figure class="spandraft-orientation" aria-label="Orientations of a 40 × 80 mm rectangle">
  <div class="orientation-grid">
    <div class="orientation-item">
      <svg class="orientation-art" viewBox="0 0 180 138" role="img" aria-label="Rectangle at 0 degrees, 80 mm deep"><rect class="orientation-shape" x="70" y="30" width="40" height="80" rx="1.5"/></svg>
      <div class="orientation-heading"><strong>0°</strong></div><span class="orientation-note">On edge</span>
    </div>
    <div class="orientation-item">
      <svg class="orientation-art" viewBox="0 0 180 138" role="img" aria-label="Rectangle at 45 degrees, rotated 45 degrees counterclockwise"><rect class="orientation-shape" x="70" y="30" width="40" height="80" rx="1.5" transform="rotate(-45 90 70)"/></svg>
      <div class="orientation-heading"><strong>45°</strong></div><span class="orientation-note">Inclined</span>
    </div>
    <div class="orientation-item">
      <svg class="orientation-art" viewBox="0 0 180 138" role="img" aria-label="Rectangle at 90 degrees, 40 mm deep"><rect class="orientation-shape" x="50" y="50" width="80" height="40" rx="1.5"/></svg>
      <div class="orientation-heading"><strong>90°</strong></div><span class="orientation-note">Flat</span>
    </div>
  </div>
</figure>

Deflections in the table are at the free end. Negative values indicate downward displacement (−*z*) or displacement toward −*y*. The resultant magnitude &#124;*w*&#124; is nonnegative.

| Quantity | 0° | 45° | 90° |
|---|---:|---:|---:|
| Bending | Uncoupled | Coupled | Uncoupled |
| **Result plane** selector | Hidden | Visible | Hidden |
| Vertical deflection *w*<sub>z</sub> | −3.97 mm | −9.92 mm | −15.9 mm |
| Lateral deflection *w*<sub>y</sub> | 0 mm | −5.95 mm | 0 mm |
| Resultant deflection &#124;*w*&#124; | 3.97 mm | 11.6 mm | 15.9 mm |
| **Max. bending stress** | 59.2 MPa | 126 MPa | 118 MPa |
| **Safety factor** | 3.96 | 1.87 | 1.98 |

!!! note "Material library reference values"

    This example uses the strength values stored in the library. For your own design, [check the strength](../materials/library.md#compare) for the actual dimensions and delivery condition.

At **45°**, bending is coupled. Switch to **Lateral (x-y)** to see how *w*<sub>y</sub> reaches its minimum at the free end.

<figure class="spandraft-window"><img src="../assets/screenshots/kragarm-seitlich.png" alt="Lateral deflection of the cantilever at 45°, reaching −5.95 mm at the free end."></figure>

### What changes? { #observations }

- The largest deflection occurs at **90°**, but the highest bending stress occurs at **45°**. Larger deflection need not mean higher stress.
- Lateral results appear only at **45°**. At 0° and 90° bending remains uncoupled despite the difference in stiffness. Rotation alone does not imply coupling.
- The highest stress here is the highest of the three positions tested. Other angles may give different peaks.

[Switch result planes](../results/diagrams.md#plane) and [check individual values with the probe](../results/probe.md). See [Bending stress and safety factor](../results/stress-safety.md#safety-factor) to interpret the results.

## More experiments { #more }

Start each experiment at 0° with self-weight on and visible.

- **Switch off self-weight** on the toolbar. Only q1 remains. The fixed-end moment drops from about 2,527 to 2,250 N·m and deflection from 3.97 to 3.53 mm.
- **Hide self-weight** by selecting *g* in the sketch. Only the drawing changes. The results stay the same.
- **Replace fixed support A with a pin.** The beam can rotate about A. SpanDraft reports [Model is unstable](../results/stability.md).
