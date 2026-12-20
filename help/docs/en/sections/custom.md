# Custom cross-section

Use **New section → Custom** to enter area, second moment of area and section modulus directly from a section table. The preview and report have no drawing for this section.

SpanDraft uses the selected axis for vertical bending. Lateral deflection stays zero. To investigate lateral deflection of a rotated section, use a [geometric shape](dimensions.md).

## Enter tabulated properties { #input }

Under **Axis configuration**, match the axis labels in your table. For a single axis, choose **y-y**, **z-z**, **u-u** or **v-v**. Choose **y-y / z-z** or **u-u / v-v** to store both axes and select one on the beam.

As a check, take a rectangle 40 mm wide and 60 mm high with *y* parallel to its width. The table uses centimeters and the input fields here use millimeters.

<div class="spandraft-reference-table numeric">
<table>
  <thead><tr><th scope="col">Property</th><th scope="col">Section table</th><th scope="col">SpanDraft input</th></tr></thead>
  <tbody>
    <tr><td>Area <i>A</i></td><td>24 cm²</td><td>2,400 mm²</td></tr>
    <tr><td><i>I</i><sub>y</sub></td><td>72 cm⁴</td><td>720,000 mm⁴</td></tr>
    <tr><td><i>W</i><sub>y</sub></td><td>24 cm³</td><td>24,000 mm³</td></tr>
    <tr><td><i>I</i><sub>z</sub></td><td>32 cm⁴</td><td>320,000 mm⁴</td></tr>
    <tr><td><i>W</i><sub>z</sub></td><td>16 cm³</td><td>16,000 mm³</td></tr>
  </tbody>
</table>
</div>

Choose **y-y / z-z** for this table. Enter the area once. Check the [units](../model/coordinates-units.md) beside the fields. Multiply by 10,000 to convert cm⁴ to mm⁴, but by 1,000 to convert cm³ to mm³.

**Two section moduli for the same axis?** SpanDraft accepts one *W* per axis and uses it for both sides. You cannot specify different [values for W⁺ and W⁻](properties.md#moduli) separately.

**Save** adds the section to the library. Choose the bending axis on the [segment](../projects/section.md).

## Why is an orientation unavailable? { #compatibility }

If one segment uses manual properties, all other segments must have uncoupled vertical and lateral bending. This applies even when you enter both axes for the custom section.

<div class="spandraft-reference-table">
<table>
  <thead><tr><th scope="col">Other segment</th><th scope="col">Compatible orientations</th></tr></thead>
  <tbody>
    <tr><td>Another custom section</td><td>Choose one stored axis per segment.</td></tr>
    <tr><td>Non-square rectangle</td><td>0°, 90°, 180° or −90°. At 45° the directions couple.</td></tr>
    <tr><td>Angle</td><td>Principal axis positions <b>U</b> or <b>V</b> and positions offset by 90°. The 0° position may be unavailable.</td></tr>
    <tr><td>Circle, circular tube or square</td><td>Equal principal stiffnesses prevent coupling at any angle. Circular sections have no angle selector.</td></tr>
  </tbody>
</table>
</div>

For other shapes with unequal principal stiffnesses, one principal axis must align with the global *y* or *z* axis. Use the orientations offered on the segment card. Rounded values in the table can look identical even when the stiffnesses differ.

**Custom unavailable?** Check the [orientation](../projects/orientation.md#change) of the other segments. To keep a coupled orientation, use a geometric shape for the new segment. Otherwise align the affected sections with their principal axes first.
