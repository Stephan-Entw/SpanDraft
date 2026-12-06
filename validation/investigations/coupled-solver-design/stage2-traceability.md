# DEV-96 Stage 2 traceability (blocks 1 to 3)

Links each acceptance ID of `docs/COUPLED_SOLVER_VERIFICATION.md` that blocks 1
to 3 close to its tests, its independent reference and its negative control.
Test classes are in `tests/SpanDraft.Numerics.Tests`; `R` is the Hermite oracle,
`R2` the exact reduced transfer reference, `exact` an independent exact rational
or bit computation in the test. The mutation campaign (block 6) runs the listed
controls; "in-test" marks a control that the test itself executes.

| ID | Tests | Reference | Status | Negative control |
| --- | --- | --- | --- | --- |
| C1, C2, C3 | `SolverCoupledCoefficientTests.NormalizedComplianceIsTheNearestRoundingOfTheExactInverse`, `TransferCoefficientsAreTheNearestRoundingsOfTheExactPowers` | exact inversion of the unrounded tensor | passed | M02, M03, M05 |
| C4 | `SolverCoupledCoefficientTests.IndefiniteProjectionFixtureIsTheStageOneReferenceCase` | exact determinant -2^-160 | passed | M04 |
| C5 | `SolverCoupledCoefficientTests.ClassificationReadsStoredDirectionBits`, `CouplingWithAProjectedZeroProductMomentIsStillCoupled`, `SolverCoupledFloatingPointModeTests.DirectionClassificationReadsStoredBitsInEveryMode` | bits | passed (arm64 gradual, FZ; x86-64 in CI) | M17, M18 (in-test native comparison) |
| C6 | `SolverCoupledCoefficientTests.CoefficientRangeIsDecidedOnTheExactValueAndAfterRounding`, `ExactZeroNumeratorsAreStructuralZerosWithoutDataError`, `SectionRangeChecksExactAndNormalizedPrincipalStiffnesses` | exact | passed | M01-M05 |
| C7 | `SolverCoupledSystemTests.MatrixAndRhsEncloseTheExactReducedReference`, `EquilibratedSystemEnclosesTheExactReducedReference`, `ZeroDataBoundsWouldMissTheExactSystem` | R2 | passed | M14a, M14b (preconditions asserted) |
| C11 | `SolverCoupledOutputGateTests.ThresholdRejectsTheExactBoundaryAndAcceptsItsPredecessor`, `OutputGateRejectsTheBoundaryWitnessAfterItsLambdaInflation` | exact | passed | M23 |
| L1 (a-d) | `SolverCoupledBoundedMajorantTests` | exact | passed | M24 |
| L1 (e) | `SolverCoupledFloatingPointModeTests.DirectedBoundsAreModeIndependent`, `CancelledSumStaysEnclosedWhenTheModeFlushesItsSubnormalOperand` | gradual bits | passed (arm64; x86-64 in CI) | - |
| L4 | `SolverCoupledOutputGateTests.UpwardScalingIsNotMonotoneAtTheNormalBoundary`, `UpwardScalingStaysWithinItsMonotoneEnvelope`, `BothLambdaSumsRoundToTheSameUpperBound`, `GateBudgetMajorizesTheReportedSiBoundOfEverySmallerBound` | exact | passed | - |
| M21, M22 | `SolverCoupledOutputGateTests.LowerRotationScaleUsesTheStiffestSection`, `EachDirectionIsGatedAgainstItsOwnScale` | exact | passed | M21, M22 |
| Oracle | `SolverReference.CoupledBendingOracleExtensionTests` | closed forms, statics, energy, reciprocity | passed | - |
| A6 (system) | `SolverCoupledSystemTests.ExactReferenceReproducesTheFrozenTwoSegmentLiterals`, `ExactReferenceSystemReproducesTheHermiteOracle` | literals, R, R2 | passed | M11 (block 6) |
| A7, A8, A9 (system) | `SolverCoupledSystemTests` theories on the A7, A8, A9 and A5 fixtures | R, R2 | passed | M11, Mincl (block 4) |
| B1 | `SolverInstalledStabilityTests.B1PinnedWithZSpringIsPlanarStableButInstalledUnstable` | exact rank | passed | M06 |
| B2 | `B2PinnedWithPsiZSpringIsALateralMechanismAlsoWithoutLoads` | exact rank | passed | M06 |
| B3, B4 | `B3TwoDistinctRadialRestraintsStabilizeEveryOrientationAndRatio`, `B4OnlyRollersLeaveTheAxialMechanism` | exact rank | passed | - |
| B5 | `B5FreeInteriorReleaseIsAVerticalMechanismOnly` | exact rank | passed | M08 |
| B6 | `B6ZSpringBeyondTheReleaseBindsTheRemainingVerticalMode`, system fixture "B6" | exact rank, R, R2 | passed | M13a (block 4) |
| B7 | `B7ExactRankEqualsTheEnergyNullityOfTheOracle` (160 random topologies) | R energy nullity | passed | M06-M08 |
| B8 | `B8BitAdjacentSupportsAreDistinctStationsAndNeverAMechanism` | bits | passed | M27 |
| B9 | `B9MechanismTakesPrecedenceOverOutOfRangeStiffnessAndLoads` | - | passed | - |
| B10 | `B10StabilityIsNeverBypassedAndOnlyExactZeroPrimitivesAreUnloaded` | - | passed | M19 (block 5) |
| B11 | `B11RigidTranslationWithRotationalSpringIsNotRadial`, `SolverCoupledSystemTests.RigidTranslationSpringKeepsTheLateralDisplacementFree` | exact rank, R2 | passed | M07 |
| B12 | `B12ReleaseAtACoincidentForceSupportAndSectionBoundaryIsStable`, `SolverCoupledSystemTests.ReleaseFreesOnlyPsiZ`, release fixtures of `ExactReferenceSystemReproducesTheHermiteOracle` | R, R2 | passed | M08, M09 |
| B (Core rules) | `IllegalCoincidencesKeepTheirInvalidModelPrecedence`, `CoincidentRigidRestraintsUniteAndAxialPresenceIsSeparate` | - | passed | - |
| Mapping | `SolverCoupledSystemTests.DimensionAndMappingFollowTheTopology`, `DimensionIsIndependentOfTheLoadEvents` | n = 8N - 4 - r - h, row counts | passed | Mmap |
| RHS (plan 5.5) | `LateralKinematicRowsCarryTheCrossComplianceAndLateralEquilibriumRowsAreExactZeros`, `DecoupledSectionsKeepStructuralZerosExact` | R2 | passed | M02 |
| R1 | `SolverInstalledStationModelTests.PrimitiveOrderIsTheLegacyPermutationInGradualMode`, `SolverCoupledFloatingPointModeTests.PrimitiveOrderIsTheGradualOrderInEveryMode` | former keys | passed (arm64; x86-64 in CI) | M31 (in-test native keys) |
| Section 4.4 | `SolverInstalledStationModelTests.RadialSupportsAtZeroAndEpsilonAreTwoStablyRestrainedStations`, `PositiveSubnormalSpringIsPresentAndStable`, `ExactOrderedLoadsAssignSubnormalPositionsToTheirOwnStations`, `SolverCoupledFloatingPointModeTests.StationModelStabilityAndRangeReadStoredBitsInEveryMode` | bits | passed (arm64; x86-64 in CI) | M27, M28 |
| R3 | `SolverInstalledStationModelTests.SubnormalLoadWidthIsNormalizedFromItsExactDifference`, `StationDistanceIsDecidedFromTheGradualDifference`, `TransferDistanceFromASubnormalOriginIsTheGradualDifference`, `SolverCoupledFloatingPointModeTests.ProtectedDistancesAreTheGradualOnesInEveryMode` (including the station distance rejection of lambda and nextUp(lambda) in every mode) | exact | passed (arm64; x86-64 in CI) | M30a (in-test native width); M30b, M30c killable at unit level only: equivalent on solver inputs (design 11.5) |
| E8a, E8b | `SolverCoupledFloatingPointModeTests` | gradual bits | passed on arm64 gradual and FZ; x86-64 pending in CI | - |
| C8 | `SolverCoupledStateProofTests.StateProofEnclosesTheExactReducedSolution` (all block 2 fixtures, C13a/b, K4, K8) | R2, exact equilibrated | passed | M14c (synthetic witness in `ResidualDataTermCoversWhatTheRoundingTermsMiss`; the rho = 10^6 fixture does not kill it, design 11.8) |
| C9 | `SolverCoupledStateProofTests.AdjointsAndContractionEncloseTheExactValues` | R2, exact | passed | M15 (`ForcedBadInverseIsNotVerifiedAndItsRawBoundWouldMissTheExactError`) |
| C10 | `SolverCoupledStateProofTests.StateProofEnclosesTheExactReducedSolution`, `UnloadedBeamHasTheExactZeroState` | R2 | passed | M14a-c, M15 |
| C12 (state) | `ZeroPivotKeepsItsCauseWithoutAResult`, `LargeDataBoundsFailTheContractionWithoutAResult`, `GenericUnscalingRejectsAnOverflowingStateOrBound` | - | passed | - |
| C13a/b, K4, K8 (state) | `StateProofEnclosesTheExactReducedSolution` | R2 | proved: mu <= 2.5e-14, relative state bound <= 1.9e-9 | - |
| C14 (state) | `C14EitherFailsTheContractionOrEnclosesTheExactState` | R2, R (resultants [0, -1/12, 0, 1/2]) | contraction proved (mu 3.0e-7), state enclosed; IllConditionedSystem due in block 4 | - |
| D8 weights | `WeightsUseTheLeastPrincipalStiffnessPerDirection` | exact | passed | - |

## Block 6 acceptance criterion: direct legacy before/after comparison (B2-F2)

The legacy suites show the bit-identity of the shared-code changes only
through their own assertions. Block 6 therefore adds a direct comparison:
the planar solver of the baseline revision a4e9d7f and of the final Stage 2
revision are run in gradual mode on one fixed corpus, and every output is
compared bit for bit. The corpus contains the validation cases, the planar
fixtures of the Numerics and Product solver tests and seeded random planar
models with adversarial positions (both zeros, subnormal and bit-adjacent
coordinates, coincident primitives) and failing models. Compared are the
complete `BeamSolution` (every station, section and extremum value and
bound, as bits), the failure kind and message of every rejected model and
the sorted primitive lists of `MechanicalInput`. Acceptance requires identical output; a difference is
a finding, not a tolerance. The harness, corpus and result are reported in
the block 6 report.
