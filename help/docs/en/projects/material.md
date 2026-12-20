# Assign a material

Search by designation or material number in the **Material** field on the segment card. In an open project, **File → Beam sections …** takes you to the cards.

<figure class="spandraft-detail" style="--screenshot-width: 27rem"><img src="../assets/screenshots/auswahl-werkstoff.png" alt="S235JR selected under In project and listed under Built-in materials. Both rows show 210 GPa and 235 MPa."></figure>

## Why is S235JR listed twice? { #select }

**In project** lists materials already in use. Choose this copy to give another segment the same properties. The check mark identifies the material assigned to the current segment.

**Built-in materials** lists catalog values. In this example both entries have the same Young’s modulus and yield strength. If you adjust the yield strength in the project, the difference appears on the right.

Select a row to put that material into the draft. Confirm with **Apply** for an existing beam or **Create** for a new project. Later changes to the library leave the saved project values unchanged.

For thickness and delivery condition, open [Material library …](../model/material-cross-section.md). **Use for beam** or **Use for …** returns you to the segment.

## Adjust the material for one segment { #adjust }

The pencil next to **Material** opens the segment’s material properties. You can adjust the yield strength for a different thickness without affecting other segments or the library entry. A higher yield strength increases the safety factor at the same stress. Deflection stays the same if Young’s modulus and loading are unchanged.

Use **Create material…** in the drop-down to define a material. To reuse it in future projects, [save the project material to the library](../model/material-cross-section.md).

If you see **Type not specified**, set the [strength type](../model/material-cross-section.md). If your materials are missing, check the [filters and file access](../model/material-cross-section.md).
