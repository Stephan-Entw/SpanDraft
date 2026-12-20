# Probe { #probe }

<span id="help-tool-result-probe"></span>

Use the probe to read deflection, rotation and internal forces along the beam. At a point force, for example, you can compare the shear force immediately to the left and right of the load.

The <img src="../assets/screenshots/probe-werkzeug.png" class="spandraft-tool-symbol" alt="Crosshair"> **Probe** tool becomes available once you have [results](../background/troubleshooting.md). Activate it on the toolbar and move the pointer along the beam. **Click the beam to lock the position.** Click again to release it. Press <kbd>Esc</kbd> or select the tool again to exit.

## Two values at one position { #jump }

<div class="spandraft-reading">
  <figure class="spandraft-window"><img src="../assets/screenshots/probe.png" alt="Probe at x = 1,000 mm under point force F1 = −1,000 N on a simply supported beam."></figure>
  <div>
    <p>The <strong>−</strong> or <strong>+</strong> after the symbol identifies the side of the load.</p>
    <p><i>V</i><sub>z</sub>− &nbsp; left of the load &nbsp; <strong>500 N</strong><br>
    <i>V</i><sub>z</sub>+ &nbsp; right of the load &nbsp; <strong>−500 N</strong></p>
    <p>The sign of the shear force precedes the number.</p>
  </div>
</div>

On the [simply supported beam](../getting-started/first-calculation.md), the shear force changes by −1,000 N at F1. The bending moment is 500 N·m on both sides, so it appears only once. An applied moment can give two bending moment values. A hinge can give two rotations.

**Why do I see only one value at a jump?** The probe combines values that look identical at the current precision. In **Combined**, both sides have a magnitude of 500 N. Switch to **Vertical** to see the change in sign. To distinguish small differences, increase the [display precision](../model/coordinates-units.md).

## Readings by result plane { #values }

*x* is the distance from the left end of the beam. The probe stays at the same position when you [switch result planes](diagrams-reactions.md), so you can compare the components directly.

| Quantity | Vertical (x–z) | Lateral (x–y) | Combined |
|---|:---:|:---:|:---:|
| Deflection | *w*<sub>z</sub> | *w*<sub>y</sub> | &#124;*w*&#124; |
| Rotation | *ψ*<sub>z</sub> | *ψ*<sub>y</sub> | – |
| Shear force | *V*<sub>z</sub> | *V*<sub>y</sub> | &#124;*V*&#124; |
| Bending moment | *M*<sub>y</sub> | *M*<sub>z</sub> | &#124;*M*&#124; |

**Combined** shows the magnitude of each resultant across both planes. It omits rotation.

## How precisely can I position the probe?

The probe snaps to the exact positions of loads, supports, hinges, segment boundaries and beam ends. At either end, it shows only the values inside the beam.

Between these points, the step size depends on the beam length and length unit. On a 2,000 mm beam the step is 2 mm, yet the probe still snaps exactly to a point force at 753 mm.

## When does the position stay locked?

Changing units or number format affects only the display. The position stays locked.

Applying a model change, such as moving a load, closes the probe. You can reactivate it after recalculation. Switching to another tool or opening the report preview also closes it.
