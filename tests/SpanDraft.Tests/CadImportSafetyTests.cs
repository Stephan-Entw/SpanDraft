using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

public sealed class CadImportSafetyTests
{
    // The tangent lacks group 32. The entity-scoped loss has to survive without its diagnostic.
    private const string PartialTangentSpline = "0\nSPLINE\n5\nFFF\n100\nAcDbEntity\n8\n0\n100\nAcDbSpline\n70\n0\n71\n1\n72\n4\n73\n2\n74\n0\n" +
        "12\n1\n22\n0\n40\n0\n40\n0\n40\n1\n40\n1\n10\n1\n20\n0\n30\n7\n10\n2\n20\n3\n30\n0\n";

    [Theory]
    [InlineData(0)]
    [InlineData(1_100)]
    public void UnavailableGeometryIsPersistedInRawSupportEvenWhenItsDiagnosticIsOmitted(int precedingLosses)
    {
        string losses = string.Concat(Enumerable.Repeat("0\nUNFAMILIAR_GRAPHIC\n8\n0\n", precedingLosses));
        var result = CadImportTestDrawing.Read(CadImportTestDrawing.Modern(losses + PartialTangentSpline));
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var spline = Assert.Single(document.Entities.Where(e => e.Geometry is RawSpline));

        Assert.Equal(RawPresence.Unavailable, ((RawSpline)spline.Geometry).StartTangent.Presence);
        Assert.Equal(RawSupport.Incomplete, spline.Support);
        Assert.Equal(precedingLosses > 0, result.Diagnostics.Any(d => d.Code == CadDiagnosticCode.DiagnosticsOmitted));
        Assert.Equal(precedingLosses == 0, result.Diagnostics.Any(d =>
            d.Scope.Entity == spline.Id && d.Impact == CadImpact.GeometryUnavailable));
    }

    [Fact]
    public void EveryEntityWithAnUnavailableGeometryDiagnosticIsIneligibleInTheRawModel()
    {
        var result = CadImportTestDrawing.Read(CadImportTestDrawing.Modern(PartialTangentSpline + CadImportTestDrawing.ModernLine(0, 0, 1, 1)));
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var unavailable = result.Diagnostics.Where(d => d.Impact == CadImpact.GeometryUnavailable && d.Scope.Entity is not null)
            .Select(d => d.Scope.Entity!.Value).ToHashSet();

        Assert.NotEmpty(unavailable);
        Assert.All(document.Entities.Where(e => unavailable.Contains(e.Id)), e => Assert.NotEqual(RawSupport.Extracted, e.Support));
        Assert.Equal(RawSupport.Extracted, Assert.Single(document.Entities.Where(e => e.Geometry is RawLine)).Support);
    }
}
