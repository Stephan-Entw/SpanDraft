# Import a section from CAD

<span id="help-cad-import"></span>

For extrusions and special profiles that none of the [basic shapes](dimensions.md#shape) covers, SpanDraft takes the outline from a DXF or DWG drawing. Section properties, orientation, analysis and report then work as they do for any other geometric shape.

<figure class="spandraft-window">
  <a href="../assets/screenshots/cad-import.png"><img src="../assets/screenshots/cad-import.png" alt="Import of a hollow profile of 60 × 40 mm. The material is filled in the drawing; the preview and section properties are on the right."></a>
  <ol class="spandraft-callouts">
    <li class="top" data-anchor="cad-import#groesse"><a href="#size"><b>Size</b><span>Check unit and scale</span></a></li>
    <li class="top" data-anchor="cad-import#zeichnung"><a href="#selection"><b>Drawing</b><span>Click the material</span></a></li>
    <li class="top end" data-anchor="cad-import#uebernehmen"><a href="#import"><b>Apply</b><span>Hand over the section</span></a></li>
    <li class="bottom" data-anchor="cad-import#werkzeuge"><a href="#selection"><b>Tools</b><span>Select, add, measure</span></a></li>
    <li class="bottom" data-anchor="cad-import#werte"><a href="properties.md"><b>Section properties</b><span>Check the result</span></a></li>
  </ol>
</figure>

## Import a profile { #import }

<ol class="spandraft-steps">
  <li><strong>Open the file</strong><br>In the library, choose <b>New section → Import DXF/DWG …</b>. On the beam, the same action is in the drop-down of the <b>Section</b> field.</li>
  <li><strong>Click the profile</strong><br>If the drawing contains only one closed profile, it is already selected. Otherwise click into its material.</li>
  <li><strong>Check the outer size</strong><br>Under <b>Size</b> on the left you should see the actual dimensions of the profile.</li>
  <li><strong>Apply</strong><br>In the library this starts a draft and suggests the file name as its name. On the beam the section editor opens, and <b>Use for …</b> puts the profile on the segment card.</li>
</ol>

The position in the drawing becomes the 0° orientation. **Rotate** and **Mirror** align the profile before you apply it. **Edge horizontal** and **Edge vertical** only need a click on a straight edge.

To import several drawings at once, choose **… → Import several DXF/DWG files …** in the section library. Check the [preview](../files/exchange.md#import). Import any drawing without a single unambiguous profile separately.

## Outer size, unit and scale { #size }

!!! warning "Only the outer size reveals a wrong unit"
    A drawing in inches that is read as millimeters gives a valid but far too small profile. Compare the **Outer size** with the drawing before you apply.

If the file names no unit, SpanDraft assumes millimeters and says so. For a drawing at a scale of 2:1, enter this ratio under **Scale**.

## Measure distances and radii { #measure }

Use **Measure** in the toolbar to check a wall thickness, a slot width or a radius, for example to confirm the unit and the scale.

<figure class="spandraft-detail" style="--screenshot-width: 34rem"><img src="../assets/screenshots/cad-messen.png" alt="Measured width of the left chamber: the dimension line is perpendicular to the web, with 25.5 mm beside it."></figure>

- **Point to point** – click any two places on the outline. The pointer snaps to ends and intersections.
- **Point to line** – click a place on the outline, then the straight line the dimension line should be perpendicular to. If the line does not reach that far, a dashed extension shows where the distance is measured.
- **Radius** – click an arc or a circle.

The result stays until the next click on the outline or until Esc, and it is not saved. If a rounded corner consists of many short lines, the drawing contains no radius. SpanDraft tells you so.

## Select material and holes { #selection }

With **Area**, a click fills a region as material and another click empties it. If center lines divide the profile, click the adjoining parts one after the other. A region that lies apart replaces the current selection, because a section is exactly one connected piece.

With **Element** you select or deselect individual lines. A dragged frame picks up all elements it encloses or touches.

Dimension lines, text and title blocks can stay in the file as long as they are not selected. An outline can consist of lines, arcs, circles, polylines, ellipses and splines.

## Close open connections { #open }

If two ends do not meet, the outline is open and **Apply** stays disabled. SpanDraft joins the smallest deviations itself and counts them on the left under **Automatic corrections**. All other places are up to you. In this example, 0.4 mm are missing between the rounded corner and the top edge.

<figure class="spandraft-detail" style="--screenshot-width: 30rem"><img src="../assets/screenshots/cad-luecke.png" alt="Gap of 0.4 mm marked in red at the upper left corner, with the answers Line and Arc."></figure>

<div class="spandraft-reference-table">
<table>
  <thead><tr><th scope="col">Answer</th><th scope="col">Effect</th></tr></thead>
  <tbody>
    <tr><td><strong>Merge</strong></td><td>Lengthens or shortens the existing elements until they meet. Offered only if the gap is within <b>Close gaps up to</b>.</td></tr>
    <tr><td><strong>Line</strong></td><td>Adds a straight piece between the two ends.</td></tr>
    <tr><td><strong>Corner</strong></td><td>Continues both sides straight until they intersect.</td></tr>
    <tr><td><strong>Arc</strong></td><td>Joins the ends without a kink. With <b>Arc …</b> a click in the drawing sets the curvature.</td></tr>
    <tr><td><strong>Deselect</strong></td><td>Takes a loose or protruding line out of the selection.</td></tr>
  </tbody>
</table>
</div>

If a longer piece is missing, draw it with **Line** or **Arc** from the toolbar. The CAD file itself does not change. **Edit → Reset changes** takes back all additions, decisions and rotations.

## How accurate is the imported outline? { #accuracy }

Straight lines and circular arcs stay as they are. SpanDraft replaces ellipses, splines and rounded corners that were split into many short lines by a few lines and arcs. All deviations together stay below **Max. contour deviation**, which is 0.01 mm by default. You find it on the left under **Accuracy**.

## Why can’t I apply the profile? { #messages }

- ***1 open connection*** – **Show** in the status bar takes you to the place in the drawing.
- ***2 separate sections selected*** – Deselect all but one with **Area**.
- ***Contours overlap or touch*** – The outline crosses itself in the drawing, or a hole reaches the edge.
- ***1 unusable element*** – Deselect it and replace it with lines or arcs.
- ***The file contains no readable drawing.*** – Save the drawing as DXF again in your CAD program.

If this does not help, **Help → Copy import diagnosis** puts all findings on the clipboard for a support request.

## Read a changed drawing again { #again }

In the editor of an imported profile, **Import geometry again …** replaces only the outline. Name, group and favorite stay, and so does the orientation if it is compatible. Saved projects keep their [own copy](../projects/section.md#project).
