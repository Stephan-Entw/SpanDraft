# Point force

<span id="help-tool-point-force"></span>

A point force acts perpendicular to the beam axis. It can act at a beam end, support or hinge. Several point forces can share a position. See [Place and edit elements](../model/edit.md#place) to add or move a force.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-punktkraft.png" alt="Point force F1."></figure>

<span id="help-force-sign"></span>

**Force F** is positive upward. The arrow shows the direction of the applied force. New point forces default to −1,000 N, converted to the current force unit. **±** reverses the sign.

<figure class="spandraft-dialog"><img src="../assets/screenshots/dialog-punktkraft.png" alt="Point force dialog with the sign control."></figure>

An isolated point force within the span causes a jump in shear. The [probe](../results/probe.md#jump) shows both values at that position. If several forces coincide, the jump reflects their sum, including any support reaction.
