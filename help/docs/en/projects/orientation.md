# Set the orientation

Under the same vertical load, a rectangular section deflects less on edge than when laid flat. At 45° it can also deflect sideways. Changing the orientation rotates the section in the selected segment and leaves the library entry unchanged.

## Change the orientation { #change }

<span id="help-installation-angle"></span>

The **Orientation** row appears once you select a section. In an open project, use **File → Beam sections …**.

**Other angle…** opens the preview. The slider offers whole degrees, plus the principal axis positions **U** and **V** if the section has them. Enter any other angle from −180° to 180° directly in the field, including decimals. [Custom sections](#manual) restrict the available angles.

**Create** or **Apply** confirms the draft. Duplicating a segment preserves its orientation.

<figure class="spandraft-detail" style="--screenshot-width: 34rem"><img src="../assets/screenshots/einbaulage-auswahl.png" alt="Orientation presets at 0° and 90° and the option to enter another angle."></figure>

<figure class="spandraft-detail" style="--screenshot-width: 34rem"><img src="../assets/screenshots/einbaulage-winkel.png" alt="Installation angle preview at 30° with a numeric field and a slider from −180° to 180°."></figure>

## Angle and reference axes { #axes }

The installation angle is measured about the beam axis *x*. **0°** is the stored orientation of the section. The global axes are *x* along the beam, *y* lateral and *z* vertically upward. A positive angle rotates the section from +*y* toward +*z* about +*x*. The reference axes stay fixed in the preview.

<figure class="spandraft-orientation" aria-labelledby="orientation-comparison">
  <figcaption id="orientation-comparison">40 × 80 mm rectangle viewed from the positive x end. The section rotates about the beam axis while the reference axes stay fixed.</figcaption>
  <div class="orientation-convention">
    <svg viewBox="0 0 28 28" aria-hidden="true"><path d="M25 14 A11 11 0 0 0 14 3" fill="none" stroke="#5E6878" stroke-width="1.6" stroke-linecap="round"/><polygon points="6,3 14,0 14,6" fill="#5E6878"/></svg>
    <span>Positive α rotates counterclockwise from +y toward +z</span>
  </div>
  <div class="orientation-grid">
    <div class="orientation-item">
      <svg class="orientation-art" viewBox="0 0 180 138" role="img" aria-label="Rectangle at 0 degrees, 80 mm deep">
        <line class="orientation-axes" x1="14" y1="70" x2="157" y2="70"/><polygon class="orientation-arrow" points="156,65 170,70 156,75"/>
        <line class="orientation-axes" x1="90" y1="131" x2="90" y2="23"/><polygon class="orientation-arrow" points="85,22 90,8 95,22"/>
        <rect class="orientation-shape" x="70" y="30" width="40" height="80" rx="1.5"/>
        <text class="orientation-axis-label" x="172" y="74">y</text><text class="orientation-axis-label" x="101" y="22">z</text>
      </svg>
      <div class="orientation-heading"><strong>0°</strong><span class="orientation-badge">uncoupled</span></div>
      <span class="orientation-note">On edge<br>80 mm vertical</span>
    </div>
    <div class="orientation-item">
      <svg class="orientation-art" viewBox="0 0 180 138" role="img" aria-label="Rectangle at 45 degrees, rotated 45 degrees counterclockwise">
        <line class="orientation-axes" x1="14" y1="70" x2="157" y2="70"/><polygon class="orientation-arrow" points="156,65 170,70 156,75"/>
        <line class="orientation-axes" x1="90" y1="131" x2="90" y2="23"/><polygon class="orientation-arrow" points="85,22 90,8 95,22"/>
        <rect class="orientation-shape" x="70" y="30" width="40" height="80" rx="1.5" transform="rotate(-45 90 70)"/>
        <text class="orientation-axis-label" x="172" y="74">y</text><text class="orientation-axis-label" x="101" y="22">z</text>
      </svg>
      <div class="orientation-heading"><strong>45°</strong><span class="orientation-badge is-coupled">coupled</span></div>
      <span class="orientation-note">Inclined<br>Bending in both directions</span>
    </div>
    <div class="orientation-item">
      <svg class="orientation-art" viewBox="0 0 180 138" role="img" aria-label="Rectangle at 90 degrees, 40 mm deep">
        <line class="orientation-axes" x1="14" y1="70" x2="157" y2="70"/><polygon class="orientation-arrow" points="156,65 170,70 156,75"/>
        <line class="orientation-axes" x1="90" y1="131" x2="90" y2="23"/><polygon class="orientation-arrow" points="85,22 90,8 95,22"/>
        <rect class="orientation-shape" x="50" y="50" width="80" height="40" rx="1.5"/>
        <text class="orientation-axis-label" x="172" y="74">y</text><text class="orientation-axis-label" x="101" y="22">z</text>
      </svg>
      <div class="orientation-heading"><strong>90°</strong><span class="orientation-badge">uncoupled</span></div>
      <span class="orientation-note">Flat<br>40 mm vertical</span>
    </div>
  </div>
</figure>

## Presets and principal axes { #presets }

Only orientations that look different are offered. If a profile looks the same again after a rotation, that orientation does not appear twice.

- **Rectangle with unequal sides** — 0° and 90°.
- **Square** — also 45°. Equal principal bending stiffnesses keep bending uncoupled at every angle.
- **Angle section** — the stored *y* and *z* axes are not principal axes. **U** and **V** each align one principal axis vertically and the other laterally. Both orientations give uncoupled bending, with different vertical stiffnesses. SpanDraft determines the principal axis angle for you.
- **Solid circle or circular tube** — all rotations are equivalent, so there is no angle selector.
- **Imported profile** — the same choice as for a basic shape of equal symmetry. A square slotted extrusion shows 0° and 45°, for example; a profile without symmetry shows all four quarter turns.

## When does bending couple? { #coupling }

**Both shape and orientation matter.** With coupled bending, the bending moment in one plane also affects curvature in the other.

With uncoupled bending, both directions are possible but independent. The rectangle above has different stiffnesses at 0° and 90°, both uncoupled. At 45° the directions couple. Equal principal stiffnesses, as in a square, keep bending uncoupled at any angle.

Whether the beam deflects sideways also depends on the loads, supports and other segments. The [cantilever at 45°](../examples/cantilever.md#experiment) deflects vertically and laterally under a purely vertical load. See [Calculation model and assumptions](https://spandraft.com/technical/calculation-model-and-assumptions/) for the mechanics.

## Why are some angles unavailable? { #manual }

If any segment uses manually entered properties, all segments must have uncoupled bending. Try 0° or 90° for a non-square rectangle, or **U** or **V** for an angle section. See [compatible orientations for custom sections](../sections/custom.md#compatibility).

### Switching sections { #switch }

If the current orientation is incompatible with a new section, SpanDraft adjusts only the segment you are editing. The drop-down, the library and the editor name the current and the new angle before you decide. Afterwards the note stays on the segment card until you rotate the segment or change its section. Correct the orientation there before choosing **Create** or **Apply**. **Cancel** discards the draft.

In the section editor, the change takes effect when you choose **Use for beam** or **Use for …**. A different shape starts in its default orientation. If another segment uses manual properties, the orientation must be uncoupled, and this adjustment is announced as well.

If no orientation works, SpanDraft blocks the selection and explains why. Choose another section or remove the segment with manual properties. Library entries store geometry only.

## Results and report { #results }

Orientation can change deflection, internal forces, support reactions, bending stress and safety factor. See [Diagrams](../results/diagrams.md#plane) for the available result planes. [Compare segments](../results/indicators.md) to see if another segment governs after rotation.

The [report](../report.md) always shows the three vertical diagrams. For geometric sections it lists the installed values of *I*<sub>y</sub>, *I*<sub>z</sub> and *I*<sub>yz</sub>. Except for circles and circular tubes, it also lists the installation angle and orientation.
