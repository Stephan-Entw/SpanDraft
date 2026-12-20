# Bending stress and safety factor

<span id="bending-stress"></span>

For each segment, SpanDraft compares the largest bending stress magnitude with the strength of the material in that segment. The [segment comparison](indicators.md) identifies which segment governs the beam.

## How to read the safety factor { #safety-factor }

<span id="help-safety-factor"></span>

The **safety factor** compares material strength with the governing elastic bending stress.

*S* = *R* / *σ*<sub>m</sub>

*R* is the yield strength *R*<sub>e</sub> or 0.2% proof strength *R*<sub>p0.2</sub>, depending on the [material strength type](../model/material-cross-section.md). *σ*<sub>m</sub> is the largest stress magnitude in the segment. Tension and compression count equally.

For geometric sections, SpanDraft uses a conservative upper estimate of stress. It rounds the displayed safety factor down to avoid overstating the margin. A lower factor means less margin relative to the stored strength value.

**∞** appears only if bending stress is zero throughout the segment in the model. A value rounded to zero does not qualify.

## What do ≤ and ≥ mean? { #bounds }

For geometric sections, SpanDraft can sometimes give only a bound. **≤ 120 MPa** means the modeled bending stress magnitude is at most 120 MPa. **≥ 1.25** means the safety factor is at least 1.25.

**≥ 0.999** leaves open whether the factor reaches 1. The displayed bound alone does not establish that it falls below 1.

## Limits of the calculation { #limits }

!!! warning "A complete strength check requires more"

    A safety factor above 1 tells you only that the calculated elastic bending stress is below the stored strength value.

**Separate checks.** Assess shear stresses, stress concentrations at notches and local peaks where loads enter the beam separately. Also check stability, fatigue, wear and the safety factors required by the applicable standard.

**Torsion.** A load acting away from the shear center may twist the beam. SpanDraft calculates neither the shear center location nor the stresses due to twist.

**Actual components.** The results apply to the specified inputs and idealized geometry. Material variability, residual stresses, manufacturing tolerances, damage and differences in load distribution can affect actual stresses and load capacity.

For geometric sections, SpanDraft accounts for both bending directions and the defined shape. With manually entered section properties, the two directions remain uncoupled.

See [Calculation model and assumptions](https://spandraft.com/technical/calculation-model-and-assumptions/).
