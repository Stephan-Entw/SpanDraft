# Distributed load

<span id="help-tool-distributed-load"></span>

A distributed load acts perpendicular to the beam. Its intensity varies linearly between the two end values. Where loads overlap, SpanDraft adds their signed intensities.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-streckenlast.png" alt="Distributed load q1 between 100 and 200 mm."></figure>

Click the two limits in the [sketch](../model/edit.md#place) in either order. The left position becomes the start. When editing or dragging, keep the start to the left of the end. On a multi-segment beam, each end has its own [position reference](../model/positions.md#reference).

<span id="help-distributed-load-values"></span>

**q at start** and **q at end** are forces per unit length, positive upward. For a uniform load, the end value follows the start value until you edit the end separately. New loads default to −500 N/m, converted to the current unit.

<figure class="spandraft-dialog"><img src="../assets/screenshots/dialog-streckenlast.png" alt="Start and end positions and intensities of a distributed load."></figure>

For a triangular load increasing downward from zero to 2 kN/m, enter **0** on the left and the equivalent of **−2 kN/m** on the right. Opposite signs at the two ends reverse the direction within the loaded length.
