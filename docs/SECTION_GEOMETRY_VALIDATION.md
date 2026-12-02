# DEV-80 section geometry validation

The starting point was `438af31ce4d25c29b6ba5b219a28372e39850a09`.
The [domain reference](DOMAIN.md#numerical-accuracy) defines the supported
boundary, numerical error budget and rejection rules.

## Independent geometry comparisons

The [geometry oracle](../validation/investigations/section_geometry_oracle.py)
uses direct Green integrals of the analytic line and circle boundaries. It
imports binary64 operands exactly and uses a common evaluation path for
centroids, centered tensors, principal moments and angle, both directed
fiber distances and moduli about each principal direction, and both
offered axes. Boundary support is computed from endpoints and analytic arc
extrema. The managed probe supplies the product values and the actual
rounded vertices of the free rotations.

The shallow cap at `b26ff4e` already went through `properties()`. Its
conditional expression selected the input to that function. The new
evaluation path and executable product comparison make this explicit. A
negative control substituting the raw first and second moments for that
cap fails on the first centroid component.

The reference evaluations at 160 and 220 decimal digits agreed to
`1e-28` on the corresponding quantity scales. The deviations below
include final SI rounding. The reference precision comparison is empirical.
The Core derives its error bounds from outward arithmetic and series
remainders.

| Case | Largest relative area or positive inertia deviation | Largest centroid component deviation (m) | Product moment deviation divided by √(Iᵧ I_z) | Largest relative directed distance or modulus deviation |
| --- | ---: | ---: | ---: | ---: |
| Eccentric thin ring | 5.49e-17 | 6.94e-18 | 0 | 3.69e-17 |
| Almost complete inner arc | 1.66e-17 | 8.67e-51 | 1.01e-66 | 1.39e-17 |
| Shallow cap | 3.58e-17 | 2.47e-33 | 1.34e-17 | 9.72e-17 |
| Irrational lens | 5.46e-17 | 1.47e-39 | 0 | 6.03e-17 |
| Thin rotated polygon | 5.56e-17 | 3.10e-215 | 3.72e-214 | 6.84e-17 |
| Polygon with two holes | 9.14e-17 | 1.14e-18 | 2.41e-19 | 9.97e-17 |

Residuals below the reference precision for exactly zero differences
reflect reference quadrature. The shallow-cap row replaces the previous
centroid estimate from a shortened decimal output.

The same tool reproduces the 350-case annulus search. It generates five
size exponents (`-248, -120, 0, 120, 240`), seven radial gap exponents
(`5, 15, 25, 45, 50, 52, 53` for gaps `2^-k`), five eccentricity
vectors (`(1,0), (0,1), (3,4), (4,-3), (-3,-4)` times one eighth of
the radial gap), and the two choices of which circle is subdivided. Its
reference subtracts concentric disk terms using a factored annulus area
and applies the parallel-axis theorem to the eccentric hole. For the
original comparison subset the maximum normal relative deviation was
`7.41e-17` against the high-precision reference. All 80 subnormal results
in that subset and all 184 across the expanded geometry fields matched
independent rounding to binary64. The probe also verifies the offered axes.

With the version of `mpmath` pinned in
[requirements.txt](../validation/python/requirements.txt), run from
the repository root.

```sh
dotnet build validation/investigations/section-geometry-probe --configuration Release
python3 validation/investigations/section_geometry_oracle.py \
  --probe validation/investigations/section-geometry-probe/bin/Release/net10.0/SectionGeometryProbe.dll
python3 validation/investigations/section_geometry_primitive_reference.py \
  | diff - tests/SpanDraft.Numerics.Tests/SectionGeometryPrimitiveReference.txt
```

## Arithmetic enclosures

Numerics compares the dyadic results with rational cross-products. Directed
division must bracket the exact quotient. Nonnegative square-root endpoints
are checked by exact squaring. Binary64 tests fix the expected bits at
normal and subnormal midpoints, signed zero, and overflow. Negative
controls rounded division toward a single endpoint and rounded halfway
cases away from zero. Rounding both square-root endpoints down also fails.

The embedded reference data give 95-significant-digit decimal brackets
for π, arctangent arguments around range-reduction boundaries and at
extreme exponents, and four local moments of circular caps. The independent
generator integrates normalized vertical slices of the cap and repeats
the calculation at 145 and 205 decimal digits. The runtime tests require
both reference endpoints inside the product enclosure at 128 and 256 bits.
They also limit the width and check the analytic quarter- and half-disk
branches separately.

For arctangent, integrating the finite geometric identity for
`1/(1+t²)` proves that the remainder has the sign and at most the
magnitude of the first omitted integral when `|t| ≤ 1/2`. An exact
rational test exercises this limiting argument. For the four cap series,
once the coefficient index `j ≥ 8`, each numerator's correction to its
leading exponential is at most `1/17` of that exponential. The maximum
ratio of consecutive numerator magnitudes is therefore 17. Including the
factorial and the argument gives an absolute term ratio at most
`17(π/2)²/((2j+2)(2j+3)) < 1`. The alternating tails are bounded by the
first omitted term. The cap reference checks the enclosure through the
half-disk limit. Premature truncation without its remainder fails the
enclosure test at both precisions.

## Near-isotropic transformations

For the rectangle with sides `5` and `5(1+2^-45)` m, free rotation by
45° changes the principal direction of the stored binary64 polygon by
about `-0.06324°` relative to the ideal rotation. The source offers Y/Z,
and the rotated polygon offers U/V. Its offered U positive modulus is about
`0.11019%` smaller than the ideal mapped Y positive modulus. Independent
Green integrals of the actual rounded vertices reproduce the change. The
relative modulus deviation in the mapped original direction is only
`8.16e-17`. The
relative principal moment gap is only about `5.69e-14`. In a symmetric
2×2 tensor the direction is half the angle of the vector made up of its
diagonal difference and twice its off-diagonal entry. Perturbing that
vector by an amount comparable to input roundoff can visibly move its
angle even if both eigenvalues are highly accurate.

A 1° rotation of the same rectangle still offers Y/Z. With the smaller
height increment `2^-48`, a 37° rotation also uses the prescribed
isotropy angle of zero. The offered Y modulus then reflects the greater
vertical span in the global frame. Tests cover each outcome and the fixed
binary64 vertices of the 45° example.

The transformation check compares properties in the mapped original
directions. Its modulus now uses the tensor projection in that bending
direction divided by the support normal to the same direction. Using a
principal eigenvalue for this numerator fails the new exact projection
test. The offered properties still follow the transformed geometry and
the existing axis-selection rule. Preserving the offered axis names or
moduli through free rotations would require a separate contract.

## Regressions and compatibility

| Control | Starting result | Current result |
| --- | --- | --- |
| 1-ulp wall, eccentricity `2^-55` | `y_S=0` for both outer anchors | `y_S=-0.12499999999999999 m`; tensor and both directed modulus sides agree with the factored annulus |
| Almost-full hole, angular gap about `2^-53` | `z_S≈-0.302 m` for both windings; the two subdivided representations were rejected | All four combinations retain the reference centroid and thin-ring moments |
| Three-piece full circle with phase `0.037 rad` | Contour validation and integration areas differed by one binary64 step | A shared disk contribution supplies both areas |
| Adjacent line and arc with a second root about `3.55e-15 m` from the join | The second root passed as the declared endpoint | The rational second root is distinct; both windings are rejected |

The seven original regression cases failed at the starting commit and pass
with the corrected Core. The complete-circle control was also reproduced
against a fresh build of the starting commit. The tests retain equivalent
transformations with unchanged expected values and numerical tolerances.
Transformation test helpers now pass the known radius of a rigidly mapped
arc or the corresponding scaled radius.

The original concentric semicircle test declared two joins on different
disjoint supports. It now tests rejection and retains both original radii.
The original rotated tangency test aimed to preserve a tangent join. Four
rounded rotations produce disjoint circles or roots outside the declared
join budget. Those inputs remain negative controls, while exact quarter
turns, an algebraic tangent at `(3/5,4/5)` and uniquely reconstructed
transverse joins remain positive controls. In the separate two-intersection
test, two old rounded tangent closures introduced a second line–circle
root. Both original invalid contours remain negative controls. A radially
outward closure keeps the positive circle-intersection controls at the same
angles. The exact circle clearance control with offset `(2,2^-60)`
proves a positive squared clearance `2^-120`. It now passes while the
adjacent contact and overlap cases still fail.

The decimal profile matrix covers all eight construction families.
Rectangular tubes at the limiting capsule radius now share the intended
center from the original profile dimensions. The case `0.16 × 0.24 m`
with `0.015 m` wall and `0.08 m` outside radius previously stored two
centers separated by `2^-56 m`. Ten added cases cover decimal forms and
two limiting capsules alongside the existing radius-limit and thin-wall
tests. CAD-near analytic examples use the existing endpoint investigation
and rounded rigid transforms. For two ideal tangent circle pairs tested
at six angles with binary64 rounding, four support pairs remained exactly
tangent, six became disjoint and two became transverse. The latter two
need a join location check. This tests the representation, independently
of any CAD repair or approximation workflow. A genuine tangency can fail
to survive conversion to independently rounded analytic circle data.

## Runtime cost and acceptance

Release on macOS ARM64, .NET 10.0.14. Median of five batches of 100
constructions after ten warm-up constructions per profile. Allocations are
bytes per construction on the executing thread. These are local sample
measurements rather than CI gates.

| Profile | Baseline µs | Current µs | Baseline bytes | Current bytes |
| --- | ---: | ---: | ---: | ---: |
| Rectangle | 33 | 126 | 3,128 | 59,242 |
| Rounded rectangular tube | 322 | 817 | 39,560 | 592,066 |
| Circle | 46 | 73 | 4,432 | 58,892 |
| Annulus | 92 | 103 | 8,872 | 84,204 |
| Rounded I profile | 231 | 402 | 25,840 | 544,610 |
| Limiting capsule tube | 254 | 318 | 29,368 | 491,717 |

Analytic quarter- and half-circle formulas, cached boundary moments and
exact polygon sums limit repeated work. Dyadic enclosures increase
allocations materially. The 256-bit retry is finite, so an unresolved
algebraic comparison or unsupported output range may reject a
mathematically valid boundary.

The runtime comparison above records the initial implementation in
`b26ff4e`. For the closing changes, local Product passed 4,662 tests
and Numerics passed 1,009 tests. The separate solver solution passed
469 tests. The
[fresh solver acceptance](../validation/results/acceptance-geometry-closure.json)
records 40 cases, 33,228 passing comparisons and the six existing V14
not-applicable position comparisons. The workflow source hash was
updated after that run. The existing golden references and previous
acceptance reports, including the
[initial geometry acceptance](../validation/results/acceptance-geometry-core.json),
remain available.
