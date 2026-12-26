# Choose a shape and set dimensions

SpanDraft calculates section properties from the dimensions of an idealized shape. You can also [import other profiles from a CAD drawing](cad-import.md). If your design requires the exact values from a section table, [enter them directly](custom.md).

## Choose a shape { #shape }

Start with **New section** in the library or **New cross-section…** on the beam. The drop-down above the dimensions lets you change the shape.

<div class="spandraft-reference-table">
<table>
  <thead><tr><th scope="col">Shape</th><th scope="col">Dimensions</th></tr></thead>
  <tbody>
    <tr><td><img src="../assets/forms/section_rectangle.svg" width="24" height="24" alt="">Rectangle</td><td>Width <i>b</i> and height <i>h</i></td></tr>
    <tr><td><img src="../assets/forms/section_rectangular_tube.svg" width="24" height="24" alt="">Rectangular<wbr> hollow section</td><td>Outside width <i>b</i>, outside height <i>h</i>, wall thickness <i>t</i> and outside radius <i>r</i></td></tr>
    <tr><td><img src="../assets/forms/section_circle.svg" width="24" height="24" alt="">Circle</td><td>Diameter <i>d</i></td></tr>
    <tr><td><img src="../assets/forms/section_round_tube.svg" width="24" height="24" alt="">Circular<wbr> hollow section</td><td>Outside diameter <i>D</i> and wall thickness <i>t</i></td></tr>
    <tr><td><img src="../assets/forms/section_i_profile.svg" width="24" height="24" alt="">I/H section</td><td rowspan="3">Overall height <i>h</i>, width <i>b</i>, web thickness, flange thickness and fillet radius <i>r</i></td></tr>
    <tr><td><img src="../assets/forms/section_u_profile.svg" width="24" height="24" alt="">U section</td></tr>
    <tr><td><img src="../assets/forms/section_t_profile.svg" width="24" height="24" alt="">T section</td></tr>
    <tr><td><img src="../assets/forms/section_angle_profile.svg" width="24" height="24" alt="">Angle</td><td>Width <i>b</i>, height <i>h</i>, common leg thickness <i>t</i> and inside radius <i>r</i></td></tr>
  </tbody>
</table>
</div>

## Check the preview { #dimensions }

Measure both legs of an angle to the outside edge. In this example the horizontal leg is 60 mm wide and the vertical leg is 100 mm high. Both dimensions include the 8 mm thickness.

<figure class="spandraft-window"><a href="../assets/screenshots/profilmasse.png"><img src="../assets/screenshots/profilmasse.png" alt="Dimensioned angle with b = 60 mm, h = 100 mm, t = 8 mm and r = 0 mm."></a></figure>

Set *r* to 0 for sharp corners. For a rectangular tube, enter the **outside radius**. SpanDraft subtracts the wall thickness to obtain the inside radius. If the outside radius is smaller than the wall thickness, the inside corner stays sharp.

The preview shows the [section axes](properties.md). To rotate the section on the beam, change its [orientation](../projects/orientation.md) and keep the geometry as drawn.

## Why does the preview differ from my input? { #messages }

If a dimension is missing or invalid, the last valid preview stays visible. Check the highlighted value against the adjacent dimensions.

- **No opening in a tube.** With an outside diameter of 40 mm, the two walls together must be thinner than 40 mm. A wall thickness of 20 mm closes the opening.
- **No room for the web.** On an I/H section, leave space between the flanges for the web.
- **Radius too large.** The curve must fit inside the opening or overhang. Try *r* = 0 to check the rest of the geometry first.

## Name and save the section { #name }

The automatic name reflects the shape and dimensions. Use the pencil next to the name to enter your own. **Use automatic name** restores the dimension-based name.

In the library, **Save** stores the entry. On the beam, **Use for beam** or **Use for …** returns the draft to the segment card. [Saving it to the library](manage.md#project) is a separate choice.
