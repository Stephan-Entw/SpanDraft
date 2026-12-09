# Engineering assessment and number presentation

## Elastic bending assessment

`BeamEngineeringAnalysis.Analyze(BeamSolution)` uses the model embedded in
the solution and returns an immutable assessment. A null solution raises
`ArgumentNullException`. The calculation uses the solver's signed analytic
extrema. It performs no second solve or sampling. The following rules apply
to planar beams; [installed beams](#installed-geometry) differ where stated
there.

For displacement and moment, select the signed minimum or maximum with
the greater absolute value. Retain the original value, position and side
and provide its nonnegative magnitude separately. Two magnitudes a and b
tie if they are equal or if both are finite and
`|a − b| ≤ 64 × 2⁻⁵² × max(a, b)`. Ties prefer the smaller position,
then Left before Right, then the minimum candidate. This relative
rounding comparison has no absolute SI tolerance. The side is the
one-sided limit along the beam, with no side for an interior extremum.

For each segment j, take its maximum absolute moment and use the positive
and negative section moduli of the selected bending axis:

```text
σ_j = |M|max,j / min(W⁺_j, W⁻_j)
S_j = strength_j / σ_j
```

The strength is the segment material's Re or 0.2% proof strength. The
stress is a nonnegative magnitude at the selected moment's position and
side. The governing segment has the smallest safety factor, with ties
under the same relative comparison resolved by the smaller segment
index. The reported stress, stress position and side, and safety factor
belong to that segment. The reported critical moment and displacement
are still global. Segment boundary sides follow [SOLVER.md](SOLVER.md#result-fields-and-extrema).

Zero stress yields `double.PositiveInfinity`. Finite arithmetic can also
underflow in the stress division or overflow in the safety factor. A
nonfinite stress raises `ArgumentOutOfRangeException` from the pressure
type. The assessment publishes no NaN.

The calculation reports neither signed extreme-fiber stresses nor local
stress at changes in section. Combined axial and bending stress, shear
stress, von Mises stress, notch and weld effects, deflection limits,
buckling, fatigue and code-based design checks are outside this assessment.

### Installed geometry

An installed solution is assessed from shared event pieces, with three
[resultant certificates](COUPLED_SOLVER_DESIGN.md#12-certified-maximum-of-the-resultant-displacement)
and the [signed bending stresses per segment](COUPLED_SOLVER_DESIGN.md#13-certified-combined-bending-stress).
No scalar section property is read for a geometric section. A manual segment
uses its selected directed W; its witness is a section side without contour
coordinates ([contract](AUTOMATIC_BENDING_COMPATIBILITY.md#5-continuous-certified-postprocessing)).
The assessment is complete or fails: a
refused certificate raises `BeamSolverException`, with no partial result, no
planar substitute and no changed tolerance.

The result exposes `Resultants` with typed displacement, shear force and bending
moment maxima. `ResultantDisplacement` aliases its displacement; the aggregate
and per-segment `InstalledStress` are null for planar beams. Final relative
accuracy of single values and revised stress and safety semantics remain Block 2C.
The results preserve the values, bounds, positions, sides and contour fibres
of the certificates. The guarantees are those of the numerical reference model, not
a normative strength check. A nominal value can lie outside its certificate,
and a zero value proves no zero response: with large cancelling loads a
nominal zero can come with a very wide interval. No threshold on the relative
width is applied.

With max σ in [Lt, Ut] and min σ in [Lc, Uc], the largest magnitude of a
segment lies in

```text
Alo = max(0, Lt, −Uc)
Ahi = max(0, Ut, −Lc)
```

`IsZeroStressProven` means Ahi = 0, `IsNonzeroStressProven` means Alo > 0.

- `MaximumBendingStress` of a segment is Ahi.
- `SafetyFactor` is the largest finite double not above strength / Ahi,
  computed exactly from the stored values. A larger quotient gives
  `double.MaxValue`, a smaller one than the smallest positive double gives 0.
  Only Ahi = 0 gives positive infinity.
- The governing segment has the smallest exact ratio strength / Ahi, decided
  before rounding. Only exactly equal ratios tie, and the smaller index is
  kept. It governs the conservative assessment, not necessarily the physical
  response, the largest stress or the largest moment.
- The governing witness of a segment is the extreme with the larger of Ut and
  −Lc; ties go to the smaller position, then Left before Right, then tension.
  `BendingStressPosition` and `BendingStressSide` name this witness. It does
  not claim that Ahi is attained there.
- A safety factor below 1 does not prove yielding; one of at least 1 holds for
  this elastic bending criterion only.

The members for the critical displacement and moment, also per segment,
remain the vertical component indicators (wz and My). They are neither
resultants nor the location of the combined stress.

Evidence: [stage4-block3](../validation/investigations/coupled-solver-design/stage4-block3/README.md).

## Number presentation

Display settings leave the stored and calculated SI values intact.
Convert to the display unit, round once, then format. Input quantities
are given or library-supplied values, including manual section properties.
Use `≈` for an input whose display differs from its exact converted value.
In an equation it replaces the equals sign. Exact inputs and conversions
keep the ordinary notation. Calculated quantities, including geometric
section properties, derived positions, self-weight and analysis results,
have no approximation marker.

- Use the local significant-digit setting n, from 1 to 5, default 3.
  Decimal rounding is never coarser than a whole display unit. For
  decimal exponent e the rounding increment is `10^min(0, e − n + 1)`.
  Round ties away from zero and remove trailing fractional zeros.
- With powers of ten enabled (the default), use engineering notation when
  the magnitude rounded to n significant digits is below 10⁻³ or at least
  10⁶. The exponent is a multiple of three. Round the mantissa to n
  significant digits without the whole-unit limit. Disabling powers of ten
  keeps decimal notation.
- Round the safety factor down to n significant digits. Display exact zero
  as `0` and a positive infinite safety factor as `∞`. A finite nonzero
  value remains visible. The report records the selected significant digits.
- Group integer digits in threes with U+202F and use U+2212 for the minus
  sign. Use the selected regional decimal separator independently of the
  interface language. Keep number groups and the spacing around `·` intact
  in PDF. Young's modulus, material strength and density have dedicated unit
  settings. Spring stiffness units distinguish translation and rotation.

Editing exposes the full value in the selected unit in plain decimal form
without grouping. Parsing this unchanged text round-trips the stored
Binary64 SI value, including at its range limits. Unchanged buffers keep
that value through focus changes, rebinding and confirmation. Input
accepts the regional decimal separator, E/e exponents and U+002D or
U+2212 for the number sign. Integer groups may use a consistent U+0020,
U+00A0 or U+202F separator. Malformed groups, grouping in the fractional
part or exponent, unit symbols and the displayed `· 10` form are invalid.

Use one notation per diagram axis. If a tick needs engineering notation,
the largest absolute tick determines the common power of ten. Put that
factor in the axis title and show scaled decimal ticks. Minimum and maximum
labels use the result formatter. UI counters do not use technical rounding.

Older Standard/Detailed settings preserve their units and adopt the current
rounding defaults. Clamp legacy significant digits above 5 on load.
When an older custom profile lacks material-property or spring stiffness
units, fill the missing units from the last standard profile and retain
the other units.
