# DEV-96 Stage 2, block 6 evidence

Scratch-only verification tools and results of block 6. None of these files
is part of a product or test project; `prepare.sh` and `campaign.sh` work on
isolated source copies, never on a worktree in place. The record is
`docs/COUPLED_SOLVER_DESIGN.md`, section 11.12.

## Direct legacy before/after comparison (B2-F2)

`legacy-comparison/` holds the capture hooks (`LegacyCapture.cs`), the
corpus driver and the comparison script.

1. Create two copies: `git archive a4e9d7f` (baseline) and an rsync of the
   final worktree without `bin`, `obj` and `.git`.
2. `prepare.sh <baseline-copy> <final-copy> <this directory>/legacy-comparison`
   wraps `EulerBernoulliBeamSolver.Solve` and `SolverKernel.Solve` with the
   capture and adds the driver project under `validation/dotnet/LegacyDriver`.
3. In each copy, with `SPANDRAFT_LEGACY_CAPTURE` set to its own empty output
   directory: `./scripts/agent build`,
   `dotnet build validation/dotnet/LegacyDriver -c Release`, then
   `dotnet validation/dotnet/LegacyDriver/bin/Release/net10.0/LegacyDriver.dll 20261207 4000 4000`
   (validation cases, seeded adversarial and valid-biased random models and
   kernel inputs), `./scripts/agent test numerics` and
   `./scripts/agent test product`. The capture skips any call outside gradual
   mode (run-time probes) and every installed model.
4. Inputs that only one revision's tests produce are replayed in both
   copies, each into its own empty capture directory: kernel inputs with
   `LegacyDriver.dll replay <file listing their input dumps>`, public planar
   models with `LegacyDriver.dll replay-public` (the models rebuilt with the
   constructor calls of the final tests; a rebuild resolves a key only if
   its dump agrees in every bit).
5. `compare.py <baseline-output> <final-output> --final-only-flags ElasticPsiZ,ElasticWz,RigidPsiY,RigidPsiZ,RigidWy,RigidWz --replay-baseline <dir> --replay-final <dir> ... --json result.json`
   compares the outputs per input key; the six additive station flags exist
   only in the final revision. It exits with 0 only if both revisions cover
   the same inputs (main captures plus replays), no record carries a
   contract violation, every replay reproduces its revision's capture and
   every normalized output set is equal; otherwise it lists every finding and
   exits with 1 (2 for a malformed capture). `python3 -I test_compare.py`
   runs its 18 synthetic negative controls.

Result (Apple M5, macOS arm64; `legacy-comparison/result.json`): 14,844
inputs (9,050 kernel, 5,794 public), 14,827 of them common (9,034 kernel,
5,793 public) and 17 resolved by replay (16 kernel, 1 public), 0
differences, 0 violations; no new public member is non-null for a planar
solution. Negative controls on the real captures (B6-F1): without the
public replay, without the flag normalization, with one recorded violation
and with one baseline input removed, the comparison fails (exit code 1).
The first block 6 report counted 14,843 inputs; the earlier script checked
neither the key sets nor the violations and had left the one final-only
public input unresolved. In both
instrumented copies `SolverKernelTests.KernelSignaturesUseNoCoreTypes` fails
because the capture class itself uses Core types in the kernel namespace.
The first run found the `AssignSections` exception type difference recorded
in the design document; it is corrected. Two inputs give two outputs in both
revisions alike: a kernel failure message formats a double with the current
culture, and some tests run under a German culture.

## Mutation campaign

`mutation/campaign.sh <worktree> <run directory> [ids]` copies the worktree,
records SHA-256 manifests, applies each mutant of `mutations.py` in the copy,
runs its modules, restores the file bytewise, re-checks the whole copy and
compares the worktree manifest before and after. Runs: run 1 all mutants,
run 2 the survivors after the new tests and the added mutants, run 3 the
trace mutants after the Majorant test, run 5 the B6-F2 mutants (run 4 was
discarded unevaluated because the worktree was edited while it ran). Every
restore and both manifests matched. `mutation/aggregate.py <result.json>
<run directories in order>` writes the machine-readable final result
(`mutation/result.json`): per mutant the final run, outcome, killing tests,
test totals and history; it exits with 1 unless every restore and manifest
check passed and every survivor is a listed equivalent mutant. Killing tests are listed by class and method (counts are failed test
cases); local floating-point modes are gradual and FZ (arm64).

| Mutant | Mutation | File | Outcome | Failed cases | Killing tests |
| --- | --- | --- | --- | --- | --- |
| M01 | sign of N_yz | `CoupledCompliance.cs` | killed | 174 | `SolverCoupledCoefficientTests.NormalizedComplianceIsTheNearestRoundingOfTheExactInverse`, `SolverCoupledCoefficientTests.TransferCoefficientsAreTheNearestRoundingsOfTheExactPowers`, `SolverCoupledExtremaTests.PublishedExtremaAreReproducibleAndEnclosed` and 19 more |
| M02 | N_yz := 0 | `CoupledCompliance.cs` | killed | 185 | `SolverCoupledCoefficientTests.CouplingWithAProjectedZeroProductMomentIsStillCoupled`, `SolverCoupledCoefficientTests.NormalizedComplianceIsTheNearestRoundingOfTheExactInverse`, `SolverCoupledCoefficientTests.TransferCoefficientsAreTheNearestRoundingsOfTheExactPowers` and 31 more |
| M03 | I1 <-> I2 | `CoupledCompliance.cs` | killed | 195 | `SolverCoupledCoefficientTests.NormalizedComplianceIsTheNearestRoundingOfTheExactInverse`, `SolverCoupledCoefficientTests.TransferCoefficientsAreTheNearestRoundingsOfTheExactPowers`, `SolverCoupledExtremaTests.CandidatesMatchTheExactRootsOfEveryPiece` and 23 more |
| M04 | compliance from the inverted rounded projection | `CoupledCompliance.cs` | killed | 92 | `SolverCoupledCoefficientTests.CouplingWithAProjectedZeroProductMomentIsStillCoupled`, `SolverCoupledCoefficientTests.NormalizedComplianceIsTheNearestRoundingOfTheExactInverse`, `SolverCoupledCoefficientTests.TransferCoefficientsAreTheNearestRoundingsOfTheExactPowers` and 22 more |
| M05 | n := 1 | `CoupledCompliance.cs` | killed | 66 | `SolverCoupledCoefficientTests.NormalizedComplianceIsTheNearestRoundingOfTheExactInverse`, `SolverCoupledCoefficientTests.TransferCoefficientsAreTheNearestRoundingsOfTheExactPowers`, `SolverCoupledExtremaTests.CandidatesMatchTheExactRootsOfEveryPiece` and 13 more |
| M06 | no lateral rank | `InstalledStability.cs` | killed | 7 | `SolverBendingModeBoundaryTests.TheSameModelWithInstalledGeometryIsALateralMechanism`, `SolverInstalledDispatchTests.RejectedModelsEnterNoSolvePath`, `SolverInstalledStabilityTests.B11RigidTranslationWithRotationalSpringIsNotRadial` and 2 more |
| M07 | RigidWy := RigidW | `StationModel.cs` | killed | 11 | `SolverCoupledReactionTests.ReactionsExistExactlyForBoundDirections`, `SolverCoupledStateProofTests.AdjointsAndContractionEncloseTheExactValues`, `SolverCoupledStateProofTests.ProofTermsEncloseTheirExactValuesIndividually` and 8 more |
| M08 | release also frees psiY (Mz released) | `CoupledSystem.cs` | killed | 73 | `SolverCoupledExtremaTests.CandidateCoefficientsAreTheRoundedExactValuesOfTheCandidateData`, `SolverCoupledExtremaTests.CandidatesMatchTheExactRootsOfEveryPiece`, `SolverCoupledExtremaTests.PublishedExtremaAreReproducibleAndEnclosed` and 25 more |
| M09 | psiZ continuity at a release | `CoupledSystem.cs` | killed | 73 | `SolverCoupledExtremaTests.CandidateCoefficientsAreTheRoundedExactValuesOfTheCandidateData`, `SolverCoupledExtremaTests.CandidatesMatchTheExactRootsOfEveryPiece`, `SolverCoupledExtremaTests.PublishedExtremaAreReproducibleAndEnclosed` and 25 more |
| M10 | Mz = 0 at a release | `CoupledSystem.cs` | killed | 73 | `SolverCoupledExtremaTests.CandidateCoefficientsAreTheRoundedExactValuesOfTheCandidateData`, `SolverCoupledExtremaTests.CandidatesMatchTheExactRootsOfEveryPiece`, `SolverCoupledExtremaTests.PublishedExtremaAreReproducibleAndEnclosed` and 25 more |
| M11 | wrong section assignment of the transfer coefficients | `CoupledPreparation.cs` | killed | 83 | `SolverCoupledExtremaTests.CandidateCoefficientsAreTheRoundedExactValuesOfTheCandidateData`, `SolverCoupledExtremaTests.CandidatesMatchTheExactRootsOfEveryPiece`, `SolverCoupledExtremaTests.PublishedExtremaAreReproducibleAndEnclosed` and 22 more |
| M12 | moment jump m+ - m- = +c | `CoupledSystem.cs` | killed | 18 | `SolverCoupledExtremaTests.CandidatesMatchTheExactRootsOfEveryPiece`, `SolverCoupledExtremaTests.PublishedExtremaAreReproducibleAndEnclosed`, `SolverCoupledFieldTests.BitAdjacentQueriesStayCertifiedAfterThePieceProof` and 12 more |
| M13a | sign of the translational spring | `CoupledSystem.cs` | killed | 38 | `SolverCoupledExtremaTests.CandidateCoefficientsAreTheRoundedExactValuesOfTheCandidateData`, `SolverCoupledExtremaTests.CandidatesMatchTheExactRootsOfEveryPiece`, `SolverCoupledExtremaTests.PublishedExtremaAreReproducibleAndEnclosed` and 19 more |
| M13b | sign of the rotational spring | `CoupledSystem.cs` | killed | 38 | `SolverCoupledExtremaTests.CandidateCoefficientsAreTheRoundedExactValuesOfTheCandidateData`, `SolverCoupledExtremaTests.CandidatesMatchTheExactRootsOfEveryPiece`, `SolverCoupledExtremaTests.PublishedExtremaAreReproducibleAndEnclosed` and 20 more |
| M14a | Delta A := 0 | `CoupledSystem.cs` | killed | 46 | `SolverCoupledMechanicsTests.C14InBoxWitnessesSeparateVyByMoreThanTheGate`, `SolverCoupledStateProofTests.LargeDataBoundsFailTheContractionWithoutAResult`, `SolverCoupledStateProofTests.ProofTermsEncloseTheirExactValuesIndividually` and 3 more |
| M14b | Delta b := 0 | `CoupledSystem.cs` | killed | 35 | `SolverCoupledExtremaTests.PublishedExtremaAreReproducibleAndEnclosed`, `SolverCoupledStateProofTests.ProofTermsEncloseTheirExactValuesIndividually`, `SolverCoupledSystemTests.EquilibratedSystemEnclosesTheExactReducedReference` and 2 more |
| M14c | omit Delta A |x| + Delta b in d | `BendingStateSolver.cs` | killed | 36 | `SolverBendingOutputQualityTests.FixedVerifiedLowLevelSystemFailsOnlyTheOutputGate`, `SolverCertifiedResidualTests.ExactZeroStoredResidualStillRequiresBothMatrixAndRhsDataTerms`, `SolverCertifiedResidualTests.StageBIncludesMatrixDataRhsDataAndScaledSubnormalRhsLoss` and 7 more |
| M15 | bypass the contraction test | `BendingVerification.cs` | killed | 4 | `SolverBendingVerificationTests.FixedMatrixRhsAndBoundsProduceNotVerifiedWithoutDisturbingLu`, `SolverBendingVerificationTests.InvalidMvStopsWithoutRecordingTheCandidate`, `SolverCoupledStateProofTests.ForcedBadInverseIsNotVerifiedAndItsRawBoundWouldMissTheExactError` and 1 more |
| M16 | skip the piece gate | `CoupledQuality.cs` | killed | 1 | `SolverCoupledMechanicsTests.PieceGateRejectsWhereEverySideIsAccepted` |
| M17 | dispatch on the rounded projected product moment | `InstalledSolver.cs` | killed | 2 | `SolverCoupledFloatingPointModeTests.InstalledDispatchIsCertifiedInEveryMode`, `SolverInstalledDispatchTests.M17ZeroRoundedProjectionWithNormalDirectionIsCoupled` |
| M18 | floating-point instead of bit classification | `InstalledSection.cs` | killed | 2 | `SolverCoupledFloatingPointModeTests.DirectionClassificationReadsStoredBitsInEveryMode`, `SolverCoupledFloatingPointModeTests.InstalledDispatchIsCertifiedInEveryMode` |
| M19 | unloaded shortcut before stability and range | `InstalledSolver.cs` | killed | 5 | `SolverInstalledDispatchTests.DecoupledBeamsCompareTheFastPathTheForcedCoupledPathAndTheOracle`, `SolverInstalledDispatchTests.RejectedModelsEnterNoSolvePath` |
| M20 | y/z reactions swapped | `CoupledReactions.cs` | killed | 95 | `SolverCoupledExtremaTests.CandidateCoefficientsAreTheRoundedExactValuesOfTheCandidateData`, `SolverCoupledExtremaTests.CandidatesMatchTheExactRootsOfEveryPiece`, `SolverCoupledExtremaTests.PublishedExtremaAreReproducibleAndEnclosed` and 19 more |
| M21 | Kmin in the lower scales (production site) | `CoupledQuality.cs` | killed (run 1: killed by the piece gate fixture only) | 3 | `SolverCoupledMechanicsTests.PieceGateRejectsWhereEverySideIsAccepted`, `SolverCoupledOutputGateTests.ProductionLowerScalesUseTheStiffestSectionAndTheirOwnDirection` |
| M22 | y/z lower scales merged (production site) | `CoupledQuality.cs` | killed (run 1: survived) | 1 | `SolverCoupledOutputGateTests.ProductionLowerScalesUseTheStiffestSectionAndTheirOwnDirection` |
| M23 | round-to-nearest threshold division | `BendingQuality.cs` | killed | 2 | `SolverBendingOutputQualityTests.GateUsesDirectedSiBudgetAndExactThresholdInsteadOfRoundedTauProduct`, `SolverCoupledOutputGateTests.OutputGateRejectsTheBoundaryWitnessAfterItsLambdaInflation` |
| M24 | maximum of the endpoint discrepancies as piece bound | `CoupledFields.cs` | killed | 12 | `SolverCoupledFieldTests.BitAdjacentQueriesStayCertifiedAfterThePieceProof`, `SolverCoupledFieldTests.EndpointBoundsAloneDoNotMajorizeTheInterior`, `SolverCoupledFieldTests.EveryTracedNodeIsMajorizedByThePieceEnd` and 1 more |
| M25 | physical bound without the cross term | `CoupledQuality.cs` | killed | 1 | `SolverCoupledFieldTests.PhysicalBoundIncludesTheOtherMomentDirection` |
| M26a | gate after Solve | `BeamAnalysis.cs` | killed | 3 | `AnalysisInstalledGateTests.CoreValidInstalledBeamsAreRefusedBeforeTheSolver` |
| M26b | gate without Core validation | `BeamAnalysis.cs` | killed | 1 | `AnalysisInstalledGateTests.CoreInvalidInstalledBeamsKeepTheirStructuredDiagnostics` |
| M27 | floating-point station keys | `ExactOrder.cs` | killed | 4 | `SolverBendingRangeTests.RequiredNonzeroInputsMustBeNormalAndFinite`, `SolverCoupledFloatingPointModeTests.GradualArithmeticAndExactOrderReproduceGradualResults`, `SolverCoupledFloatingPointModeTests.StationModelStabilityAndRangeReadStoredBitsInEveryMode` and 1 more |
| M28 | spring presence by floating-point comparison | `StationModel.cs` | killed | 1 | `SolverCoupledFloatingPointModeTests.StationModelStabilityAndRangeReadStoredBitsInEveryMode` |
| M29 | floating-point field query validation | `CoupledFields.cs` | killed | 1 | `SolverCoupledFloatingPointModeTests.CoupledKernelIsCertifiedInEveryMode` |
| M30a | native load width | `BendingPreparation.cs` | killed | 1 | `SolverCoupledFloatingPointModeTests.ProtectedDistancesAreTheGradualOnesInEveryMode` |
| M30b | native transfer distance | `RoundCounted.cs` | killed | 1 | `SolverCoupledFloatingPointModeTests.ProtectedDistancesAreTheGradualOnesInEveryMode` |
| M30c | native station distance | `BendingPreparation.cs` | survived | 0 | - |
| M31 | native primary sort keys | `MechanicalInput.cs` | killed | 1 | `SolverCoupledFloatingPointModeTests.PrimitiveOrderIsTheGradualOrderInEveryMode` |
| M32 | intensity change from rounded end intensities | `CoupledResult.cs` | killed | 3 | `SolverCoupledExtremaTests.CandidateCoefficientsAreTheRoundedExactValuesOfTheCandidateData` |
| Mmap | column mapping | `CoupledSystem.cs` | killed | 350 | `SolverCoupledExtremaTests.CancellationCandidatesMatchTheExactRoots`, `SolverCoupledExtremaTests.CancellingLoadsOfferTheExactShearMinimumPosition`, `SolverCoupledExtremaTests.CandidateCoefficientsAreTheRoundedExactValuesOfTheCandidateData` and 59 more |
| Mincl | load inclusion side | `CoupledFields.cs` | killed | 22 | `SolverCoupledExtremaTests.CandidatesMatchTheExactRootsOfEveryPiece`, `SolverCoupledExtremaTests.PublishedExtremaAreReproducibleAndEnclosed`, `SolverCoupledFieldTests.EveryTracedNodeIsMajorizedByThePieceEnd` and 6 more |
| Mtrace | discarded subtrees not recorded in the trace (plan definition) | `Bounded.cs` | killed | 2 | `SolverCoupledFieldTests.DiscardedOverflowingOperandIsRejectedByTheMajorant`, `SolverCoupledFieldTests.MajorantRejectsAnOverflowThatOnlyADiscardedSubtreeHolds` |
| MtraceCheck | trace recorded but not checked in Majorant | `CoupledFields.cs` | killed (run 1: survived) | 1 | `SolverCoupledFieldTests.MajorantRejectsAnOverflowThatOnlyADiscardedSubtreeHolds` |
| MR2 | fast-path lateral section extremum at the stored -0 start (review R2) | `InstalledSolver.cs` | killed | 1 | `SolverInstalledDispatchTests.DecoupledBeamsCompareTheFastPathTheForcedCoupledPathAndTheOracle` |
| MB4F2 | native sign product in the reaction load term | `BendingReactions.cs` | killed | 2 | `SolverCoupledFloatingPointModeTests.ReactionLoadTermKeepsAnIntegratedSubnormalLoad`, `SolverCoupledFloatingPointModeTests.ReactionLoadTermKeepsTheStoredBitsInEveryMode` |
| MB5F1 | shared range check only on the coupled path | `InstalledSolver.cs` | killed | 11 | `SolverCoupledFloatingPointModeTests.InstalledDispatchIsCertifiedInEveryMode`, `SolverInstalledDispatchTests.DecoupledBeamsCompareTheFastPathTheForcedCoupledPathAndTheOracle`, `SolverInstalledDispatchTests.DecoupledN2IsRejectedByTheSharedRangeCheckBeforeTheFastPath` and 1 more |
| MB5F2 | dispatch ignores the classification | `InstalledSolver.cs` | killed | 20 | `SolverCoupledFloatingPointModeTests.InstalledDispatchIsCertifiedInEveryMode`, `SolverCoupledFloatingPointModeTests.InstalledDispatchSolvesCoupledBeamsInEveryMode`, `SolverInstalledApiTests.AxialFieldsAreExactZerosAndAxialReactionsFollowTheRestraints` and 7 more |
| MB6F2a | unloaded decoupled beams routed to the coupled kernel (B6-F2) | `InstalledSolver.cs` | killed | 2 | `SolverInstalledDispatchTests.DecoupledBeamsCompareTheFastPathTheForcedCoupledPathAndTheOracle`, `SolverInstalledDispatchTests.FastPathAndCoupledPathHaveDifferentNumericalRanges` |
| MB6F2b | unloaded plans solved by the scalar kernel on either path (B6-F2) | `InstalledSolver.cs` | killed | 2 | `SolverInstalledDispatchTests.DecoupledBeamsCompareTheFastPathTheForcedCoupledPathAndTheOracle`, `SolverInstalledDispatchTests.FastPathAndCoupledPathHaveDifferentNumericalRanges` |

M30c is an equivalent mutant (proof in design section 11.5): for every input
of `BendingPreparation.Create` with a built station model and in every
floating-point mode, the native and the gradual station difference give the
same decision at the same station pair, so no test can kill it. Plan section 8.4 names M14c, M15, M21-M24 and
Mtrace with isolated or in-test witnesses; the campaign above mutates the
production sites.
