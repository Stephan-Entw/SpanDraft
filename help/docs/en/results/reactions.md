# Support reactions and hinge results

**Results** shows the forces and moments that the supports exert on the beam.

## Which tables appear? { #tables }

Reactions appear when the beam has supports and results are available. Check which bending model the project uses.

- **Projects with [section orientation](../projects/orientation.md)** show **Reaction forces** with *R*<sub>x</sub>, *R*<sub>y</sub> and *R*<sub>z</sub>. **Reaction moments** lists *M*<sub>y</sub> and *M*<sub>z</sub> if at least one support can carry a moment, such as a fixed support. It is absent if all supports carry only forces.
- **Older projects with a single bending axis** show one **Reactions** table with *R*<sub>x</sub>, *R*<sub>y</sub> and *M*. Here positive *R*<sub>y</sub> acts upward and positive *M* acts counterclockwise.

## Match forces and moments to directions

In **Reaction forces**, *R*<sub>z</sub> is the vertical reaction. The column headings identify the axes in use.

<figure class="spandraft-detail" style="--screenshot-width: 16rem"><img src="../assets/screenshots/reaktionen.png" alt="Fixed support A with vertical reaction force and moment about y."></figure>

| Direction | Reaction force | Reaction moment in bending |
| --- | --- | --- |
| Axial | *R*<sub>x</sub> | – |
| Vertical | *R*<sub>z</sub> | *M*<sub>y</sub> |
| Lateral | *R*<sub>y</sub> | *M*<sub>z</sub> |

!!! note "A blank cell differs from zero"

    A blank or a dash means the support cannot carry that component. If it can, the table displays the calculated value even when it is zero.

[Two springs at the same position](../supports/translational-spring.md#pair) share one row.

## Hinge results { #hinge }

**Results** and the [report](../report.md) show rotations to the left (−) and right (+) of the hinge. Depending on the axes, the symbols are *θ* or *ψ*<sub>z</sub>, with *V* or *V*<sub>z</sub> for shear. A point force at a hinge can give two shear values, one immediately on each side of the force.

[Place a hinge and combine it with supports](../supports/hinge.md#same)
