using System.Reflection;
using SpanDraft.Core.Beams;
using SpanDraft.Solver;
using Xunit;

namespace SpanDraft.Tests.SolverReference;

/// <summary>
/// The frozen comparison solvers and Math.NET stay test-only inside this assembly. SolverKernelTests in the
/// Product module checks the same type names against every product assembly, including Reporting and Desktop.
/// </summary>
public sealed class FrozenReferenceBoundaryTests
{
    [Fact]
    public void FrozenReferenceSolversAndMathNetStayInsideTheNumericsTestAssembly()
    {
        Assembly tests = typeof(ReferenceBeamSolver).Assembly;
        Assembly[] product = [typeof(BeamModel).Assembly, typeof(EulerBernoulliBeamSolver).Assembly];
        Assert.Equal(product.Length, product.Distinct().Count());
        Assert.DoesNotContain(tests, product);
        Assert.Equal("SpanDraft.Numerics.Tests", tests.GetName().Name);
        foreach (Type reference in new[]
        {
            typeof(ReferenceBeamSolver), typeof(ReferenceBeamSolution), typeof(SupportSpanSolver), typeof(SolverLoads),
            typeof(SolverModel), typeof(DofMap), typeof(BeamAssembly), typeof(ReducedSystemSolver),
            typeof(EulerBernoulliElement), typeof(ElementField)
        })
        {
            Assert.Same(tests, reference.Assembly);
            Assert.True(reference.IsNotPublic);
            Assert.All(product, assembly => Assert.DoesNotContain(assembly.GetTypes(), t => t.Name == reference.Name));
        }
        Assert.All(product, assembly => Assert.DoesNotContain(assembly.GetReferencedAssemblies(),
            name => name.Name!.StartsWith("MathNet", StringComparison.OrdinalIgnoreCase) || name.Name == tests.GetName().Name));
        Assert.Contains(tests.GetReferencedAssemblies(), name => name.Name == "MathNet.Numerics");
    }
}
