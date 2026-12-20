# Number format and rounding

Use **Edit → Settings…** to set the precision of numbers on screen and in the report. Calculations still use the stored values.

## Choose precision and rounding { #rounding }

<figure class="spandraft-dialog"><img src="../assets/screenshots/einstellungen.png" alt="Number formatting with a rounding slider, powers of ten and a preview."></figure>

The slider sets the number of significant digits from 1 (coarse) to 5 (fine). The default is 3. SpanDraft converts each value to the display unit before rounding.

In decimal notation the coarsest rounding is to a whole display unit, so even large numbers keep every digit before the decimal point. Trailing decimal zeros are omitted. Here are some calculated values.

| Original value | Level 2 | Level 3 | Level 5 |
|---|---:|---:|---:|
| 12.375 mm | 12 mm | 12.4 mm | 12.375 mm |
| 0.123456 mm | 0.12 mm | 0.123 mm | 0.12346 mm |
| 1,234.5 N | 1,235 N | 1,235 N | 1,234.5 N |

SpanDraft rounds the [safety factor](../results/stress-safety.md#safety-factor) down to avoid overstating it. For example, 0.9995 appears as 0.999 at level 3. Zero bending stress gives a safety factor of ∞.

## Why does an input show ≈?

An entered value or library value gets an ≈ sign when the displayed number differs from the stored value. Calculated results also round but do not carry the sign. Entering 12.375 mm at level 3 gives ≈ 12.4 mm. Activate the field to see 12.375 mm again.

Examples at level 3:

| Actual input | Display |
|---|---|
| 800 mm | 800 mm |
| 800.000004 mm | ≈ 800 mm |
| 100 mm in inches | ≈ 3.94 in |
| 25.4 mm in inches | 1 in |

In labels, ≈ replaces the equals sign where appropriate.

## Powers of ten

Enable **Powers of ten for very small and large values** to use engineering notation. After rounding to the selected precision, magnitudes below 0.001 or at least 1,000,000 use exponents that are multiples of three.

Examples at level 3:

- 1,234,567 N → 1.23 · 10⁶ N
- 0.00042 mm → 420 · 10⁻⁶ mm

With the option off, values appear in decimal notation.

[Change units and the decimal separator](units.md)

[Rounded zeros in diagrams](../results/diagrams.md#extrema) · [Why the probe combines two values](../results/probe.md#jump)
