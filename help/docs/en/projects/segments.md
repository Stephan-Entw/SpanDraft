# Edit beam segments

A segment has a constant cross-section, material and orientation. On a stepped shaft, for example, a new segment starts wherever the diameter changes.

## Change the length or cross-section { #segment }

Select a segment under **Model** to open its settings next to the list. To edit the entire beam, use **File → Beam sections …**.

<figure class="spandraft-detail" style="--screenshot-width: 36rem"><img src="../assets/screenshots/abschnitte.png" alt="Segment 1 is 100 mm long with a 30 mm diameter circular section. The beam is 400 mm long."></figure>

Length is measured from the start of the segment. Extending it shifts all subsequent segments to the right. The [position reference](../model/positions.md) determines whether a support or load moves with them.

[Section](section.md), [orientation](orientation.md) and [material](material.md) apply to the selected segment. **Apply** checks the entire draft, including edits to other segments. **Cancel** discards all pending changes.

## Add a step

Use **+** next to the beam model to append a segment on the right. To insert one in the middle, open **…** on the adjacent segment and insert before or after it. **Duplicate** copies length, section, orientation and material. Supports and loads stay separate.

To keep the overall length, shorten the original segment by the length of the new one. Before removing a segment, check for elements such as a support [tied to its end](../model/positions.md#shorten).

[Undo](../model/edit.md#undo) reverses changes made directly under **Model**, including duplicating or removing a segment.

[Compare results across segments](../results/stress-safety.md)
