# Assign a cross-section

Use the **Section** field on the segment card to search for a cross-section or reuse one from another segment. In an open project, **File → Beam sections …** takes you to the cards.

<figure class="spandraft-detail" style="--screenshot-width: 27rem"><img src="../assets/screenshots/auswahl-querschnitt.png" alt="Segment 1 with Frame rail selected under In project and a favorite of the same name marked Different definition."></figure>

## Why does the same cross-section appear twice? { #project }

The check mark identifies the current section. In this example, the *Frame rail* under **In project** is 80 mm high. The library entry under **Favorites** has since changed to 100 mm. **Different definition** flags the discrepancy.

To use the original dimensions on another segment, choose the entry under **In project**. For the new height, choose the favorite. If both name and definition match, the drop-down lists only the project copy.

**Check the dimensions first.** Open [Section library …](../sections/library.md#compare) to preview both versions. **Use for beam** or **Use for …** returns the selected section to the draft.

In the drop-down, selecting an entry puts it straight into the draft. Confirm with **Apply** for an existing beam or **Create** for a new project. The project stores the section and its dimensions.

## Adjust a section for one segment only { #adjust }

To make the frame rail taller in one segment, edit it on that segment’s card. The other segments and the library entry keep their dimensions.

<ol class="spandraft-steps">
  <li><strong>Open the project copy</strong><br>The pencil next to the section opens <b>Edit project section</b>.</li>
  <li><strong>Change the height</strong><br>The preview updates the dimensions and section properties. You can keep the same name.</li>
  <li><strong>Apply the change</strong><br><b>Use for …</b> returns the section to the card. <b>Apply</b> updates the project.</li>
</ol>

**Want to reuse this version?** While editing, **Save to library** creates a separate entry. If the name is taken, give the new version a different name. The library entry remains even if you discard the changes to the beam.

## Define a new section on the beam

**New cross-section…** opens the editor for the current segment. A one-off section needs no [library entry](../sections/manage.md).

- [Change the shape, dimensions or name and correct invalid entries](../sections/dimensions.md)
- [Import a profile from a DXF or DWG drawing](../sections/cad-import.md)
- [Section properties and axes](../sections/properties.md) · [Orientation on the beam](orientation.md)
- [Enter properties from a section table](../sections/custom.md)
