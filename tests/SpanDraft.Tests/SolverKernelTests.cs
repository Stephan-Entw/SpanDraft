using System.Reflection;
using System.Runtime.CompilerServices;
using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Desktop.State;
using SpanDraft.Engineering;
using SpanDraft.Reporting.Notation;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;
using Xunit;

namespace SpanDraft.Tests;

public sealed class SolverKernelTests
{
    private const BindingFlags Declared = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static |
        BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Assembly Solver = typeof(EulerBernoulliBeamSolver).Assembly;

    [Fact]
    public void ProductEntryIsTheSingleSolveOfACoreBeamModel()
    {
        Type type = typeof(EulerBernoulliBeamSolver);
        MethodInfo solve = Assert.Single(type.GetMethods(Declared), m => !m.IsPrivate);
        Assert.Equal(nameof(EulerBernoulliBeamSolver.Solve), solve.Name);
        Assert.True(solve.IsPublic);
        Assert.Equal(typeof(BeamSolution), solve.ReturnType);
        Assert.Equal(typeof(BeamModel), Assert.Single(solve.GetParameters()).ParameterType);
        Assert.Empty(Assert.Single(type.GetConstructors(Declared)).GetParameters());
        Assert.Empty(type.GetFields(Declared));

        // No other public type of the solver assembly offers a way to compute a solution.
        Assert.All(Solver.GetExportedTypes().Where(t => t != type), exported =>
            Assert.DoesNotContain(exported.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
                .OfType<MethodBase>(), member => member.GetParameters().Any(p => p.ParameterType == typeof(BeamModel))));
        // DEV-96 block 5: one internal constructor per bending mode, the planar kernel result and the installed result.
        ConstructorInfo[] solutions = typeof(BeamSolution).GetConstructors(Declared);
        Assert.All(solutions, c => Assert.True(c.IsAssembly));
        Assert.Equal(new[] { $"{nameof(BeamModel)},{nameof(BendingResult)}", $"{nameof(BeamModel)},{nameof(InstalledResult)}" },
            solutions.Select(c => string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name))).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ProductPathCannotAcceptFutureFeaturePrimitives()
    {
        foreach (Type adapter in new[] { typeof(BeamModelAdapter), typeof(InstalledBeamModelAdapter) })
        {
            Assert.True(adapter.IsNotPublic);
            Assert.All(adapter.GetMethods(Declared).Where(m => !m.IsPrivate), entry =>
                Assert.Equal(typeof(BeamModel), Assert.Single(entry.GetParameters()).ParameterType));
        }
        Assert.Equal(new[] { "EI", "ElasticRestraints", "Length", "LineLoads", "MomentReleases", "PointForces", "PointMoments", "Primitives", "Restraints", "Sections" },
            typeof(MechanicalInput).GetProperties(BindingFlags.Instance | BindingFlags.NonPublic)
                .Select(p => p.Name).Order(StringComparer.Ordinal));
        // The primitives shared with the installed solver (DEV-96) are the same closed set of supports, releases and loads.
        Assert.Equal(new[] { "ElasticRestraints", "IsUnloaded", "LineLoads", "MomentReleases", "PointForces", "PointMoments", "Restraints" },
            typeof(MechanicalPrimitives).GetProperties(BindingFlags.Instance | BindingFlags.NonPublic)
                .Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void SolverAssemblyContainsOnlyTheFacadeAndTheKernel()
    {
        // Every solver type outside the kernel namespace is listed here. A second calculation path
        // would need a new type and therefore a deliberate change of this list. DEV-96 block 5 added the
        // installed adapter of the installed dispatch behind the same single Solve entry.
        string[] facade =
        [
            "BeamExtrema", "BeamExtremum`1", "BeamModelAdapter", "BeamNodeResult", "BeamSectionResult", "BeamSolution",
            "BeamSolverException", "Displacement", "EulerBernoulliBeamSolver", "EvaluationSide", "InstalledBeamModelAdapter",
            "InstalledEngineeringExtrema", "NumericalGuard", "PolynomialRoots", "SolverErrorCode"
        ];
        Type[] types = Solver.GetTypes().Where(t => !t.IsNested &&
            t.GetCustomAttribute<CompilerGeneratedAttribute>() is null).ToArray();
        Assert.Equal(facade, types.Where(t => t.Namespace == typeof(EulerBernoulliBeamSolver).Namespace)
            .Select(t => t.Name).Order(StringComparer.Ordinal));
        Assert.All(types.Where(t => t.Namespace != typeof(EulerBernoulliBeamSolver).Namespace), t =>
        {
            Assert.Equal(typeof(SolverKernel).Namespace, t.Namespace);
            Assert.True(t.IsNotPublic);
        });
    }

    [Fact]
    public void FrozenReferenceSolversAndMathNetAreOutsideEveryProductAssembly()
    {
        // The frozen comparison solvers live in SpanDraft.Numerics.Tests (FrozenReferenceBoundaryTests checks their
        // location, visibility and Math.NET use there). Their type names are therefore listed here as text.
        string[] testAssemblies = ["SpanDraft.Tests", "SpanDraft.Numerics.Tests"];
        string[] references =
        [
            "ReferenceBeamSolver", "ReferenceBeamSolution", "SupportSpanSolver", "SolverLoads", "SolverModel", "DofMap",
            "BeamAssembly", "ReducedSystemSolver", "EulerBernoulliElement", "ElementField"
        ];
        Assembly tests = typeof(SolverKernelTests).Assembly;
        Assembly[] product =
        [
            typeof(BeamModel).Assembly, Solver, typeof(BeamEngineeringAnalysis).Assembly, typeof(BeamAnalysis).Assembly,
            typeof(TechnicalSymbols).Assembly, typeof(ProjectOverviewState).Assembly
        ];
        Assert.Equal(product.Length, product.Distinct().Count());
        Assert.DoesNotContain(tests, product);
        foreach (string reference in references)
            Assert.All(product, assembly => Assert.DoesNotContain(assembly.GetTypes(), t => t.Name == reference));
        Assert.All(product, assembly => Assert.DoesNotContain(assembly.GetReferencedAssemblies(),
            name => name.Name!.StartsWith("MathNet", StringComparison.OrdinalIgnoreCase) || testAssemblies.Contains(name.Name)));
        Assert.DoesNotContain(tests.GetReferencedAssemblies(), name => name.Name == "MathNet.Numerics");
    }

    [Fact]
    public void SolverKernelIsInternal()
    {
        Assert.True(typeof(SolverKernel).IsNotPublic);
    }

    [Fact]
    public void KernelSignaturesUseNoCoreTypes()
    {
        Type[] types = Solver.GetTypes();
        foreach (Type type in types.Where(type => type.Namespace == typeof(SolverKernel).Namespace))
        {
            Assert.All(type.GetFields(Declared), field => AssertCoreIndependent(field.FieldType));
            Assert.All(type.GetMethods(Declared), method => AssertCoreIndependent(method.ReturnType));
            var methods = type.GetMethods(Declared).Cast<MethodBase>().Concat(type.GetConstructors(Declared));
            Assert.All(methods.SelectMany(method => method.GetParameters()),
                parameter => AssertCoreIndependent(parameter.ParameterType));
        }
    }

    private static void AssertCoreIndependent(Type type)
    {
        Assert.NotEqual(typeof(BeamModel).Assembly, type.Assembly);
        if (type.GetElementType() is { } element)
            AssertCoreIndependent(element);
        Assert.All(type.GetGenericArguments(), AssertCoreIndependent);
    }
}
