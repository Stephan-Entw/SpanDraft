# Report

<span id="help-action-create-report"></span>

Once results are available, **Create report…** under **Results** or **File → Report…** (<kbd>Ctrl</kbd>+<kbd>P</kbd>) opens the project information. **Create report** opens the preview and applies any changes to those details to the project.

The selected content groups are fixed. Choose whether to include [object notes](#help-report-object-notes) in the preview.

<figure class="spandraft-window single-row">
  <a href="assets/screenshots/bericht.png"><img src="assets/screenshots/bericht.png" alt="Report preview for the simply supported beam"></a>
  <ol class="spandraft-callouts">
    <li class="top report-output" data-anchor="bericht#ausgabe"><a href="#output"><b>Save PDF, Print</b></a></li>
    <li class="top" data-anchor="bericht#seiten"><a href="#view"><b>Pages</b><span>Navigate</span></a></li>
    <li class="top" data-anchor="bericht#zoom"><a href="#view"><b>Zoom</b><span>25 to 400%</span></a></li>
    <li class="top inset-caption close-report" data-anchor="bericht#schliessen"><a href="#view"><b>Close report</b><span>Back to editor</span></a></li>
    <li class="bottom" data-anchor="bericht#seite"><a href="#content"><b>Report page</b><span>Print layout</span></a></li>
  </ol>
</figure>

## Contents { #content }

The preview shows the confirmed model on A4 pages. **Governing results** includes the positions of maximum deflection and bending moment and the [safety factor](results/stress-safety.md) formula. The report records the assumptions, rounding, software version and date.

Each segment has section and material properties. [Custom sections](model/material-cross-section.md) have no drawing. Hidden [self-weight](loads/self-weight.md) still appears in the distributed loads table. Units and rounding follow your [settings](model/coordinates-units.md).

All three report diagrams show the vertical plane. **Lateral** and **Combined** apply only to the on-screen results.

## Include notes

<span id="help-report-object-notes"></span>

When at least one element has a [note](model/labels.md), **Include object notes** appears in the preview. It is on by default and applies to PDF and print. Clear it to omit internal comments without deleting them from the project.

## Preview and output { #view }

Zoom from 25 to 400%, or choose **Show whole page** or **Fit to page width**. Press <kbd>Esc</kbd> to return to the editor.

### Save a PDF or print { #output }

**Save PDF** creates a separate file. Choose a different path from the project file. SpanDraft prevents the report from overwriting the project. On Windows, **Print** opens the system print dialog.

- **Cannot create or output the report?** Check the PDF destination and write permissions, or check the selected printer.
- **Missing strength type?** For materials in older projects, [specify Re or Rp0.2](model/material-cross-section.md) before creating the report.
