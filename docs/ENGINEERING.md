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
[resultant certificates](NUMERICS.md#continuous-resultant-certificates)
and the [signed bending stresses per segment](NUMERICS.md#continuous-stress-certificates).
No scalar section property is read for a geometric section. A manual segment
uses its selected directed W; its witness is a section side without contour
coordinates ([contract](NUMERICS.md#manual-section-stress)).
The assessment is complete or fails: a
refused certificate raises `BeamSolverException`, with no partial result, no
planar substitute and no changed tolerance.

The result exposes `Resultants` with typed displacement, shear force and bending
moment maxima. `ResultantDisplacement` aliases its displacement; the aggregate
and per-segment `InstalledStress` are null for planar beams. For each resultant, the actual stored-field norm at its witness must meet
either the original relative contract or the mixed contract below. Signed
critical displacement and moment remain vertical indicators; their magnitude
properties are the corresponding resultant values. For each of w, V and M,
maximize the Euclidean norm of its two components at the same x and side,
not the norm of their separately attained maxima. The certificate encloses
the exact continuous maximum; the nominal value and position describe a
reproducible near-maximizing witness, not necessarily the exact or earliest
argmax. The nominal value may lie outside the interval.

For exact tau = 1/100000000, a nonzero global resultant value v with outward
bounds L and U meets the relative contract when L > 0 and
max(|v-L|, |U-v|) <= tau L. The mixed contract additionally accepts v > 0
when both U-L and max(|v-L|, |U-v|) are at most tau max(L, S), where S is
the quantity-specific mechanical excitation scale defined in
[the numerical reference](NUMERICS.md#engineering-resultant-accuracy).
The relative search also requires its exact squared witness-gap test.
Exact zero requires U = v = 0 and an exact zero certificate. A positive nominal
value with L = 0 does not prove a positive physical maximum. The mixed guarantee
bounds absolute numerical error relative to a mechanical scale; it does not
establish that a small physical response is technically insignificant.
The stress, utilization and safety guarantees below remain independent.

For each segment, signed tension [Lt, Ut] and compression [Lc, Uc] give
Lj = max(0, Lt, -Uc) and Uj = max(0, Ut, -Lc). The witness is selected by
the greater proved lower magnitude, ties by position, Left before Right,
then tension. Its actual nominal absolute stress vj is published, along with
both signed certificates and fibres. `IsZeroStressProven` requires Uj = 0.

Let Ls = max Lj, Us = max Uj, Lu = max Lj/Rj and Uu = max Uj/Rj,
where Rj is the positive material strength. Each local error
max(|vj-Lj|, |Uj-vj|) must be at most tau min(Ls, Rj Lu), so nearly unloaded
segments are assessed against the global scales. The global maximum stress
is max vj, with earliest segment on a tie; its lower bound must be at least
(1-tau) Us. Its witness supplies `BendingStressPosition` and `BendingStressSide`.
The safety-governing segment instead maximizes the exact Uj/Rj, earliest on a
tie, and its lower utilization must be at least (1-tau) Uu. Overlap proves a
near-governing choice, not a unique physical index.

Global safety is the largest finite binary64 s <= 1/Uu, additionally requiring
s > 0 and s Lu >= 1-tau. Infinity is permitted only for proved global zero.
Local safety factors are conservative diagnostics and need not have relative
accuracy; they may saturate or be positive subnormals. An accepted nonzero
global assessment cannot contain a local finite factor rounded down to zero:
the global governing factor is positive and every exact local quotient is
at least its governing quotient. Monotone downward rounding preserves that
order. Zero stress proved by Uj = 0 alone permits infinity. An unresolved
accuracy gate fails with `IllConditionedSystem`; a nonfinite required value
can fail with `NumericalFailure`. No partial assessment is returned.
Managed E8 tests exercise these decisions across floating-point modes. Display follows the
[Desktop and PDF presentation rules](DESKTOP.md#installed-geometry).

The guarantees concern the stored numerical reference model and represented
geometry, not accuracy of the real material, manufactured shape or normative
strength verification. The global maximum-stress index and conservative
safety-governing index are independent. Both remain available in the API;
Desktop and PDF display the pair for each section rather than pairing two
unrelated global extrema. A global near-governing guarantee is not a local
relative accuracy guarantee for every segment.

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
- For a certified factor, apply downward decimal rounding to the exact
  stored Binary64 value. The planar factor keeps its historical rounding.
  Use the existing relative maximum criterion on the local stress interval
  for display classification only. The global acceptance gate is independent
  of this classification. An unproved local zero or insufficient relative
  accuracy is shown as ≤ stress and ≥ safety. A saturated or subnormal finite
  safety factor also carries ≥ even if the stress is sufficiently accurate.
  Infinity for global mechanics requires proved zero stress. Convert certified
  limits exactly to display units before rounding the stress limit upward or
  the safety limit downward; the conservative factor is never recomputed from
  displayed stress. PDF explains the limits when used; the editor has tooltips.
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
