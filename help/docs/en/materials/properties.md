# Material properties

Young’s modulus affects deflection. Strength determines the [safety factor](../results/stress-safety.md) for a given stress. Switching to a higher-strength steel with the same *E* will not reduce elastic deflection under the same load and geometry.

| Field | How SpanDraft uses it |
| --- | --- |
| **Category** | Groups materials without affecting the calculation. |
| **Material number**, **Other standards** | Identify the material. Separate multiple entries under **Other standards** with a semicolon, for example *AISI 304; UNS S30400*. |
| **Young’s modulus E** | Must be positive. For 210,000 MPa, enter **210** if the field uses GPa. |
| **Strength value** | Use the type and value in MPa from the data sheet. Depending on the material, use **Yield strength** *R*<sub>e</sub> or **0.2% proof strength** *R*<sub>p0.2</sub>. |
| **Density ρ** | Optional unless you include [self-weight](../loads/self-weight.md). |
| **Poisson’s ratio ν** | Optional and strictly between −1 and 0.5. It does not enter the calculation. |

## Which strength value should I use?

Use *R*<sub>e</sub> for a material with a distinct yield point. If the data sheet gives the stress at 0.2% permanent strain instead, choose *R*<sub>p0.2</sub>. Tensile strength *R*<sub>m</sub> is not a substitute. Check the delivery condition and thickness range before using the value.

## Set a missing strength type { #type }

Custom materials in older files may show **Type not specified**. Before saving or creating a report, set *R*<sub>e</sub> or *R*<sub>p0.2</sub> in the [segment’s material editor](../projects/material.md#adjust).
