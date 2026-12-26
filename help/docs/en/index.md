# User Manual

SpanDraft analyzes straight beams with supports, hinges and loads. Select a label around the image to open the corresponding topic.

<figure class="spandraft-window single-row overview-callouts">
  <a href="assets/screenshots/fenster.png"><img src="assets/screenshots/fenster.png" alt="Simply supported beam in SpanDraft with menus, toolbar, sketch, model, diagrams and results"></a>
  <ol class="spandraft-callouts">
    <li class="top" data-anchor="fenster#menue"><a href="files/projects.md"><b>Menus</b><span>File and<br>Edit</span></a></li>
    <li class="top start" data-anchor="fenster#werkzeugleiste"><a href="model/edit.md#place"><b>Tools</b><span>Loads, supports<br>and hinges</span></a></li>
    <li class="top" data-anchor="fenster#skizze"><a href="model/edit.md"><b>Sketch</b><span>View and edit<br>the beam</span></a></li>
    <li class="bottom" data-anchor="fenster#uebersicht"><a href="model/edit.md#edit"><b>Model</b><span>Open elements<br>directly</span></a></li>
    <li class="bottom" data-anchor="fenster#diagramme"><a href="results/diagrams.md"><b>Diagrams</b><span>Deflection, shear force, bending moment</span></a></li>
    <li class="top" data-anchor="fenster#kennwerte"><a href="results/indicators.md"><b>Key indicators</b><span>Compare<br>segments</span></a></li>
  </ol>
</figure>

In SpanDraft, <kbd>F1</kbd> opens help for the tool or field under the pointer or in focus. If it has no specific topic, this page opens instead.

## Common tasks

- [Create a project](projects/create.md) and [edit beam segments](projects/segments.md)
- Assign a [cross-section](projects/section.md) and [material](projects/material.md)
- [Place supports and loads in the sketch](model/edit.md#place)
- [Read values with the probe](results/probe.md#probe) or [compare segments](results/indicators.md)
- [Save a report as a PDF](report.md#output)

You can also [create cross-sections](sections/library.md), [import profiles from CAD](sections/cad-import.md) and [compare materials](materials/library.md) without opening a project.

## Examples

<div class="spandraft-example-cards">
  <a class="spandraft-example-card" href="examples/simply-supported.md"><img src="assets/beispiel-belastung.png" alt="Pin and roller with a central point force"><strong>Simply supported beam</strong><span>Why does the probe show two shear forces?</span></a>
  <a class="spandraft-example-card" href="examples/cantilever.md"><img src="assets/beispiel-kragarm.png" alt="Cantilever with a distributed load"><strong>Cantilever beam</strong><span>When does the beam deflect sideways?</span></a>
  <a class="spandraft-example-card" href="examples/stepped-shaft.md"><img src="assets/beispiel-welle.png" alt="Three-segment shaft with a point force"><strong>Stepped shaft</strong><span>Where is bending stress highest?</span></a>
</div>

## Troubleshooting

- [No results yet](results/calculation.md#messages)
- [Model is unstable](results/stability.md#restraints)
- [Cannot apply a segment change](model/positions.md#shorten)
- [Recover unsaved work](files/recovery.md)
- [Orientation unavailable](projects/orientation.md#manual)
- [Cannot open or save a project](files/projects.md#messages)
- [Missing or locked library](files/troubleshooting.md)

The technical documentation covers the [calculation model](https://spandraft.com/technical/calculation-model-and-assumptions/) and [independent solver verification](https://spandraft.com/technical/solver-verification/).
