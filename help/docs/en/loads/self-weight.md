# Self-weight

<span id="help-tool-self-weight"></span>

**Self-weight** on the toolbar switches the beam’s own weight on or off. SpanDraft applies it as a downward distributed load over the full length.

*g* = −*ρ* · *A* · 9.80665 m/s²

Here *ρ* is material density and *A* is cross-sectional area. Upward is positive. A single segment carries load *g*. With multiple segments, each has its own intensity and label, *g1*, *g2* and so on.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-eigengewicht.png" alt="Self-weight g along the beam."></figure>

## Check self-weight by segment { #display }

Select the load in the sketch or under **Model** to inspect the values. They are read-only. Density comes from the material and area from the cross-section.

Each segment has its own block showing self-weight, **Cross-sectional area** and **Density**. The different shaft diameters in this example give different values for *g1* and *g2*.

<figure class="spandraft-dialog"><img src="../assets/screenshots/dialog-eigengewicht.png" alt="Self-weight, area and density for segments 1 and 2."></figure>

**Delete** switches self-weight off, just like the toolbar toggle. Both **Hide** and **Delete** affect the entire beam.

!!! warning "Hidden self-weight still acts on the beam"

    **Hide** changes only the drawing in the sketch and report. All results still include self-weight. It remains listed under **Model** and in the report’s distributed loads table. The project saves the visibility setting, even when you switch self-weight off and back on.

## Messages

| Message | What to do |
| --- | --- |
| *Self-weight cannot be included. No density is specified for the material.* | [Choose a material with a density](../projects/material.md) or [add a density to your material](../model/material-cross-section.md). On a multi-segment beam the message identifies the first segment missing a density. It also appears if you select a material without a density while self-weight is on. |
| *Self-weight cannot be included. Rename the existing entity named g or G first.* | Open the element and [change its name](../model/labels.md). The names *g*, *G* and lowercase *g* followed by digits (*g1*, *g2*, …) are reserved. |
