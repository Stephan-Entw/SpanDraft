using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using Xunit;
using static SpanDraft.Tests.SectionGeometryTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// Links the frozen DEV-96 sharp-L fixture (docs/COUPLED_BENDING.md#frozen-fixtures) to the production geometry
/// kernel. The coupled reference oracle receives no values from this check.
/// </summary>
public sealed class CoupledBendingSectionFixtureTests
{
    [Fact]
    public void SharpAngleGeometryMatchesTheFrozenCoupledBendingFixture()
    {
        var angle = new AngleSectionGeometry(Length.FromMeters(2), Length.FromMeters(2), Length.FromMeters(1),
            Length.FromMeters(0));
        var properties = angle.GeometryProperties;

        Close(3, properties.Area.SquareMeters);
        Close(5.0 / 6, properties.Centroid.Y.Meters);
        Close(5.0 / 6, properties.Centroid.Z.Meters);
        Close(11.0 / 12, properties.Iy.MetersToTheFourth);
        Close(11.0 / 12, properties.Iz.MetersToTheFourth);
        Close(-1.0 / 3, properties.Iyz.MetersToTheFourth);
        Close(5.0 / 4, properties.I1.MetersToTheFourth);
        Close(7.0 / 12, properties.I2.MetersToTheFourth);
        Close(Math.PI / 4, properties.PrincipalAxisAngleRadians);
    }
}
