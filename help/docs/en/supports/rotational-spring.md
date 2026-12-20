# Rotational spring

<span id="help-tool-rotational-spring"></span>

A rotational spring provides elastic restraint against rotation and prevents longitudinal displacement. Set the position and type in the [support dialog](../model/edit.md#support).

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-drehfeder.png" alt="Rotational spring A."></figure>

<span id="help-rotation-stiffness"></span>

Enter a positive rotational stiffness *k*<sub>θ</sub> in moment per unit angle, for example N·m/rad. The reaction moment opposes rotation. **Rigid in w** also prevents transverse displacement. With this option off, transverse movement is free unless another support restrains it.

<figure class="spandraft-dialog"><img src="../assets/screenshots/dialog-drehfeder.png" alt="Support dialog for a rotational spring."></figure>

The option is available only if there is no [translational spring at the same position](translational-spring.md#pair). A rotational spring cannot coincide with a [hinge](hinge.md#same). To prevent both rotation and transverse displacement, use a fixed support.

[Read spring reactions](../results/diagrams-reactions.md)
