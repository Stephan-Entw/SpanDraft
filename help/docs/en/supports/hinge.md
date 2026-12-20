# Hinge

<span id="help-tool-hinge"></span>

An internal hinge releases the bending moment while transmitting shear and axial force. The beam can rotate differently on either side. An open circle marks the hinge in the sketch.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-gelenk.png" alt="Internal hinge G1."></figure>

Place hinges inside the span of the beam, with at most one hinge at any position. See [Positions and segment changes](../model/positions.md#reference) to move a hinge or change its reference.

<figure class="spandraft-dialog"><img src="../assets/screenshots/dialog-gelenk.png" alt="Hinge position and name."></figure>

## What can share a hinge position? { #same }

A pin, roller, translational spring or point force may coincide with a hinge. A fixed support, rotational spring or applied moment must be elsewhere. To apply a moment near a hinge, place it on the side where it should act. If adding a hinge makes the model unstable, check [both parts of the beam](../background/troubleshooting.md).

[Read rotation and shear on either side of a hinge](../results/diagrams-reactions.md)
