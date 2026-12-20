# Positions and segment changes

To keep a support at the right end as the beam grows, enable **Keep at the segment end**. Snapping to the end alone sets only the current position.

## Measured from { #reference }

<span id="help-position-reference"></span>

On a beam with several segments, changing **Measured from** changes the reference without moving the element. Choices include the beam start and any segment containing the position. At an internal boundary, either neighboring segment is available. Each end of a distributed load has its own reference.

| Reference | What happens when a segment changes? |
| --- | --- |
| **Beam start** | The global position *x* stays fixed. |
| **Segment n** | **Distance** from the start of this segment stays fixed. The global position *x* appears below the field. Extending an earlier segment moves the element along with its segment. |
| **Keep at the segment end** | The element follows the end even when that segment changes length. This option appears at the end of a segment and identifies it on a multi-segment beam. Snapping alone leaves it off. |

Initially, segment 1 is 100 mm long and segment 2 is 200 mm long. F1 is 150 mm from the beam start. F2 is 100 mm from the start of segment 2.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-positionsbezug-vorher.png" alt="Before extending the beam, F1 is at 150 mm and F2 at 200 mm."></figure>

Extending segment 1 to 200 mm leaves F1 at 150 mm. F2 moves 100 mm to the right, to 300 mm.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-positionsbezug-nachher.png" alt="After extending the beam, F1 is at 150 mm and F2 at 300 mm."></figure>

## Which reference applies when placing or moving an element?

On a single segment, new positions use the beam start. On a multi-segment beam they use the segment under the element. At an internal boundary, the segment starting on the right takes precedence.

Dragging preserves a beam-start reference. A segment reference switches when you drag into another segment. On the boundary of the original segment, it stays with that segment. Numeric input uses the selected reference. Changing the position of an element tied to an end replaces that tie with a fixed distance.

## Shorten the beam or change segments { #shorten }

For a single segment, edit the dimension at the right end. For several segments, change the individual lengths under [Beam sections](../projects/segments.md#segment).

SpanDraft checks that all elements remain valid. The dialog identifies affected elements if their segment disappears, a distance no longer fits, two incompatible supports coincide or the ends of a distributed load cross. Shortening can also leave a position measured from the beam start outside the beam. Move or edit the affected elements first. If a connection should follow the end as the segment gets shorter, tie it to that end.
