using System.Reflection;
using SpanDraft.Core.Beams;
using SpanDraft.Solver;
using Xunit;

namespace SpanDraft.Tests.SolverReference;

/// <summary>
/// Signature and assembly boundaries of the DEV-96 coupled reference. Reflection cannot prove that method bodies
/// avoid Core or Solver, because this test assembly references both. That independence rests on the code
/// structure (no Core/Solver types or product algorithms in these files) and on review.
/// </summary>
public sealed class CoupledBendingOracleIndependenceTests
{
    private static readonly Type[] ReferenceTypes =
    [
        typeof(ExactRational), typeof(CoupledVector), typeof(Symmetric2), typeof(InstallationRotation),
        typeof(LegacyAxis), typeof(CoupledBendingContract), typeof(CantileverSegment),
        typeof(CoupledCantileverClosedForm), typeof(CoupledDof), typeof(CoupledSupport), typeof(CoupledElement),
        typeof(CoupledBendingReferenceOracle), typeof(CoupledOracleSolution), typeof(ReferenceSection),
        typeof(ReferenceSpring), typeof(ReferenceLineLoad), typeof(CoupledReferenceModel),
        typeof(CoupledReducedTransferReference)
    ];

    [Fact]
    public void CoupledReferenceTypesStayInternalToTheNumericsTestAssembly()
    {
        Assembly tests = typeof(CoupledBendingReferenceOracle).Assembly;
        Assembly[] product = [typeof(BeamModel).Assembly, typeof(EulerBernoulliBeamSolver).Assembly];
        Assert.Equal("SpanDraft.Numerics.Tests", tests.GetName().Name);
        foreach (Type type in ReferenceTypes)
        {
            Assert.Same(tests, type.Assembly);
            Assert.True(type.IsNotPublic, $"{type.Name} must not be public.");
            Assert.All(product, assembly => Assert.DoesNotContain(assembly.GetTypes(), t => t.Name == type.Name));
        }
    }

    [Fact]
    public void CoupledReferenceSignaturesUseNoCoreSolverOrMathNetTypes()
    {
        Assembly[] forbidden = [typeof(BeamModel).Assembly, typeof(EulerBernoulliBeamSolver).Assembly];
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
            BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (Type type in ReferenceTypes.SelectMany(Nested))
        {
            var used = new List<Type>();
            used.AddRange(type.GetFields(all).Select(f => f.FieldType));
            used.AddRange(type.GetProperties(all).Select(p => p.PropertyType));
            foreach (MethodBase method in type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all)))
            {
                used.AddRange(method.GetParameters().Select(p => p.ParameterType));
                if (method is MethodInfo info)
                    used.Add(info.ReturnType);
            }
            foreach (Type usedType in used.SelectMany(Expand))
            {
                Assert.DoesNotContain(usedType.Assembly, forbidden);
                Assert.False(usedType.Assembly.GetName().Name!.StartsWith("MathNet", StringComparison.OrdinalIgnoreCase),
                    $"{type.Name} uses {usedType.FullName}.");
            }
        }
    }

    private static IEnumerable<Type> Nested(Type type) =>
        new[] { type }.Concat(type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).SelectMany(Nested));

    private static IEnumerable<Type> Expand(Type type)
    {
        if (type.HasElementType)
            return Expand(type.GetElementType()!);
        return type.IsGenericType
            ? new[] { type.GetGenericTypeDefinition() }.Concat(type.GetGenericArguments().SelectMany(Expand))
            : [type];
    }
}
