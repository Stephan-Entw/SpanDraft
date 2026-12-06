using System.Numerics;
using SpanDraft.Solver.Kernel;
using SpanDraft.Tests.SolverReference;
using Xunit;
using static SpanDraft.Tests.SolverReference.ExactRational;

namespace SpanDraft.Tests;

/// <summary>
/// The reduced coupled system (DEV-96 block 2): dimension n = 8N - 4 - r - h, the row/column bijection, every matrix and
/// RHS entry enclosing the exact normalized value of the independent reduced reference R2 before and after equilibration
/// (C7), and the exact solve of R2 reproducing the Hermite oracle (A6-A9 and B12 on system level).
/// </summary>
public sealed class SolverCoupledSystemTests
{
    // Rectangle J0 = 6 diag(2/3, 1/6): I1 = 4 about z, I2 = 1. Principal axis 1 of +alpha (cos 4/5, sin 3/5) is
    // R(alpha) (0, 1) = (-3, 4) / 5, of -alpha (3, 4) / 5; the unnormalized directions are exact.
    internal static InstalledSection Alpha(double start, double end) => new(start, end, 1, 4, 1, -3, 4);
    internal static InstalledSection MinusAlpha(double start, double end) => new(start, end, 1, 4, 1, 3, 4);
    internal static InstalledSection Oblique(double start, double end, double ratio = 100) =>
        new(start, end, 1, ratio, 1, 0.6, 0.8);

    public static TheoryData<string> Cases => new(Fixtures.Keys);

    internal static readonly Dictionary<string, Func<InstalledTestCase>> Fixtures = new()
    {
        ["A6 +alpha/-alpha half spans"] = () => new InstalledTestCase(1, Alpha(0, 0.5), MinusAlpha(0.5, 1))
            .Fixed(0).Force(1, -1),
        ["A7 E and principal moments per section"] = () => new InstalledTestCase(1,
                new InstalledSection(0, 0.5, 2, 4, 1, 0.6, 0.8), new InstalledSection(0.5, 1, 1, 8, 3, 1, 0))
            .Fixed(0).Roller(1).Line(0, 1, -1),
        ["A8 point loads at support, boundary and end"] = () => new InstalledTestCase(1, Alpha(0, 0.5), MinusAlpha(0.5, 1))
            .Fixed(0).Roller(0.75).Force(0, 3).Force(0.25, -1).Force(0.5, -2).Force(0.75, 5).Force(1, -1)
            .Moment(0.25, 0.5).Moment(1, -0.25),
        ["A9 overlapping, coincident and cancelling loads with self-weight"] = () => InstalledTestCase
            .Uniform(1, 1, 100, 1, 0.6, 0.8).Pinned(0).Roller(1).Line(0, 1, -1).Line(0.25, 0.75, 2, -2)
            .Line(0.25, 0.75, -2, 2).Force(0.5, 1).Force(0.5, -1).Force(0.5, -2),
        ["B12 release with force, support and section boundary"] = () => new InstalledTestCase(1, Alpha(0, 0.5),
                MinusAlpha(0.5, 1)).Fixed(0).Release(0.5).Force(0.5, -1).Roller(1),
        ["B12 release at a pinned support under a line load"] = () => InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8)
            .Fixed(0).Pinned(0.5).Release(0.5).Roller(1).Line(0, 1, -1),
        ["F1 fixed, release, roller under a line load"] = () => InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8)
            .Fixed(0).Release(0.4).Roller(1).Line(0, 1, -1),
        ["F2 z spring at midspan"] = () => InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8)
            .Pinned(0).Roller(1).Spring(0.5, 50).Force(0.5, -1),
        ["F3 rigid translation with rotational spring"] = () => InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8)
            .Fixed(0).Spring(1, 0, 5, rigidTranslation: true).Line(0, 1, -1),
        ["F4 mixed coupled and decoupled sections"] = () => new InstalledTestCase(1, Oblique(0, 0.5), new InstalledSection(
                0.5, 1, 1, 100, 1, 1, 0)).Fixed(0).Fixed(1).Line(0, 1, -1),
        ["B6 fixed, release and both z springs"] = () => InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8)
            .Fixed(0).Release(0.5).Spring(1, 7, 3).Force(0.75, -1).Moment(0.25, 1),
        ["A5 linear load with sign change, clipped at a support"] = () => InstalledTestCase.Uniform(1, 1, 4, 1, -3, 4)
            .Pinned(0).Roller(0.5).Roller(1).Line(0.25, 1, 2, -3),
        ["Scaled beam with exponents away from zero"] = () => new InstalledTestCase(8,
                new InstalledSection(0, 3, 2e11, 3e-4, 1e-5, 0.6, 0.8), new InstalledSection(3, 8, 2e11, 5e-4, 2e-5, -1, 2))
            .Fixed(0).Roller(8).Pinned(3).Line(0, 8, -2500, 1000).Force(5, -12000).Moment(6, 3000)
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void DimensionAndMappingFollowTheTopology(string name)
    {
        InstalledTestCase test = Fixtures[name]();
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        int stations = system.Stations.Length;
        int rigid = system.Stations.Sum(s => (s.RigidWy ? 1 : 0) + (s.RigidWz ? 1 : 0) + (s.RigidPsiY ? 1 : 0) + (s.RigidPsiZ ? 1 : 0));
        int releases = system.Stations.Count(s => s.Release);
        Assert.Equal(8 * stations - 4 - rigid - releases, system.Dimension);
        // Rows counted independently: 4 (N - 1) - h continuity rows and 4 N - r jump rows.
        Assert.Equal(4 * (stations - 1) - releases, system.Equations.Count(e => e.Quantity is BendingComponent.W or BendingComponent.Theta));
        Assert.Equal(4 * stations - rigid, system.Equations.Count(e => e.Quantity is BendingComponent.M or BendingComponent.V));
        Assert.Equal(system.Dimension, system.Equations.Distinct().Count());
        // Mmap: the reduced columns are a bijection onto the free components.
        Assert.Equal(system.Dimension, system.FreeComponents.Length);
        for (int column = 0; column < system.Dimension; column++)
        {
            FreeCoupledComponent free = system.FreeComponents[column];
            Assert.Equal(column, system.ReducedColumns[CoupledSystem.Components * free.StationIndex + (int)free.Component]);
            Assert.False(CoupledSystem.IsPrescribed(system.Stations, free.StationIndex, free.Component));
        }
        Assert.Equal(system.Dimension, system.ReducedColumns.Count(c => c >= 0));
        Assert.All(Enumerable.Range(0, system.ReducedColumns.Length).Where(f => system.ReducedColumns[f] < 0),
            f => Assert.True(CoupledSystem.IsPrescribed(system.Stations, f / 8, (CoupledComponent)(f % 8))));
    }

    [Fact]
    public void DimensionIsIndependentOfTheLoadEvents()
    {
        CoupledSystem bare = CoupledSetup.Build(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Release(0.4)
            .Roller(1).Force(0.7, -1).Snapshot());
        CoupledSystem loaded = CoupledSetup.Build(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Release(0.4)
            .Roller(1).Force(0.7, -1).Force(0.2, 3).Moment(0.9, 1).Line(0.1, 0.3, -1).Line(0.5, 1, 2, -1).Snapshot());
        Assert.Equal(bare.Dimension, loaded.Dimension);
        Assert.Equal(bare.Equations, loaded.Equations);
        Assert.Equal(bare.FreeComponents, loaded.FreeComponents);
        Assert.True(loaded.EventStations.Length > bare.EventStations.Length);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void StructureAndNormalizationMatchTheExactReference(string name)
    {
        InstalledTestCase test = Fixtures[name]();
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        var reference = CoupledReducedTransferReference.Create(test.Reference());
        Assert.Equal(reference.Stations.Length, system.Stations.Length);
        for (int i = 0; i < system.Stations.Length; i++)
            Assert.True(Same(reference.Stations[i], SolverExactNumber.From(system.Stations[i].Position)), $"station {i}");
        Assert.Equal(reference.Unknowns, system.FreeComponents.Select(f => (f.StationIndex, (int)f.Component)));
        Assert.Equal(reference.Equations, system.Equations.Select(e => (e.StationIndex, e.Direction, (int)e.Quantity)));

        // l = floor(log2 L) and k = floor(log2 Kmax) exactly; the legacy state exponents with k in place of e_EI.
        InstalledScaling scaling = system.Preparation.Scaling;
        Assert.Equal(FloorLog2(SolverExactNumber.From(test.Length)), scaling.EL);
        Assert.Equal(test.Sections.SelectMany(s => new[] { s.I1, s.I2 }.Select(i => (s.E, I: i)))
            .Max(p => FloorLog2(SolverExactNumber.From(p.E) * SolverExactNumber.From(p.I))), scaling.EK);
        int l = scaling.EL, k = scaling.EK, f = scaling.EF;
        Assert.Equal(new[] { l + f, f, k - l + f, k - 2 * l + f }, scaling.StateExponents);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void MatrixAndRhsEncloseTheExactReducedReference(string name)
    {
        // C7: |A* - A| <= DeltaA and |b* - b| <= Deltab entrywise, with exact zeros stored as exact zeros. The preconditions
        // of M14a and M14b are asserted: some stored entry and some RHS differ from the exact value, so a zero data bound
        // (all counts 0, Deltab = 0) fails.
        InstalledTestCase test = Fixtures[name]();
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        var reference = CoupledReducedTransferReference.Create(test.Reference());
        IReadOnlyList<int> exponents = system.Preparation.Scaling.StateExponents;
        int n = system.Dimension;
        bool inexactEntry = false, inexactRhs = false;
        for (int r = 0; r < n; r++)
        {
            var equation = reference.Equations[r];
            for (int c = 0; c < n; c++)
            {
                SolverExactNumber exact = reference.NormalizedCoefficient(equation, reference.Unknowns[c], exponents);
                double stored = system.A[r * n + c];
                long count = system.K[r * n + c];
                if (IsZero(exact))
                {
                    Assert.True(Binary64.IsZero(stored) && count == 0, $"{name}: entry ({r}, {c}) must be an exact zero.");
                    continue;
                }
                Assert.True(Binary64.IsNormal(stored), $"{name}: entry ({r}, {c}) must stay normal.");
                SolverExactNumber error = (exact - SolverExactNumber.From(stored)).Abs();
                inexactEntry |= !IsZero(error);
                Assert.True(error.CompareTo(SolverExactNumber.From(RoundCounted.ComputedBound(count, stored))) <= 0,
                    $"{name}: entry ({r}, {c}) = {stored:R} with count {count} misses {Format(exact)}.");
            }
            SolverExactNumber exactRhs = reference.NormalizedRhs(equation, exponents);
            SolverExactNumber rhsError = (exactRhs - SolverExactNumber.From(system.B[r])).Abs();
            inexactRhs |= !IsZero(rhsError);
            Assert.True(rhsError.CompareTo(SolverExactNumber.From(system.BB[r])) <= 0,
                $"{name}: RHS {r} = {system.B[r]:R} ± {system.BB[r]:R} misses {Format(exactRhs)}.");
        }
        TestContext.Current.TestOutputHelper?.WriteLine($"{name}: inexact entries {inexactEntry}, inexact RHS {inexactRhs}");
    }

    [Fact]
    public void ZeroDataBoundsWouldMissTheExactSystem()
    {
        // Preconditions of M14a and M14b: the stored C1_yz of d = (0.6, 0.8) and the stored H_zz P4 of q = -1 differ from
        // their exact values, so a zero count (DeltaA = 0) or a zero RHS bound (Deltab = 0) cannot enclose them.
        InstalledTestCase test = InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Roller(1).Line(0, 1, -1);
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        var reference = CoupledReducedTransferReference.Create(test.Reference());
        IReadOnlyList<int> exponents = system.Preparation.Scaling.StateExponents;
        int n = system.Dimension;
        int psiY = system.Equations.IndexOf(new CoupledEquation(1, 0, BendingComponent.Theta));
        int my = system.ReducedColumns[(int)CoupledComponent.My];
        SolverExactNumber exact = reference.NormalizedCoefficient(reference.Equations[psiY], reference.Unknowns[my], exponents);
        Assert.False(Same(exact, SolverExactNumber.From(system.A[psiY * n + my])), "C1_yz is not exactly representable");
        Assert.Equal(1, system.K[psiY * n + my]);
        int wz = system.Equations.IndexOf(new CoupledEquation(1, 1, BendingComponent.W));
        Assert.False(Same(reference.NormalizedRhs(reference.Equations[wz], exponents), SolverExactNumber.From(system.B[wz])),
            "H_zz P4 is not exactly representable");
        Assert.True(system.BB[wz] > 0);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void EquilibratedSystemEnclosesTheExactReducedReference(string name)
    {
        // C7 after Ruiz equilibration: the exact system scaled by 2^(rs_i + cs_j) and 2^rs_i lies in S ± DS and SB ± DSB.
        InstalledTestCase test = Fixtures[name]();
        CoupledSystem system = CoupledSetup.Build(test.Snapshot());
        var reference = CoupledReducedTransferReference.Create(test.Reference());
        IReadOnlyList<int> exponents = system.Preparation.Scaling.StateExponents;
        int n = system.Dimension;
        EquilibratedSystem scaled = EquilibratedSystem.Create(n, system.A, system.K, system.B, system.BB);
        for (int r = 0; r < n; r++)
        {
            for (int c = 0; c < n; c++)
            {
                SolverExactNumber exact = reference.NormalizedCoefficient(reference.Equations[r], reference.Unknowns[c], exponents)
                    * SolverExactNumber.PowerOfTwo(scaled.RS[r] + scaled.CS[c]);
                SolverExactNumber error = (exact - SolverExactNumber.From(scaled.S[r * n + c])).Abs();
                Assert.True(error.CompareTo(SolverExactNumber.From(scaled.DS[r * n + c])) <= 0,
                    $"{name}: equilibrated entry ({r}, {c}).");
            }
            SolverExactNumber rhs = reference.NormalizedRhs(reference.Equations[r], exponents) *
                SolverExactNumber.PowerOfTwo(scaled.RS[r]);
            Assert.True((rhs - SolverExactNumber.From(scaled.SB[r])).Abs().CompareTo(SolverExactNumber.From(scaled.DSB[r])) <= 0,
                $"{name}: equilibrated RHS {r}.");
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ExactReferenceSystemReproducesTheHermiteOracle(string name)
    {
        // The exact reduced transfer system and the Hermite oracle are independent mechanics: their right-side station
        // states agree exactly in all eight components, including My = 0 on both sides of a release and the psi_z jump.
        InstalledTestCase test = Fixtures[name]();
        CoupledReferenceModel model = test.Reference();
        var reference = CoupledReducedTransferReference.Create(model);
        SolverExactNumber[,] states = reference.Solve();
        CoupledBendingReferenceOracle oracle = model.Oracle();
        CoupledOracleSolution solution = oracle.Solve();
        for (int i = 0; i < reference.Stations.Length; i++)
        {
            SolverExactNumber x = reference.Stations[i];
            int node = oracle.NodeAt(x);
            Expect(solution.W(node).Y, 0, "wy");
            Expect(solution.W(node).Z, 1, "wz");
            Expect(solution.Psi(node).Y, 2, "psiY");
            Expect(oracle.IsReleased(node) ? solution.RightPsiZ(node) : solution.Psi(node).Z, 3, "psiZ");
            if (i == reference.Stations.Length - 1)
                continue;
            CoupledField right = solution.FieldAt(x);
            Expect(right.M.Y, 4, "Mz");
            Expect(right.M.Z, 5, "My");
            Expect(right.V.Y, 6, "Vy");
            Expect(right.V.Z, 7, "Vz");
            if (reference.Release[i])
            {
                CoupledField left = solution.FieldAt(x, leftLimit: true);
                Assert.True(IsZero(left.M.Z), $"{name}: My left of the release at {Format(x)}.");
                Assert.True(IsZero(right.M.Z), $"{name}: My right of the release at {Format(x)}.");
                Assert.True(Same(left.M.Y, right.M.Y), $"{name}: Mz is continuous across the release.");
            }

            void Expect(SolverExactNumber expected, int component, string what) =>
                Assert.True(Same(expected, states[i, component]),
                    $"{name}: {what} at {Format(x)}: reference {Format(states[i, component])}, oracle {Format(expected)}.");
        }
        // A subdivided oracle mesh changes nothing at the stations.
        CoupledOracleSolution fine = model.Oracle(subdivisions: 2).Solve();
        for (int i = 0; i < reference.Stations.Length; i++)
            Assert.True(fine.W(reference.Stations[i]).SameAs(CoupledVector.Of(states[i, 0], states[i, 1])), $"{name}: subdivision");
    }

    [Fact]
    public void ExactReferenceReproducesTheFrozenTwoSegmentLiterals()
    {
        // A6 literals of docs/COUPLED_BENDING.md with J = 6 J0, so every displacement and slope is the literal / 6.
        InstalledTestCase test = Fixtures["A6 +alpha/-alpha half spans"]();
        var reference = CoupledReducedTransferReference.Create(test.Reference());
        SolverExactNumber[,] states = reference.Solve();
        SolverExactNumber sixth = R(1, 6);
        Check(1, CoupledBendingFixtures.TwoSegmentMidW, CoupledBendingFixtures.TwoSegmentMidPsi);
        Check(2, CoupledBendingFixtures.TwoSegmentTipW, CoupledBendingFixtures.TwoSegmentTipPsi);

        void Check(int station, CoupledVector w, CoupledVector psi)
        {
            CoupledBendingFixtures.Same(sixth * w, CoupledVector.Of(states[station, 0], states[station, 1]), $"w at station {station}");
            CoupledBendingFixtures.Same(sixth * psi, CoupledVector.Of(states[station, 2], states[station, 3]), $"psi at station {station}");
        }
    }

    [Fact]
    public void LateralKinematicRowsCarryTheCrossComplianceAndLateralEquilibriumRowsAreExactZeros()
    {
        // Section 5.5: only m_y and v_y have an exact zero RHS; w_y and psi_y carry H_yz P4 and H_yz P3.
        CoupledSystem system = CoupledSetup.Build(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0)
            .Roller(1).Line(0, 1, -1).Snapshot());
        for (int r = 0; r < system.Dimension; r++)
        {
            CoupledEquation equation = system.Equations[r];
            if (equation.Direction == 0 && equation.Quantity is BendingComponent.M or BendingComponent.V)
                Assert.True(Binary64.IsZero(system.B[r]) && Binary64.IsZero(system.BB[r]), $"lateral equilibrium row {r}");
            if (equation.Direction == 0 && equation.Quantity is BendingComponent.W or BendingComponent.Theta)
                Assert.False(Binary64.IsZero(system.B[r]), $"lateral kinematic row {r} must carry H_yz P");
        }
    }

    [Fact]
    public void DecoupledSectionsKeepStructuralZerosExact()
    {
        // d = (1, 0): H_yz is a structural zero, so every cross coefficient and every lateral RHS is an exact zero.
        CoupledSystem system = CoupledSetup.Build(InstalledTestCase.Uniform(1, 1, 100, 1, 1, 0).Fixed(0).Roller(1)
            .Line(0, 1, -1).Force(0.5, 2).Snapshot());
        int n = system.Dimension;
        for (int r = 0; r < n; r++)
        {
            int direction = system.Equations[r].Direction;
            for (int c = 0; c < n; c++)
            {
                int other = (int)system.FreeComponents[c].Component % 2;
                bool kinematicCross = system.Equations[r].Quantity is BendingComponent.W or BendingComponent.Theta &&
                    (int)system.FreeComponents[c].Component >= 4 && other != direction;
                if (kinematicCross)
                    Assert.True(Binary64.IsZero(system.A[r * n + c]) && system.K[r * n + c] == 0, $"cross entry ({r}, {c})");
            }
            if (direction == 0)
                Assert.True(Binary64.IsZero(system.B[r]) && Binary64.IsZero(system.BB[r]), $"lateral RHS {r}");
        }
    }

    [Fact]
    public void RigidTranslationSpringKeepsTheLateralDisplacementFree()
    {
        // B11 on system level: wz is prescribed, wy is an unknown, the Vy jump has no spring term and the Vz jump is absent.
        CoupledSystem system = CoupledSetup.Build(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0)
            .Spring(1, 0, 5, rigidTranslation: true).Line(0, 1, -1).Snapshot());
        int last = system.Stations.Length - 1;
        Assert.True(system.ReducedColumns[8 * last + (int)CoupledComponent.Wy] >= 0);
        Assert.True(system.ReducedColumns[8 * last + (int)CoupledComponent.Wz] < 0);
        Assert.DoesNotContain(new CoupledEquation(last, 1, BendingComponent.V), system.Equations);
        int vy = system.Equations.IndexOf(new CoupledEquation(last, 0, BendingComponent.V));
        int wy = system.ReducedColumns[8 * last + (int)CoupledComponent.Wy];
        Assert.True(Binary64.IsZero(system.A[vy * system.Dimension + wy]));
        // The rotational spring enters the My jump with -kpsi on psi_z.
        int my = system.Equations.IndexOf(new CoupledEquation(last, 1, BendingComponent.M));
        int psiZ = system.ReducedColumns[8 * last + (int)CoupledComponent.PsiZ];
        Assert.True(system.A[my * system.Dimension + psiZ] < 0);
    }

    [Fact]
    public void ReleaseFreesOnlyPsiZ()
    {
        // B12 and M08/M09 on system level: at a release the right My column and the psi_z continuity row drop out; psi_y
        // continuity, the Mz column and both moment jumps stay.
        CoupledSystem system = CoupledSetup.Build(InstalledTestCase.Uniform(1, 1, 100, 1, 0.6, 0.8).Fixed(0).Release(0.5)
            .Roller(1).Line(0, 1, -1).Snapshot());
        int release = system.Stations.ToList().FindIndex(s => s.Release);
        Assert.True(system.ReducedColumns[8 * release + (int)CoupledComponent.My] < 0);
        Assert.True(system.ReducedColumns[8 * release + (int)CoupledComponent.Mz] >= 0);
        Assert.True(system.ReducedColumns[8 * release + (int)CoupledComponent.PsiZ] >= 0);
        Assert.DoesNotContain(new CoupledEquation(release, 1, BendingComponent.Theta), system.Equations);
        Assert.Contains(new CoupledEquation(release, 0, BendingComponent.Theta), system.Equations);
        Assert.Contains(new CoupledEquation(release, 0, BendingComponent.M), system.Equations);
        Assert.Contains(new CoupledEquation(release, 1, BendingComponent.M), system.Equations);
    }

    internal static int FloorLog2(SolverExactNumber value)
    {
        BigInteger numerator = BigInteger.Abs(value.Numerator), denominator = BigInteger.Abs(value.Denominator);
        int exponent = (int)(numerator.GetBitLength() - denominator.GetBitLength());
        bool below = exponent >= 0 ? numerator < denominator << exponent : numerator << -exponent < denominator;
        return below ? exponent - 1 : exponent;
    }
}
