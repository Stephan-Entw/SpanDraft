# Place and edit elements

Place supports, hinges and loads in the sketch. The axis starts at *x* = 0 on the left. Its labels give distances from the left end in the selected [length unit](../settings/units.md#units). Ticks mark segment boundaries.

## Place an element { #place }

Select a tool on the toolbar. A preview follows the pointer along the beam, showing the position and flagging incompatible combinations. Click to open the dialog at the proposed position. For a [distributed load](../loads/distributed.md), click twice to set both ends.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-setzen.png" alt="Point force preview at x = 150 mm."></figure>

The preview snaps to beam ends, segment boundaries and existing elements. [Hinges](../supports/hinge.md) cannot snap to beam ends. Elsewhere, placement and dragging round to whole millimeters regardless of the display unit. Enter intermediate values in the dialog. Select the active tool again or press <kbd>Esc</kbd> to stop placing elements. [Self-weight](../loads/self-weight.md) is a toggle and requires no position.

## Select, move or delete an element { #edit }

Use **View** to show **Model** and **Results** independently. **Model** also gives access to [segment lengths and sections](../projects/segments.md).

Select the symbol, its label or the name under **Model** to edit an element. If several elements overlap, the sketch may offer a list of matches. Use **Model** to reach an element whose label is hidden.

Dragging a support, hinge or load uses the same snapping as placement. Drag either end of a distributed load independently. Release at a valid position to review it in the dialog. **OK** applies the change. **Delete** removes an existing element.

### Change a support in place { #support }

**Support type** changes the restraint at the same position. Only one support is allowed at each position, except for a [translational and rotational spring pair](../supports/translational-spring.md#pair). See [Hinge](../supports/hinge.md#same) for compatible supports.

Should the roller stay at the end when the beam length changes? [Tie its position to the segment end](positions.md#reference).

<figure class="spandraft-dialog"><img src="../assets/screenshots/dialog-lager.png" alt="Roller support at the beam end with the option to keep it at the segment end."></figure>

## Schematic drawing and labels { #schematic }

SpanDraft spreads closely spaced positions apart in the sketch. When **Schematic drawing** appears below the axis, read distances from the axis labels.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-schematisch.png" alt="Schematic spacing for a point force 4 mm from the end."></figure>

[Move labels and edit names and notes](labels.md)

## Undo and redo { #undo }

**Edit → Undo** (<kbd>Ctrl</kbd>+<kbd>Z</kbd>) reverses the last applied project change, including deleting an element, moving a label or applying a beam draft. **Redo** (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>Z</kbd> or <kbd>Ctrl</kbd>+<kbd>Y</kbd> on Windows) restores it. In an input field, these shortcuts affect the text.
