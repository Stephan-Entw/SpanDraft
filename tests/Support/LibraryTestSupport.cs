using System.Text;
using System.Text.Json.Nodes;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;

namespace SpanDraft.Tests;

internal static class LibraryTestSupport
{
    // Synthetic input, not production material reference data.
    internal const string MaterialFixture = """
        {
          "format": "SpanDraft.MaterialLibrary",
          "formatVersion": 1,
          "entries": [{
            "material": { "name": "Fixture A", "youngsModulus": 123456789.01234567,
              "yieldStrength": 2345678.901234567, "density": 1234.5, "poissonRatio": 0 },
            "category": "stainlessSteel", "materialNumber": "1.2345",
            "otherStandards": ["Fixture standard A", "Fixture standard B"]
          }]
        }
        """;

    // A historical section library file, kept as literal text and never produced by the current serializer: all nine
    // section types, created by the last version that wrote format version 1.
    internal const string SectionLibraryV1Fixture = """
        {
          "format": "SpanDraft.SectionLibrary",
          "formatVersion": 1,
          "entries": [
            { "name": "Rectangle", "section": { "type": "rectangle", "width": 0.125, "height": 0.25 } },
            { "name": "Rectangular hollow", "section": { "type": "rectangularHollow", "width": 0.125, "height": 0.25, "wallThickness": 0.015625, "outerRadius": 0.03125 } },
            { "name": "Circle", "section": { "type": "circle", "diameter": 0.12345678901234567 } },
            { "name": "Circular hollow", "section": { "type": "circularHollow", "outerDiameter": 0.1, "wallThickness": 0.005 } },
            { "name": "I", "section": { "type": "iSection", "height": 0.25, "width": 0.125, "webThickness": 0.015625, "flangeThickness": 0.03125, "radius": 0.03125 } },
            { "name": "U", "section": { "type": "uSection", "height": 0.25, "width": 0.125, "webThickness": 0.015625, "flangeThickness": 0.03125, "radius": 0 } },
            { "name": "T", "section": { "type": "tSection", "height": 0.25, "width": 0.125, "webThickness": 0.015625, "flangeThickness": 0.03125, "radius": 0.03125 } },
            { "name": "Angle", "section": { "type": "angle", "width": 0.125, "height": 0.25, "thickness": 0.015625, "innerRadius": 0.03125 } },
            { "name": "Manual", "section": { "type": "manual", "area": 0.0012345678901234567, "axes": [
              { "designation": "y", "secondMomentOfArea": 1.2345678901234567e-7, "sectionModulus": 2.3456789012345678e-5 },
              { "designation": "z", "secondMomentOfArea": 3e-7, "sectionModulus": 4e-5 } ] } }
          ]
        }
        """;

    /// <summary>The definitions of <see cref="SectionLibraryV1Fixture"/>, written out from the literal values.</summary>
    internal static IReadOnlyList<(string Name, ISectionDefinition Section)> SectionLibraryV1Expected()
    {
        static Length L(double meters) => Length.FromMeters(meters);
        return
        [
            ("Rectangle", new RectangleSectionGeometry(L(.125), L(.25))),
            ("Rectangular hollow", new RectangularHollowSectionGeometry(L(.125), L(.25), L(.015625), L(.03125))),
            ("Circle", new CircleSectionGeometry(L(.12345678901234567))),
            ("Circular hollow", new CircularHollowSectionGeometry(L(.1), L(.005))),
            ("I", new ISectionGeometry(L(.25), L(.125), L(.015625), L(.03125), L(.03125))),
            ("U", new USectionGeometry(L(.25), L(.125), L(.015625), L(.03125), L(0))),
            ("T", new TSectionGeometry(L(.25), L(.125), L(.015625), L(.03125), L(.03125))),
            ("Angle", new AngleSectionGeometry(L(.125), L(.25), L(.015625), L(.03125))),
            ("Manual", new ManualSectionDefinition(Area.FromSquareMeters(.0012345678901234567),
                new(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1.2345678901234567e-7), SectionModulus.FromCubicMeters(2.3456789012345678e-5)),
                new(SectionAxisDesignation.Z, SecondMomentOfArea.FromMetersToTheFourth(3e-7), SectionModulus.FromCubicMeters(4e-5))))
        ];
    }

    internal static Material MaterialEntry(string name = "Fixture A", double modulus = 123456789.01234567) =>
        new(name, Pressure.FromPascals(modulus), Pressure.FromPascals(2345678.901234567), MaterialStrengthType.Re);

    internal static Material WithMetadata(Material material, MaterialCategory category,
        string? number = null, IEnumerable<string>? standards = null)
    {
        ArgumentNullException.ThrowIfNull(material);
        return SpanDraft.Desktop.Persistence.MaterialStrengthWire.Read(material.Name, material.YoungsModulus, material.YieldStrength,
            SpanDraft.Desktop.Persistence.MaterialStrengthWire.Write(material.StrengthType), material.Density, material.PoissonRatio, category, number, standards, material.Note);
    }

    internal static byte[] Bytes(JsonNode json) => Encoding.UTF8.GetBytes(json.ToJsonString());

    internal static JsonNode MaterialJson(bool catalog = false)
    {
        var json = JsonNode.Parse(MaterialFixture)!;
        if (catalog) json["format"] = "SpanDraft.MaterialCatalog";
        return json;
    }
}
