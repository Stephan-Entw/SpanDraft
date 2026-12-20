# Simply supported beam

A pin and a roller support a beam with a point force at midspan. Use this symmetric model to check the signs of the results and compare both sides of the shear jump with the probe.

[Download the example](../assets/examples/einfeldtraeger.spandraft)

<figure class="spandraft-sketch"><a href="../assets/screenshots/einfeld-skizze.png"><img src="../assets/screenshots/einfeld-skizze.png" alt="Simply supported beam with a point force at midspan."></a></figure>

| Input | Value |
| --- | --- |
| Beam | *L* = 2,000 mm, one segment |
| Section | Rectangle 40 × 80 mm, orientation 0° |
| Material | S235JR |
| Supports | Pin A at 0, roller B at 2,000 mm |
| Load | Point force F1 = −1,000 N at 1,000 mm |

## Check the calculation

If you [build the model yourself](../projects/create.md), leave self-weight off. Each support carries 500 N upward. The bending moment reaches 500 N·m under the force.

Lock the [probe](../results/probe.md#jump) at *x* = 1,000 mm. The shear force is +500 N on the left and −500 N on the right. The change of −1,000 N equals the point force. The moment has a single value here.

## Try it

- Reverse F1 with **±**. Deflection, shear force, bending moment and support reactions all reverse sign. See [Point force](../loads/point-force.md).
- Drag roller B to 1,500 mm and confirm the position. The beam now overhangs on the right and the reaction at A decreases.
