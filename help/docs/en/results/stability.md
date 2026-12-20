# Check an unstable model

When you see **Model is unstable**, first consider how the whole beam could move. If it is restrained, check the parts on either side of each hinge separately.

## Can the beam translate or rotate? { #restraints }

Restrain longitudinal and transverse movement and free rotation, even without an axial load.

A [fixed support](../supports/fixed.md) is sufficient for a beam without internal hinges. A [pin](../supports/pinned.md) and a [roller](../supports/roller.md) at different positions also work, as on the [simply supported beam](../getting-started/first-calculation.md). A pin alone allows rotation about the support. Rollers alone allow the beam to slide lengthwise.

<figure class="spandraft-sketch"><img src="../assets/screenshots/bereich-nicht-gelagert.png" alt="Two rollers leave longitudinal movement free. SpanDraft reports that the model is unstable."></figure>

## What do springs restrain?

[Translational springs](../supports/translational-spring.md) and [rotational springs](../supports/rotational-spring.md) both prevent longitudinal movement. Also check which motion each spring resists elastically. A pair at the same position can restrain both transverse movement and rotation.

## What changes at a hinge?

A [hinge](../supports/hinge.md) allows adjacent parts of a beam to rotate relative to one another. Add a hinge between a pin and a roller, for example, and both parts can rotate about the outer supports and move at the hinge.

Check whether the actual structure has another support there or whether the connection should transmit a moment. A change of cross-section alone needs only a [segment boundary](../projects/segments.md).

[Other calculation messages](calculation.md#messages)
