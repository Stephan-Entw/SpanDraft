# Moment

<span id="help-tool-moment"></span>

An applied moment can act at either beam end. At a [hinge](../supports/hinge.md#same), move the moment to the side where it should act. [Reference the position to a segment](../model/positions.md).

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-moment.png" alt="Applied moment M1."></figure>

<span id="help-moment-sign"></span>

**Moment M** is positive counterclockwise. New moments default to 100 N·m, converted to the current moment unit. **±** reverses both the sign and the direction of the arrow.

<figure class="spandraft-dialog"><img src="../assets/screenshots/dialog-moment.png" alt="Moment dialog with the sign control."></figure>

Within the span, an applied moment causes a jump in the [bending moment diagram](../results/diagrams-reactions.md). Shear stays continuous unless a force acts at the same position.
