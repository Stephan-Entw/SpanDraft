# When are results available?

SpanDraft recalculates automatically when you apply changes that affect the mechanics. While a dialog contains pending edits, the results still refer to the last confirmed model. [Diagrams](diagrams.md), [reactions](reactions.md) and [key indicators](indicators.md) appear once the model is valid, stable and can be solved numerically.

## Model assumptions { #model }

SpanDraft uses Euler–Bernoulli theory for straight beams bending in two directions. It assumes linear elastic behavior and small deflections and neglects shear deformation. Material and section are constant within each segment. You can apply transverse loads and bending moments. Axial loads, spatial structures, nonlinear behavior and buckling are outside the model. See [Bending stress and safety factor](stress-safety.md) for the limits of the strength assessment.

<span id="help-status-missing-supports"></span>

## No supports yet? { #supports }

For a continuous beam without hinges, one [fixed support](../supports/fixed.md) at the left end is sufficient. The [simply supported beam](../getting-started/first-calculation.md) shows a two-support arrangement. If you already have supports, check for [unrestrained movement](stability.md).

## When calculation stops { #messages }

| Message | What to check |
| --- | --- |
| *Check that all model inputs are complete and valid.* | Check the material, section and orientation of every [beam segment](../projects/segments.md). Compare the positions and values under **Model** with the intended inputs. |
| *A numerically reliable result could not be obtained for this model. Check support spacing and stiffness values.* | Even a stable beam can reach the limits of numerical precision. Check for very closely spaced supports, incorrect units or large differences in stiffness. For a rigid restraint, use the corresponding support type. |
| *The calculation could not be completed. Check the model and input values.* | Check unusually large or small values and their input units. |

**Help → Diagnostics** shows calculation and rendering times for recent changes. Use **Copy to clipboard** to include the measurements in feedback.

[Calculation model and assumptions](https://spandraft.com/technical/calculation-model-and-assumptions/)
