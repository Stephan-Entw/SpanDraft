# DEV-96 Block 1 migration findings

The eleven checked-in V1, V4 and V5 project fixtures retain the selected
inertia bits and vertical nodal displacement and rotation bits when compared
with the raw readers at baseline. The new reader preserves the exact V
orientation across V8 project writes and V5 setup recovery writes.

## Direct legacy hollow section normalization

`DirectHistoricalHollowSectionRetainsTheNormalizedContourInertia` uses the existing
`ProjectTestSupport.State(1)`: a directly constructed rectangular hollow
section with width 0.11 m, height 0.22 m, wall thickness 0.003 m, and selected
axis Y. The scalar constructor stores I = 1.2670352e-05 m^4
(`0x3EEA9257EB43B4BF`). Normalization constructs contour geometry, whose
installed tensor is diagonal and selects I = 1.2670352000000005e-05 m^4
(`0x3EEA9257EB43B4C2`). The rounded inner contour coordinates describe a
slightly different region than the analytical dimensions. Rational
evaluation of each representation independently confirms its inertia.
Migration verifies the selected inertia bits within the normalized contour
representation and preserves the existing
[geometry contract](../../../docs/DOMAIN.md#cross-section-geometry).
Historical project readers already construct contour geometry from wire
dimensions before giving the model to the scalar solver.

## Weak principal stiffness outside the normal range

`HistoricalStrongAxisMigratesAndSolvesWithEngineering`
constructs a valid V6 project with a one-metre fixed cantilever, rectangle
width 1 m and height 2^-100 m, modulus 2^-730 Pa, axis Z, and a tip load of
-2^-830 N. The unchanged codec and scalar solver at `651b4d2` read the same V6
bytes and return a tip deflection of -4 m. The active principal stiffness is
approximately 2^-830 / 12 N m² (1.16391791488325763e-251), and the inactive
one is approximately 2^-1030 / 12 N m² (7.24307896649479617e-312).
Before the path-specific range change, the migrated project opened and
roundtripped as V8, but global analysis returned `NumericalFailure` with
the inner message “An exact principal stiffness is outside the normal
range.” The full-principal check rejected the inactive stiffness. Under the
[revised range contract](https://github.com/Stephan-Entw/SpanDraft/blob/72ed168ef068ae86d4948e257802a4ba8e93dc8f/docs/COUPLED_SOLVER_DESIGN.md#3-dispatch-and-exact-reference),
the same V8 model solves on the scalar path with a tip deflection of -4 m
and completes the engineering assessment. The full-principal check still
applies on the coupled path.
