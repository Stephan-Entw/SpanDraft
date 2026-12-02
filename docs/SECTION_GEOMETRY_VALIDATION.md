# DEV-80 section geometry validation

The starting point was `438af31ce4d25c29b6ba5b219a28372e39850a09`.
The [domain reference](DOMAIN.md#numerical-accuracy) defines the supported
boundary, numerical error budget and rejection rules.

## Method and results

The [geometry oracle](../validation/investigations/section_geometry_oracle.py)
uses direct Green integrals of the analytic line and circle boundaries. It
imports binary64 operands exactly and does not use the product's chord and
cap moment formulas. The six cases cover eccentric and near-full rings, a
very shallow cap, an irrational circle intersection, an anisotropic
polygon and an off-center multiple-hole section. Results at 160 and 220
decimal digits agreed to (10^{-28}) relative for nonzero reference
components. Known symmetry zeros were independently checked. This
precision comparison is empirical. The Core's error bounds come from the
arithmetic and series remainders described in the domain contract.

| Case | Largest relative area or positive inertia deviation | Largest centroid component deviation (m) | Product moment deviation divided by √(Iᵧ I_z) |
| --- | ---: | ---: | ---: |
| Eccentric thin ring | 5.49e-17 | 6.94e-18 | 0 |
| Almost complete inner arc | 1.66e-17 | 8.67e-51 | 1.01e-66 |
| Shallow cap | 3.58e-17 | 4.63e-25 | 1.34e-17 |
| Irrational lens | 5.46e-17 | 1.47e-39 | 0 |
| Thin rotated polygon | 5.56e-17 | 2.50e-25 | 5.70e-26 |
| Polygon with two holes | 9.14e-17 | 1.14e-18 | 2.41e-19 |

The largest quantities in the table include final SI rounding. A separate
closed-form annulus search used 350 deterministic combinations of five
size exponents (`-248, -120, 0, 120, 240`), seven radial gap exponents
(`5, 15, 25, 45, 50, 52, 53` for gaps `2^-k`), five eccentricity
vectors (`(1,0), (0,1), (3,4), (4,-3), (-3,-4)` times one eighth of
the radial gap), and the two choices of which circle is subdivided. The
maximum relative deviation across the normal area, principal moment,
centroid and positive section modulus comparisons was `2.23e-16`. All 80
subnormal comparisons matched the independently rounded output. Product
also checks the tensor, mapped centroid, both fiber sides and section
moduli under rigid transformations and reconstruction.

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

Local Product passed 4,662 tests and Numerics passed 994 tests. The
separate solver solution passed 469 tests. The
[fresh solver acceptance](../validation/results/acceptance-geometry-core.json)
records 40 cases, 33,228 passing comparisons and the six existing V14
not-applicable position comparisons. The workflow source hash was updated
only after this run. The existing golden references and previous
acceptance reports were retained.
