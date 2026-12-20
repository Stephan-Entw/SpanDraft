# Translational spring

<span id="help-tool-translational-spring"></span>

A translational spring provides elastic restraint against transverse displacement and prevents longitudinal displacement. Rotation is free. Set the position and type in the [support dialog](../model/edit.md#support).

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-wegfeder.png" alt="Translational spring A."></figure>

<span id="help-spring-stiffness"></span>

Enter a positive stiffness *k* in force per unit length. The unit beside the field follows your [settings](../model/coordinates-units.md). For rigid transverse restraint, choose a pin to restrain longitudinal movement or a roller to allow it.

<figure class="spandraft-dialog"><img src="../assets/screenshots/dialog-wegfeder.png" alt="Support dialog for a translational spring."></figure>

## Two springs at the same position { #pair }

A translational spring can share a position with a [rotational spring](rotational-spring.md) if **Rigid in w** is off. SpanDraft treats the pair as one support with elastic restraint against transverse displacement and rotation. Edit each spring separately under **Model**. They share one row in the reactions table, for example *A + B*.

Clear **Rigid in w** on the rotational spring before adding a translational spring at that position. If the translational spring is already present, the rotational spring dialog omits the option.

[Read spring reactions](../results/diagrams-reactions.md)
