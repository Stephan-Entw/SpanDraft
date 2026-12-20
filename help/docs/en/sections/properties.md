# Section properties and axes

Compare sections about the same axis. For an angle section, the two sets of properties below the drawing correspond to the two sets of axes in the preview. The column headings identify the axes.

<div class="spandraft-reading">
  <figure class="spandraft-window"><a href="../assets/screenshots/profilachsen.png"><img src="../assets/screenshots/profilachsen.png" alt="60 × 100 × 8 mm angle with reference axes y and z, principal axes u and v rotated by 19.9°, and corresponding section properties."></a></figure>
  <div>
    <p><strong>Reference axes y and z</strong></p>
    <p>Here <i>y</i> runs parallel to the short leg and <i>z</i> to the long leg. The library list uses these two axes.</p>
    <p><strong>Principal axes u and v</strong></p>
    <p>The section is stiffest about <i>u</i> with <i>I</i> = 1.39 · 10⁶ mm⁴ and least stiff about <i>v</i> with 207,260 mm⁴.</p>
    <p><strong>Angle α (y → u)</strong></p>
    <p>The strong principal axis lies at 19.9° to <i>y</i>. The shape determines this angle. The orientation determines how the section sits on the beam.</p>
  </div>
</div>

## Which property do I need? { #properties }

<div class="spandraft-reference-table">
<table>
  <thead><tr><th scope="col">Property</th><th scope="col">How to compare</th></tr></thead>
  <tbody>
    <tr><td>Area <i>A</i></td><td>Area and density determine mass per unit length. Rotation leaves the area unchanged.</td></tr>
    <tr><td>Second moment of area <i>I</i></td><td>The geometric contribution to bending stiffness about the specified axis.</td></tr>
    <tr><td>Product of inertia <i>I</i><sub>yz</sub></td><td>The nonzero value for this angle shows that <i>y</i> and <i>z</i> are not principal axes. The product of inertia vanishes in the principal axes.</td></tr>
    <tr><td>Section modulus <i>W</i></td><td>For a given bending moment about a single principal axis, a smaller section modulus gives higher stress at the extreme fiber.</td></tr>
  </tbody>
</table>
</div>

## Why does the list show only one W? { #moduli }

**+** and **−** identify the two sides of the section. For bending about *y*, the positive side is toward +*z*. For bending about *z*, it is toward +*y*. Both section moduli are positive.

For this angle, the *y* column shows **18,985 mm³** for *W*⁺ and **36,424 mm³** for *W*⁻. The [library list](library.md#compare) shows the smaller value for each axis, here 18,985 mm³. Both sides of a rectangle give the same value.

[Bending stress](../results/stress-safety.md) on the beam also depends on the [orientation](../projects/orientation.md) and the bending moment components.
