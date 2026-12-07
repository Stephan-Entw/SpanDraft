# DEV-96 Stage 2 traceability (blocks 1 to 4)

Links each acceptance ID of `docs/COUPLED_SOLVER_VERIFICATION.md` that blocks 1
to 4 close to its tests, its independent reference and its negative control.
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
| C9 (B3-F1) | `AdjointsAndContractionEncloseTheExactValues` (RawBound <= v exactly), `RawBoundBelowTheCandidateWouldInvalidateTheBound` | exact | passed | negative control in-test: mu < 1 with v below raw misses the exact error |
| C8, C9 terms (B3-F2) | `ProofTermsEncloseTheirExactValuesIndividually`: primary residual rounding, matrix and RHS data terms, d composition, adjoint residual roundings, GS and adjoint parts of M | R2, exact | passed | - |
| A1, A2, A3, A6 (kernel) | `SolverCoupledMechanicsTests.FrozenLiteralsAreEnclosed` (tip literals, tip moment, two-segment intermediate values) | literals, R | passed | M01, M02, M12 (block 6) |
| A4-A9, plan 8.3 | `PositiveFixtureIsAcceptedAndEnclosesTheExactOracle` on all block 2 and 3 fixtures, C5-4, F5, F6, moments and constant load: every side, interior samples, reactions | R | accepted; profile in design 11.9 | M11, Mincl |
| A10 | `SolverCoupledReactionTests.ReactionsSatisfyGlobalEquilibriumInBothDirections` | exact equilibrium | passed | M20 |
| C12 (gate), C14 | `C14IsRejectedByADirectlyCheckedGateDecision`, `C14InBoxWitnessesSeparateVyByMoreThanTheGate` | R2, exact | rejected as Gate (side Mz at 0); in-box witness 2.3874 tau | - |
| D1, Mincl | `SolverCoupledFieldTests.OneSidedLimitsKeepTheJumpsOfLoadsAndSupports` and every side of the mechanics tests | R | passed | Mincl (block 6) |
| D2 | `BeamEndsReturnThePhysicalInwardLimitOnBothSides` | bits | passed | - |
| D3 | `StationKinematicsAreSharedBitwise` | bits | passed | - |
| D4 | `ReleaseLetsOnlyPsiZJumpAndTransmitsMz` | R | passed | M09, M10 |
| D5 | `SolverCoupledReactionTests.SpringReactionComparesTwoIndependentEnclosures`, `InconsistentSpringEnclosuresAreAnInternalInconsistency` | R | passed | M13a, M13b |
| D6 | `InteriorFieldsUnderLoadsEncloseTheBubbleOracle` | R (bubble) | passed | - |
| D7 | `BitAdjacentQueriesStayCertifiedAfterThePieceProof` | R, L2 | passed | - |
| D8, L2, L3, L4 | `EveryTracedNodeIsMajorizedByThePieceEnd`, `EndpointBoundsAloneDoNotMajorizeTheInterior`, `PieceGateRejectsWhereEverySideIsAccepted`, `DiscardedOverflowingOperandIsRejectedByTheMajorant`, audit design 11.9 | trace, exact | passed | M16 (piece B/(tau S) 5.2), M24, Mtrace |
| M25 | `PhysicalBoundIncludesTheOtherMomentDirection` | R | passed (without the cross term the bound misses psiY) | M25 |
| M29 | `QueriesAreValidatedFromStoredBits`, `SolverCoupledFloatingPointModeTests.CoupledKernelIsCertifiedInEveryMode` | bits, R | passed (arm64 gradual, FZ; x86-64 in CI) | M29 |
| D9, R4 | `SolverCoupledExtremaTests.CandidatesMatchTheExactRootsOfEveryPiece` (with R4 (a)-(c)), `PublishedExtremaAreReproducibleAndEnclosed`, `IntensityChangeIsTheSlopeTimesThePieceLength` | Sturm roots of R | passed | M32 (precondition asserted) |
| D10, E9 (kernel) | `ReactionsExistExactlyForBoundDirections` | - | passed | M20 |
| Invariants (section 3) | `SolverCoupledInvariantTests`: reflection, half turn, load and elastic scaling, subdivision, permutation, zero load event, decomposition, reciprocity, energy | certified pairs, exact energy | passed | M01 |
| E8c (B4-F3) | `SolverCoupledFloatingPointModeTests.CoupledKernelIsCertifiedInEveryMode` (K4, C13a, spring model B6: acceptance, oracle enclosure of every side, interior query and reaction, jump and spring law of both B6 springs formed in the scope, majorant bits) | R, gradual bits | passed (arm64 gradual, FZ; x86-64 in CI) | - |
| B4-F1 | `SolverCoupledExtremaTests.CancellationCandidatesMatchTheExactRoots` (cancelling constants, clipped cancelling ramps, cancelling slopes of different widths), `CandidateCoefficientsAreTheRoundedExactValuesOfTheCandidateData` (all extremum fixtures), `CancellingLoadsOfferTheExactShearMinimumPosition`, `PublishedExtremaAreReproducibleAndEnclosed` | Sturm roots of R, exact intensities of the reference loads | passed | in-test: `FormerRunningSumMissesTheExactShearRoot` (former data, former q0 only, former dq only) |
| B4-F2 (scalar and coupled jump, shared `BendingReactions.LoadTerm`) | `SolverCoupledFloatingPointModeTests.ReactionLoadTermIsBitIdenticalToTheFormerProductInGradualMode`, `ReactionLoadTermKeepsTheStoredBitsInEveryMode` (force and moment; both signs, signed zeros, subnormals, normal boundary; replaces and extends the former `ReactionLoadTermKeepsTheBitsOfASubnormalLoadIntegral`), `ReactionLoadTermKeepsAnIntegratedSubnormalLoad` (intensity 2^-600, width 2^-474, P1 = Epsilon in gradual mode) | gradual bits, exact Epsilon | passed (arm64 gradual, FZ; x86-64 in CI) | in-test: the former product -sign * P is a signed zero for every subnormal integral in every flushing mode |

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
