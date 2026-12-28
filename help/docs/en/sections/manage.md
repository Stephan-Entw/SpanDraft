# Create and manage cross-sections

Create a library entry from a basic shape, a copy or a [project section](#project). **Duplicate** keeps the original when you need a variant.

## Save your first section { #new }

Open the **Section library** on the start page or from **Edit**. Here is how to create a rectangular frame rail.

<ol class="spandraft-steps">
  <li><strong>Choose a shape</strong><br>Under <b>New section → Rectangle</b>, set width <i>b</i> to 40 mm and height <i>h</i> to 100 mm. Check which side is vertical in the preview.</li>
  <li><strong>Set the name and group</strong><br>Use the pencil to replace the automatic name with <i>Frame rail</i>. Under <b>Library group</b>, choose a group of your own or keep the automatic grouping by shape.</li>
  <li><strong>Save</strong><br>The section is now available in other projects. Set its orientation when you assign it to the beam.</li>
</ol>

[Dimensions for other shapes](dimensions.md#shape) · [Take a profile from a CAD drawing](cad-import.md) · [Enter properties from a section table](custom.md)

## Duplicate, edit or delete { #entries }

**Keep both heights.** Select *Frame rail*, choose **Duplicate** and change the copy’s height to 120 mm. Save it as *Frame rail 120*. The copy inherits the original’s custom group. You can mark it as a favorite independently.

**Replace the original.** Choose **Edit…**, change the height and **Save**. Future selections use the new height.

**Remove an entry.** Confirm **Delete** to remove the section from both the library and your favorites.

Existing projects keep their sections. To use the updated entry, [assign it to the segment again](../projects/section.md#project).

## Save a project section to the library { #project }

On the segment card, open **Section → Section library …**. Under **In project**, choose **Save to library** from the section’s context menu. Check the name and group, then **Save**. Names must be unique across the entire library, even across groups.

## Groups and favorites { #groups }

The **star** adds a section to Favorites. Select it again to remove the star and keep the group assignment.

- **Create a group.** In the section’s context menu, choose **Move to group → New group …** and enter a name. The section moves into the new group immediately.
- **Move a section.** Choose another group in the same menu. To return to automatic grouping, choose the matching group under **by shape**, such as *Rectangle*.
- **Rename or reorder groups.** The **…** menu next to a group name also offers **Move up** and **Move down** for custom groups.
- **Delete a group.** Its entries remain in the library under their respective shapes.

[Export and import sections](../files/exchange.md)
