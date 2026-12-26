# Find and compare cross-sections

The **Section library** is your collection of reusable cross-sections. Open it from the start page or via **Edit → Section library …**. The same collection is available in every project.

**Empty library?** Only saved entries appear in the list. [New section](manage.md#new) offers eight [basic shapes](dimensions.md#shape) — rectangle, rectangular tube, circle, circular tube, I/H, U, T and angle. You can also [import a profile from CAD](cad-import.md) or [enter tabulated properties](custom.md).

<figure class="spandraft-window single-row">
  <a href="../assets/screenshots/profilbestand.png"><img src="../assets/screenshots/profilbestand.png" alt="Nine library entries. Frame rail is selected in Favorites and Frame construction. The preview shows its dimensions and properties."></a>
  <ol class="spandraft-callouts">
    <li class="top" data-anchor="profilbestand#filter"><a href="#search"><b>Search and filter</b><span>Narrow the list</span></a></li>
    <li class="top" data-anchor="profilbestand#neu"><a href="manage.md#new"><b>New section</b><span>Add an entry</span></a></li>
    <li class="top" data-anchor="profilbestand#profil"><a href="#compare"><b>Preview</b><span>Check dimensions</span></a></li>
    <li class="bottom" data-anchor="profilbestand#gruppen"><a href="manage.md#groups"><b>Groups and favorites</b><span>Organize sections</span></a></li>
    <li class="bottom" data-anchor="profilbestand#aktionen"><a href="manage.md#entries"><b>Duplicate</b><span>Create a variant</span></a></li>
  </ol>
</figure>

## Find a saved section { #search }

Search by name, shape, dimensions or group. Filter by **Frame construction** and search for *Rectangle* to find *Frame rail*, even though its name omits the shape.

**Why is Frame rail highlighted twice?** The star also lists it under **Favorites**. Both rows refer to one entry, so edits appear in both places.

[Manage groups and favorites](manage.md#groups) · [Create or edit entries](manage.md)

## Compare sections { #compare }

Select a column heading to sort within each group. Select it again to reverse the order. For example, sort by *I*<sub>y</sub> to find the largest value in *Frame construction*.

- **Second moment of area I** — For the same material, a larger *I* about the principal axis of interest gives greater bending stiffness about that axis.
- **Section modulus W** — If the two sides differ, the list shows the smaller value. The [details](properties.md) show both.

The preview on the right shows the selected entry. Double-click to edit it. Set the [orientation](../projects/orientation.md) separately for each segment.

## Where is my project section? { #project }

A section defined only on the beam stays in the project. Open **Section → Section library …** on the segment card to [choose a section for the beam](../projects/section.md#project). This view adds **In project**, where you can also [save a section to the library](manage.md#project).

To [change just one segment](../projects/section.md#adjust), edit the project copy. If a saved entry is missing even with the search cleared and **All groups** selected, check [library recovery](../files/libraries.md).

[Check missing entries or groups](../files/troubleshooting.md) · [Back up the library](../files/libraries.md)
