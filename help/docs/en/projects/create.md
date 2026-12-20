# Create and edit a project

Start with **File → New Project**. One segment is enough if the cross-section, orientation and material stay the same along the beam. A load or support between the ends does not require a separate segment.

## Define the beam { #create }

<figure class="spandraft-detail" style="--screenshot-width: 28rem"><img src="../assets/screenshots/neues-projekt.png" alt="New Project with one beam and the Add segment option."></figure>

Enter the length and choose a [cross-section](section.md) and [material](material.md) for the first segment. Check the [orientation](orientation.md) of the section. For a stepped beam, **Add segment** adds the next segment on the right. The segment lengths add up to the total beam length.

**Create** opens the sketch once all segments are complete. Add [supports](../background/troubleshooting.md) to run your first calculation. The [simply supported beam](../getting-started/first-calculation.md) includes a load and results you can check.

## Project information { #information }

Use **File → Project information …** to add a title, author, project and reference for the [report](../results/stress-safety.md). These details are optional.

## Edit an existing project

**File → Beam sections …** opens the [beam layout](segments.md). Edit supports and loads in the [sketch](../model/edit.md). To keep the original file, use [Save As](../getting-started/overview.md) for a separate version.
