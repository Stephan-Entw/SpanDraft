# DEV-82 manual acceptance

Choose **CAD-Import (experimentell)** and open the drawing. Select only the
material contours. Use **Geschlossene Kontur wählen** for complete connected
contours and direct selection for open chains. **Ansicht** filters the
display. The import identifies the drawing space from the selection. If
the selection spans different drawing spaces, reset it and select the
required view. For more than one candidate material region, use
**Außenkontur über Kante wählen**.

1. Choose **Zeichnungseinheit** and enter the drawing-to-actual ratio in
   **Maßstab Zeichnung : tatsächlich**. Review the unit hint and indicative
   dimensions. Use mm and `1:1` for the references unless specified below.
   A ratio of `2:1` halves the physical size of the stored coordinates.
   Block scales are already applied.
2. Keep the defaults of 0.01 mm for contour tolerance and 0.0001 mm each for
   connection and plane tolerance unless the reference calls for another
   value. Press **Querschnitt automatisch aufbereiten**. This uses the
   visible scale and authorizes eligible XY reconciliation within the local
   and total budgets. The result reports the measured shift. Selective
   circular approximation follows from the analytic conversion.
3. If connection repairs are proposed, retain the desired repairs and select
   **Geometrische Änderungen bestätigen**. The resulting section remains
   a preview. Project adoption and acceptance of its displayed scale are
   part of DEV-83.
4. Check the physical extents, material topology, error certificate and Core
   properties. **Technische Diagnosen** contains the original and current
   findings. **Abbrechen** discards the active result. Changing an input
   invalidates the corresponding consent and result.

## Reference selections

Use a **0.01 mm** contour tolerance, **mm** and **1:1**, except where noted.
Handle ranges are inclusive and hexadecimal. They identify the reference
geometry if the drawing contains multiple views.

| Drawing | Select and apply | Expected Core result |
| --- | --- | --- |
| A, DXF and DWG | Select each rectangle separately, handles `18F–192` and `370–373`. | 2,400 mm² each. |
| B, DXF and DWG, plate | Select `183–187`. | One eccentric hole, 2,380.365046 mm². |
| B, DXF and DWG, C section | Select `16F–182`. Confirm eight quarter-circle repairs at 0.0001 mm. | Analytic section, 310.068670 mm². |
| C-Profil-Inventor.dwg | Select the right-hand C section, `1AD–1C0`. Confirm eight quarter-circle repairs at 0.0001 mm. | Analytic section, 311.167432 mm². |
| C1 and C2, DXF and DWG | Select `16F` and `170` in each file. | One hole per file. Product areas at 0.01 mm are 102.728023 mm² and 101.313820 mm² respectively. |
| D1, DXF and DWG | Open the technical sheet and inspect reader status and preview coverage. The exploratory end view uses `1BA–1BC`. | 119 analytic preview curves in both formats. The DXF reader completed and the DWG reader reported partial coverage. Full section acceptance is outside this case. |
| D2, DXF and DWG | Select the 2:1 cut, `1B6–1BD`, and exclude SOLID symbols. Set **mm and 2:1**. For DWG confirm the endpoint repair at 0.0001 mm. | One rectangular hole, 1,075.2 mm². |
| Profil with and without frame, DXF and DWG | Select the front material outlines including the holes. Leave the frame, other views, dimension pictures and the six crossing centre-mark lines unselected. The framed front is insert path `89/7E` with centre marks `F6–FB`. The unframed front is `79/76` with marks `7A–7F`. Confirm the automatically proposed repairs at 0.0001 mm. | 13 holes, 1,270.350577 mm². |
| Zwei Viereckprofile, with and without frame | Select one outline at a time. With frame and in `Zwei Viereckprofile Zwei Viereckprofile.dxf`, use `EC–EF` or `F0–F3`. Unframed use `72–75` or `76–79`. Exclude frame and exploded graphics. | 3,000 mm² or 3,186.819264 mm². |
| 1108061.dxf | Select the material contours, confirm the automatically proposed repairs at 0.0001 mm. | Five holes, 2,686.587655 mm². |
| 8080.dxf | Select all ten closed polylines, `6F, 3F7, 439, 445, 451, 493, 49F, 4E1, 4ED, 52F`. Use plane tolerance **0.0001 mm** and start automatic preparation. Repeat with contour tolerance **0.001 mm**. | One outer contour and nine holes. 2,678 analytic lines, 16 analytic arcs, 5,952 chords. At 0.01 mm, total bound 0.002409572 mm and Core area 1,549.119496 mm². At 0.001 mm, 16,000 chords and total bound 0.000240957 mm. |

The independent DXF mechanics checks cover A, B, C1, C2, D2, the historical
rectangle variants and 8080. DXF/DWG counterpart comparisons use the
corresponding qualified DXF results. For A, B, C1, C2 and D2, the areas and centroidal and principal moments agreed in the counterpart runs. The historical front profiles,
C-Profil-Inventor and 1108061 have no independent full-section mechanics
reference here. Their values are reproducible product results.

The consolidated 8080 run matched the previous segment counts and error
bound. The area exceeded the analytical DXF reference by 0.002602%.
