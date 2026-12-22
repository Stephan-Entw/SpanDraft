# Independent solver validation

## Current acceptance

Independent acceptance exercises the public solver with the versioned
neutral SI cases and golden references under [validation/](../validation/README.md).
The validation solution is separate from the product solution. It uses the
public domain and solver APIs and does not reuse assembly or result
extraction from the kernel to generate reference values.

Exact or analytical references, applicable PyCBA and IndeterminateBeam
comparisons, physical invariants and metamorphic checks are complementary.
Use comparisons only where the reference solver represents the same
mechanics. Multi-segment and hinge cases use PyCBA and analytical references.
Some spring cases need an analytical reference because a reference solver
does not support the restraint or loses the required precision. The V14
exception is limited to six IndeterminateBeam extremum positions for
physically zero fields. The corresponding extremum-value checks remain
mandatory. The records below document the reference assumptions, the reasons
for exclusions and the reproduction evidence.

The [validation instructions](../validation/README.md) give the commands.
Run a fresh comparison through the current public entry point for
acceptance. Numerics tests of numerical boundaries and exact kernel behavior
also remain part of the quality gate. The [CI workflow](../.github/workflows/ci.yml)
pins the expected solver source hash and checks a fresh report against it.
The hash is computed by `Acceptance.SolverHash()` from the Core and Solver
sources and project files, using deterministic file order and versioned LF
checkout rules. A change to those inputs requires fresh acceptance and an
explicit baseline update. Routine runs write local output and leave reviewed
reports untouched.

[The current source report](../validation/results/acceptance-bounded-stress-coefficients.json)
matches the CI pin
`c5500d1cb765719db059df40191c2e881f046d204dc83bda8c7d8517286eeb3e`.
It passes 40 cases and 33,228 comparisons (including 5,088 external,
3,137 analytical, 228 metamorphic and 2,765 physical comparisons), with
six documented nonapplicable comparisons. The catalog primarily checks
the historical scalar mechanics; it is not an independent external
acceptance of the entire global coupled model. Consult the JSON for exact
counts, input hashes and provenance. The [solver contract](SOLVER.md) defines what the current product computes.
Validation of these cases supplies no evidence of actual component safety
or of engineering capabilities outside that contract.

## Global bending evidence

The following complementary checks cover the global product contract.
The [test policy](TESTING.md) and CI define required execution; a reference
or a passing historical investigation alone does not establish current
product acceptance.

| Contract | Evidence |
| --- | --- |
| Global mechanics, signs and releases | Frozen [analytical fixtures](COUPLED_BENDING.md#frozen-fixtures), independent rational FE oracle and closed forms; SolverCoupledMechanicsTests and SolverCoupledAcceptanceTests |
| Stability and dispatch | SolverInstalledStabilityTests, SolverInstalledDispatchTests, AutomaticBendingCompatibilityTests; exact affine rank and forced-general comparison |
| Tensor and installation | InstalledSectionTensorTests, CoupledBendingInstallationTests; exact cardinal, anisotropy and structural zero cases |
| Coefficients and verified state | SolverCoupledCoefficientTests, SolverCoupledSystemTests, SolverCoupledStateProofTests; exact rational references, residual and contraction inequalities |
| Continuous fields and reactions | SolverCoupledFieldTests, SolverCoupledReactionTests, SolverCoupledBoundedMajorantTests, SolverCoupledOutputGateTests |
| Net loads and proved zeros | SolverNetLoadTests and ZeroFieldProofTests; cancellation and exact feasibility, including negative controls |
| Resultants and stress | SolverResultantBeamTests, SolverResultantSearchTests, InstalledBendingStressBridgeTests, InstalledEngineeringTests |
| Accuracy and conservative factors | EngineeringAccuracyTests, InstalledAssessmentArithmeticTests and the engineering display regressions |
| Managed floating-point modes | SolverCoupledFloatingPointModeTests and InstalledAssessmentFloatingPointModeTests on Windows x64 and macOS ARM64 |
| Persistence and migration | ProjectFileV6Tests and current format/recovery tests; historical fixtures remain immutable |
| Desktop and PDF | Product, Desktop and Rendering modules, including report capture and pagination |
| Performance | Native interaction runner; its existing protocol-v1 references cover the decoupled path only |

The rational oracle has no dependency on production mechanics or assembly.
Its scope is described in [Coupled bending](COUPLED_BENDING.md#reference-oracle).
Exact numerical certification concerns the stored mechanical reference and
represented geometry. Reference comparisons are not proof of all possible
inputs, successful certification within finite budgets, or actual component
safety. External scalar evidence, independent global references, numerical
proof tests and product integration tests are distinct.

## Historical acceptance records

The original records, including earlier scalar solver revisions, load,
spring, multi-segment and release acceptance and the global bending
development campaigns, are preserved unchanged at the
[pre-consolidation revision](https://github.com/Stephan-Entw/SpanDraft/blob/72ed168ef068ae86d4948e257802a4ba8e93dc8f/docs/VALIDATION.md).
The versioned [reports](../validation/results/) and
[investigations](../validation/investigations/) remain in the repository.
Use the current instructions above for new acceptance, not the historical
status or commands.
