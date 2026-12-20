# Diagrams

The three diagrams below the sketch show deflection, shear force and bending moment along the beam. The *x* axis matches the sketch. Units and number format follow your [settings](../settings/units.md). The **Probe** reads values at a specific position and uses the same result plane as the diagrams.

## Result plane { #plane }

<span id="help-result-plane"></span>

**Vertical** shows bending in the *x-z* plane. Upward deflection and sagging bending moment are positive. Positive shear acts upward on the left face of a beam element and downward on the right face.

**Lateral** shows bending in the *x-y* plane. Positive deflection is in the +*y* direction. The [cantilever at 45°](../examples/cantilever.md#experiment) shows how a vertical load can cause lateral deflection.

**Combined** shows the magnitude of the resultant at each position. To check direction, switch back to an individual plane. The [probe](probe.md#values) stays in place. Key indicators and reactions stay the same.

**No plane selector?** If results are available, all three lateral quantities are zero along the entire beam. Very small nonzero values can round to zero while the selector remains available.

<figure class="spandraft-window"><img src="../assets/screenshots/diagramme-kombiniert.png" alt="Combined deflection of the cantilever at 45°, with a maximum of 11.6 mm."></figure>

## Jumps and hinges { #jumps }

Dashed lines mark **segment boundaries** where the section, material or orientation changes. The curves remain continuous there unless a load or reaction also acts at that point.

| Cause | Effect on the diagrams |
|---|---|
| **Point force** | *V*<sub>z</sub> jumps. *M*<sub>y</sub> changes slope but stays continuous. |
| **Applied moment** | *M*<sub>y</sub> jumps. *V*<sub>z</sub> stays continuous. |
| **Support reaction** | A transverse reaction causes a jump in shear, a reaction moment a jump in bending moment. If only one acts, the other quantity stays continuous. |
| **Start or end of a distributed load** | Both curves stay continuous. A step in load intensity changes the slope of the shear diagram and the curvature of the moment diagram. |

A **hinge** releases the moment, setting *M*<sub>y</sub> to zero there. Deflection stays continuous. The rotations *ψ*<sub>z</sub> on either side may differ. The hinge alone causes no jump in *w*, *V*<sub>z</sub> or *M*<sub>y</sub>. A shear jump at a hinge comes from a point force or support reaction at that position.

## Minima, maxima and zero values { #extrema }

| View | Markers |
|---|---|
| **Vertical** and **Lateral** | *min =* and *max =* mark the lowest and highest values. A constant curve has a single *min = max =* marker. |
| **Combined** | Only *max =* appears, even for a constant magnitude. The minimum is unmarked. |

Three cases can give a zero reading.

- At an **isolated zero**, the curve touches or crosses the axis and is nonzero nearby.
- A **rounded zero** can represent a very small nonzero value. Calculated results have no ≈ sign.
- If a quantity is **zero everywhere** along the beam, a message replaces the shear or moment diagram, for example *No vertical shear force along the entire beam*. There is no curve or marker. Deflection diagrams remain visible.

[Read values at a position with the probe](probe.md#probe)
