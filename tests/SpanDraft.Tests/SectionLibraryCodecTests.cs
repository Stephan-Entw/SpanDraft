using System.Text;
using System.Text.Json.Nodes;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using Xunit;
using static SpanDraft.Tests.LibraryTestSupport;

namespace SpanDraft.Tests;

public sealed class SectionLibraryCodecTests
{
    private static readonly string[] Types = ["rectangle", "rectangularHollow", "circle", "circularHollow", "iSection", "uSection", "tSection", "angle"];
    private static readonly string[][] Fields = [
        ["width", "height"], ["width", "height", "wallThickness", "outerRadius"], ["diameter"],
        ["outerDiameter", "wallThickness"], ["height", "width", "webThickness", "flangeThickness", "radius"],
        ["height", "width", "webThickness", "flangeThickness", "radius"],
        ["height", "width", "webThickness", "flangeThickness", "radius"], ["width", "height", "thickness", "innerRadius"]];

    private static IParametricSectionDefinition Shape(int kind, double r) => SectionTestShapes.Shape(kind,
        b: .125, h: .25, t: .015625, tf: .03125, r: r);

    private static JsonNode Json(int kind = 4) => JsonNode.Parse(SectionLibraryCodec.Serialize(
        new([new("Fixture section", Shape(kind, 0))])))!;

    public static IEnumerable<object[]> Shapes()
    {
        for (int kind = 0; kind < 8; kind++)
        {
            yield return [kind, 0d];
            if (kind is 1 or >= 4) yield return [kind, .03125];
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void EveryShapePreservesOriginalParametersExactlyAndStoresNoDerivedProperties(int kind, double radius)
    {
        var section = Shape(kind, radius);
        var library = new UserSectionLibrary([new("Fixture section", section)]);
        var bytes = SectionLibraryCodec.Serialize(library); var root = JsonNode.Parse(bytes)!;
        Assert.Equal("SpanDraft.SectionLibrary", root["format"]!.GetValue<string>());
        Assert.Equal(3, root["formatVersion"]!.GetValue<int>());
        Assert.Empty(root["groups"]!.AsArray());
        Assert.Equal(new[] { "favorite", "isAutomaticName", "name", "section" }, root["entries"]![0]!.AsObject().Select(p => p.Key).Order());
        var wire = root["entries"]![0]!["section"]!;
        Assert.Equal(Types[kind], wire["type"]!.GetValue<string>());
        Assert.Equal(Fields[kind].Append("type").Order(), wire.AsObject().Select(p => p.Key).Order());
        var loaded = Assert.Single(SectionLibraryCodec.Deserialize(bytes).All);
        var actual = Assert.IsAssignableFrom<IParametricSectionDefinition>(loaded.Section);
        Assert.Equal("Fixture section", loaded.Name); Assert.Equal(section.GetType(), actual.GetType());
        foreach (var property in section.GetType().GetProperties().Where(p => p.PropertyType == typeof(Length)))
        {
            double expectedValue = ((Length)property.GetValue(section)!).Meters;
            double actualValue = ((Length)property.GetValue(actual)!).Meters;
            string field = char.ToLowerInvariant(property.Name[0]) + property.Name[1..];
            Assert.Equal(BitConverter.DoubleToInt64Bits(expectedValue), BitConverter.DoubleToInt64Bits(actualValue));
            if (Fields[kind].Contains(field)) Assert.Equal(expectedValue, wire[field]!.GetValue<double>());
        }
        Assert.Equivalent(section.GeometryProperties, actual.GeometryProperties, strict: true);
        Assert.Equal(section.Axes, actual.Axes);
        Assert.Equal(bytes, SectionLibraryCodec.Serialize(new([loaded])));
        Assert.DoesNotContain("bendingAxis", Encoding.UTF8.GetString(bytes));
        Assert.DoesNotContain("$type", Encoding.UTF8.GetString(bytes));
        Assert.DoesNotContain("SpanDraft.Core", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void NonBinaryInputParametersSurviveWithoutRounding()
    {
        var section = new RectangleSectionGeometry(Length.FromMeters(.12345678901234567),
            Length.FromMeters(.23456789012345678));
        var actual = Assert.IsType<RectangleSectionGeometry>(SectionLibraryCodec.Deserialize(
            SectionLibraryCodec.Serialize(new([new("Precision fixture", section)]))).All[0].Section);
        Assert.Equal(BitConverter.DoubleToInt64Bits(section.Width.Meters), BitConverter.DoubleToInt64Bits(actual.Width.Meters));
        Assert.Equal(BitConverter.DoubleToInt64Bits(section.Height.Meters), BitConverter.DoubleToInt64Bits(actual.Height.Meters));
    }

    [Theory]
    [InlineData(SectionAxisDesignation.Y, false)]
    [InlineData(SectionAxisDesignation.Z, false)]
    [InlineData(SectionAxisDesignation.U, false)]
    [InlineData(SectionAxisDesignation.V, false)]
    [InlineData(SectionAxisDesignation.Y, true)]
    [InlineData(SectionAxisDesignation.Z, true)]
    [InlineData(SectionAxisDesignation.U, true)]
    [InlineData(SectionAxisDesignation.V, true)]
    public void ManualRoundtripsOneAxisOrCanonicalPairsWithoutInventingGeometry(SectionAxisDesignation designation, bool pair)
    {
        var partner = designation switch { SectionAxisDesignation.Y => SectionAxisDesignation.Z,
            SectionAxisDesignation.Z => SectionAxisDesignation.Y, SectionAxisDesignation.U => SectionAxisDesignation.V,
            _ => SectionAxisDesignation.U };
        var section = new ManualSectionDefinition(Area.FromSquareMeters(.0012345678901234567),
            new(designation, SecondMomentOfArea.FromMetersToTheFourth(1.2345678901234567e-7), SectionModulus.FromCubicMeters(2.3456789012345678e-5)),
            pair ? new(partner, SecondMomentOfArea.FromMetersToTheFourth(3e-7), SectionModulus.FromCubicMeters(4e-5)) : null);
        var bytes = SectionLibraryCodec.Serialize(new([new("Manual fixture", section)]));
        var actual = Assert.IsType<ManualSectionDefinition>(SectionLibraryCodec.Deserialize(bytes).All[0].Section);
        Assert.Equal(section.Area, actual.Area); Assert.Equal(section.Axes, actual.Axes);
        var wire = JsonNode.Parse(bytes)!["entries"]![0]!["section"]!;
        Assert.Equal(new[] { "area", "axes", "type" }, wire.AsObject().Select(p => p.Key).Order());
        Assert.Equal(section.Axes.Select(a => a.AxisDesignation.ToString().ToLowerInvariant()),
            wire["axes"]!.AsArray().Select(a => a!["designation"]!.GetValue<string>()));
        foreach (var a in wire["axes"]!.AsArray())
            Assert.Equal(new[] { "designation", "secondMomentOfArea", "sectionModulus" }, a!.AsObject().Select(p => p.Key).Order());
    }

    public static IEnumerable<object[]> RequiredParameters() =>
        from kind in Enumerable.Range(0, 8)
        from field in Fields[kind]
        from nullValue in new[] { false, true }
        select new object[] { kind, field, nullValue };

    [Theory]
    [MemberData(nameof(RequiredParameters))]
    public void EveryOriginalParameterIsRequiredIncludingZeroRadius(int kind, string field, bool nullValue)
    {
        var root = Json(kind); var wire = root["entries"]![0]!["section"]!.AsObject();
        if (nullValue) wire[field] = null; else wire.Remove(field);
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Bytes(root)));
    }

    public static IEnumerable<object[]> InvalidGeometry()
    {
        for (int kind = 0; kind < 8; kind++)
            foreach (var field in Fields[kind])
            {
                yield return [kind, field, -1d];
                yield return [kind, field, 1e300];
                if (!field.Contains("radius", StringComparison.OrdinalIgnoreCase)) yield return [kind, field, 0d];
            }
        yield return [1, "outerRadius", 1d];
        yield return [4, "radius", 1d];
        yield return [5, "radius", 1d];
        yield return [6, "radius", 1d];
        yield return [7, "innerRadius", 1d];
    }

    [Theory]
    [MemberData(nameof(InvalidGeometry))]
    public void InvalidDomainGeometryIsRejectedWithoutRepair(int kind, string field, double value)
    {
        var root = Json(kind); root["entries"]![0]!["section"]![field] = value;
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Bytes(root)));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"format\":\"SpanDraft.SectionLibrary\",\"formatVersion\":2,\"entries\":[]}")]
    [InlineData("{\"format\":\"SpanDraft.SectionLibrary\",\"formatVersion\":1,\"entries\":null}")]
    [InlineData("{\"format\":\"SpanDraft.Project\",\"formatVersion\":1,\"entries\":[]}")]
    [InlineData("{\"format\":\"SpanDraft.SectionLibrary\",\"formatVersion\":1}")]
    public void InvalidEnvelopeAndMalformedJsonAreRejected(string json) =>
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Encoding.UTF8.GetBytes(json)));

    [Theory]
    [InlineData("future")]
    [InlineData("Rectangle")]
    [InlineData("0")]
    public void UnknownShapesAreRejected(string shape)
    {
        var root = Json(); root["entries"]![0]!["section"]!["type"] = shape;
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Bytes(root)));
    }

    [Fact]
    public void NullEntriesDuplicateNamesAndDuplicateJsonFieldsAreRejected()
    {
        var root = Json(); var duplicate = root["entries"]![0]!.DeepClone(); duplicate["name"] = "FIXTURE SECTION";
        root["entries"]!.AsArray().Add(duplicate);
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Bytes(root)));
        root = Json(); root["entries"]![0] = null;
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Bytes(root)));
        var json = Json().ToJsonString().Replace("\"radius\":0", "\"radius\":0,\"radius\":0");
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Encoding.UTF8.GetBytes(json)));
    }

    [Theory]
    [InlineData("none")]
    [InlineData("three")]
    [InlineData("duplicate")]
    [InlineData("mixed")]
    [InlineData("unknown")]
    [InlineData("zeroI")]
    [InlineData("negativeW")]
    [InlineData("missingW")]
    [InlineData("nullAxis")]
    public void InvalidManualDefinitionsAreRejected(string failure)
    {
        var root = JsonNode.Parse("""
            { "format": "SpanDraft.SectionLibrary", "formatVersion": 1, "entries": [
              { "name": "Manual fixture", "section": { "type": "manual", "area": 0.01,
                "axes": [{ "designation": "y", "secondMomentOfArea": 0.001, "sectionModulus": 0.002 }] } } ] }
            """)!;
        var axes = root["entries"]![0]!["section"]!["axes"]!.AsArray(); var axis = axes[0]!;
        switch (failure)
        {
            case "none": axes.Clear(); break;
            case "three": axes.Add(axis.DeepClone()); axes.Add(axis.DeepClone()); break;
            case "duplicate": axes.Add(axis.DeepClone()); break;
            case "mixed": var other = axis.DeepClone(); other["designation"] = "u"; axes.Add(other); break;
            case "unknown": axis["designation"] = "future"; break;
            case "zeroI": axis["secondMomentOfArea"] = 0; break;
            case "negativeW": axis["sectionModulus"] = -1; break;
            case "missingW": axis.AsObject().Remove("sectionModulus"); break;
            case "nullAxis": axes[0] = null; break;
        }
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Bytes(root)));
    }

    [Fact]
    public void EmptyLibraryAndAdditionalFieldsAreSupported()
    {
        Assert.Empty(SectionLibraryCodec.Deserialize(SectionLibraryCodec.Serialize(new())).All);
        var root = Json(); root["future"] = true; root["entries"]![0]!["section"]!["future"] = 42;
        Assert.Equivalent(SectionLibraryCodec.Deserialize(Bytes(Json())).All,
            SectionLibraryCodec.Deserialize(Bytes(root)).All, strict: true);
    }

    // ---- Format version 1 (historical, read-only) and version 2 -------------------------------------------------

    private static byte[] V1Bytes() => Encoding.UTF8.GetBytes(SectionLibraryV1Fixture);

    private static JsonNode V2Json(string entryExtras = "", string groups = "[{ \"name\": \"Wellen\" }]") => JsonNode.Parse($$"""
        { "format": "SpanDraft.SectionLibrary", "formatVersion": 2, "groups": {{groups}},
          "entries": [ { "name": "Welle W2", "section": { "type": "circle", "diameter": 0.03 }{{entryExtras}} } ] }
        """)!;

    [Fact]
    public void AHistoricalVersion1FileLoadsAllNineTypesLosslesslyWithoutGroupsOrFavorites()
    {
        var library = SectionLibraryCodec.Deserialize(V1Bytes());
        var expected = SectionLibraryV1Expected();
        Assert.Empty(library.Groups);
        Assert.Equal(expected.Select(e => e.Name), library.All.Select(e => e.Name));
        Assert.Equal(9, library.All.Count);
        foreach (var (entry, (_, section)) in library.All.Zip(expected))
        {
            Assert.Equal(section.GetType(), entry.Section.GetType());
            Assert.True(SectionLibraryEntry.SameDefinition(section, entry.Section), entry.Name);
            Assert.Null(entry.GroupName); Assert.False(entry.IsFavorite);
        }
    }

    // Numbers compare as the doubles they stand for, not as text.
    private static bool SameWire(JsonNode? a, JsonNode? b) => (a, b) switch
    {
        (JsonObject x, JsonObject y) => x.Select(p => p.Key).Order().SequenceEqual(y.Select(p => p.Key).Order())
            && x.All(p => SameWire(p.Value, y[p.Key])),
        (JsonArray x, JsonArray y) => x.Count == y.Count && x.Zip(y).All(p => SameWire(p.First, p.Second)),
        (JsonValue x, JsonValue y) when x.TryGetValue<double>(out var dx) && y.TryGetValue<double>(out var dy) =>
            BitConverter.DoubleToInt64Bits(dx) == BitConverter.DoubleToInt64Bits(dy),
        (JsonValue x, JsonValue y) => x.ToJsonString() == y.ToJsonString(),
        _ => false
    };

    [Fact]
    public void ResavingAVersion1LibraryWritesTheCurrentVersionWithoutLosingAnyParameter()
    {
        var loaded = SectionLibraryCodec.Deserialize(V1Bytes());
        var written = SectionLibraryCodec.Serialize(loaded);
        var root = JsonNode.Parse(written)!;
        Assert.Equal(3, root["formatVersion"]!.GetValue<int>());
        var v1 = JsonNode.Parse(V1Bytes())!["entries"]!.AsArray(); var v2 = root["entries"]!.AsArray();
        // The geometry objects are identical on the wire, field by field and value by value (not necessarily in property order).
        for (int i = 0; i < v1.Count; i++)
            Assert.True(SameWire(v1[i]!["section"], v2[i]!["section"]), v1[i]!["name"]!.GetValue<string>());
        var again = SectionLibraryCodec.Deserialize(written);
        foreach (var (entry, (_, section)) in again.All.Zip(SectionLibraryV1Expected()))
            Assert.True(SectionLibraryEntry.SameDefinition(section, entry.Section));
        Assert.Equal(written, SectionLibraryCodec.Serialize(again));
    }

    [Fact]
    public void Version2RoundtripKeepsGroupsTheirOrderEmptyGroupsReferencesAndFavorites()
    {
        var a = new SectionLibraryGroup("Wellen"); var b = new SectionLibraryGroup("Leer"); var c = new SectionLibraryGroup("Achsen");
        var section = new CircleSectionGeometry(Length.FromMeters(.03));
        var library = new UserSectionLibrary([new("W1", section, "Wellen", true), new("W2", section, null, true),
            new("W3", section, "Achsen"), new("W4", section)], [a, b, c]);
        var bytes = SectionLibraryCodec.Serialize(library); var root = JsonNode.Parse(bytes)!;
        Assert.Equal(new[] { "Wellen", "Leer", "Achsen" }, root["groups"]!.AsArray().Select(g => g!["name"]!.GetValue<string>()));
        var entries = root["entries"]!.AsArray();
        Assert.Equal("Wellen", entries[0]!["group"]!.GetValue<string>()); Assert.True(entries[0]!["favorite"]!.GetValue<bool>());
        Assert.Null(entries[1]!["group"]); Assert.True(entries[1]!["favorite"]!.GetValue<bool>());
        Assert.False(entries[3]!["favorite"]!.GetValue<bool>());
        var loaded = SectionLibraryCodec.Deserialize(bytes);
        Assert.Equal(new[] { "Wellen", "Leer", "Achsen" }, loaded.Groups.Select(g => g.Name));
        Assert.Equal(new string?[] { "Wellen", null, "Achsen", null }, loaded.All.Select(e => e.GroupName));
        Assert.Equal(new[] { true, true, false, false }, loaded.All.Select(e => e.IsFavorite));
        Assert.Empty(loaded.MembersOf(loaded.FindGroup("Leer")!));
        Assert.Equal(bytes, SectionLibraryCodec.Serialize(loaded));
    }

    [Fact]
    public void GroupReferencesFollowTheReadRules()
    {
        var sample = SectionLibraryCodec.Deserialize(Bytes(V2Json(", \"group\": \"Wellen\", \"favorite\": true")));
        Assert.Equal("Wellen", sample.All[0].GroupName); Assert.True(sample.All[0].IsFavorite);
        // Missing or null group, missing favorite.
        var plain = SectionLibraryCodec.Deserialize(Bytes(V2Json()));
        Assert.Null(plain.All[0].GroupName); Assert.False(plain.All[0].IsFavorite);
        var nulled = SectionLibraryCodec.Deserialize(Bytes(V2Json(", \"group\": null")));
        Assert.Null(nulled.All[0].GroupName);
        // A well-formed reference to an unknown group is read in the shape group and reported for review (see
        // SectionLibraryReviewTests); a differing letter case means the stored group.
        var unknown = SectionLibraryCodec.Read(Bytes(V2Json(", \"group\": \"Unbekannt\"")));
        Assert.Null(unknown.Library.All[0].GroupName);
        Assert.Equal("Unbekannt", Assert.Single(Assert.IsType<SectionLibraryReview>(unknown.Review).MissingGroups).Name);
        Assert.Null(SectionLibraryCodec.Read(Bytes(V2Json(", \"group\": \"wELLEN\""))).Review);
        var recased = SectionLibraryCodec.Deserialize(Bytes(V2Json(", \"group\": \"wELLEN\"")));
        Assert.Equal("Wellen", recased.All[0].GroupName); Assert.Same(recased.Groups[0], recased.GroupOf(recased.All[0]));
        // A reference that is no valid name at all is damage.
        foreach (var bad in new[] { "\"\"", "\" Wellen\"", "5", "true", "{}" })
            Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Bytes(V2Json($", \"group\": {bad}"))));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"yes\"")]
    [InlineData("1")]
    [InlineData("0")]
    [InlineData("[]")]
    public void AnExplicitNullOrNonBooleanFavoriteIsRejected(string value) =>
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Bytes(V2Json($", \"favorite\": {value}"))));

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void BooleanFavoritesAreValid(string value, bool expected) =>
        Assert.Equal(expected, SectionLibraryCodec.Deserialize(Bytes(V2Json($", \"favorite\": {value}"))).All[0].IsFavorite);

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("\"Wellen\"")]
    [InlineData("[null]")]
    [InlineData("[\"Wellen\"]")]
    [InlineData("[{}]")]
    [InlineData("[{ \"name\": null }]")]
    [InlineData("[{ \"name\": \"\" }]")]
    [InlineData("[{ \"name\": \" Wellen\" }]")]
    [InlineData("[{ \"name\": \"Wellen \" }]")]
    [InlineData("[{ \"name\": \"Wellen\" }, { \"name\": \"WELLEN\" }]")]
    [InlineData("[{ \"name\": \"Wellen\" }, { \"name\": \"Wellen\" }]")]
    public void InvalidOrDuplicateGroupDefinitionsRejectTheFile(string groups) =>
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Bytes(V2Json(groups: groups))));

    [Fact]
    public void AVersion2FileWithoutAGroupsArrayIsRejected()
    {
        var root = V2Json(); root.AsObject().Remove("groups");
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Bytes(root)));
    }

    [Theory]
    [InlineData("Rechteck")] [InlineData("circle")] [InlineData("I/H section")] [InlineData("Manuell A/I/W")]
    [InlineData("Favoriten")] [InlineData("FAVORITES")] [InlineData("Projektsnapshots")] [InlineData("Im Projekt")]
    [InlineData("Benutzerdefiniert")] [InlineData("custom")] [InlineData("Custom (A/I/W)")]
    public void ReservedGroupNamesInTheFileAreReadUnchanged(string name)
    {
        // Reading never depends on the reservation, so a file stays readable when a later version reserves more names.
        var read = SectionLibraryCodec.Read(Bytes(V2Json($", \"group\": \"{name.ToUpperInvariant()}\"", $"[{{ \"name\": \"{name}\" }}]")));
        Assert.Null(read.Review);
        Assert.Equal(name, Assert.Single(read.Library.Groups).Name);
        Assert.Equal(name, read.Library.All[0].GroupName);
        Assert.Equal(name, SectionLibraryCodec.Deserialize(SectionLibraryCodec.Serialize(read.Library)).Groups[0].Name);
    }

    [Theory]
    [InlineData(0)] [InlineData(4)] [InlineData(99)] [InlineData(-1)]
    public void UnknownFormatVersionsAreRejected(int version)
    {
        var root = V2Json(); root["formatVersion"] = version;
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Bytes(root)));
        var text = Encoding.UTF8.GetString(Bytes(root)).Replace("\"formatVersion\":" + version, "\"formatVersion\":\"2\"");
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Encoding.UTF8.GetBytes(text)));
    }

    [Fact]
    public void UnknownAdditionalFieldsAreAcceptedInEveryVersion()
    {
        var root = V2Json(", \"group\": \"Wellen\", \"future\": [1]", "[{ \"name\": \"Wellen\", \"color\": \"red\" }]");
        root["extra"] = new JsonObject { ["a"] = 1 };
        var library = SectionLibraryCodec.Deserialize(Bytes(root));
        Assert.Equal("Wellen", library.All[0].GroupName);
        var v1 = JsonNode.Parse(V1Bytes())!; v1["future"] = true; v1["entries"]![0]!["future"] = 1;
        Assert.Equal(9, SectionLibraryCodec.Deserialize(Bytes(v1)).All.Count);
    }

    [Fact]
    public void Version1ReadingStaysStrictAboutItsOwnDefects()
    {
        var v1 = JsonNode.Parse(V1Bytes())!; v1["entries"]![0]!["section"]!["width"] = null;
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Bytes(v1)));
        v1 = JsonNode.Parse(V1Bytes())!; v1["entries"]!.AsArray().Add(v1["entries"]![0]!.DeepClone());
        Assert.Throws<LibraryFormatException>(() => SectionLibraryCodec.Deserialize(Bytes(v1)));
    }

    [Fact]
    public void AnEntryNameMayNotBeReservedButMayEqualAGroupNameInDifferentCase()
    {
        // Reserved names apply to groups only; entries and groups are separate name spaces.
        var library = SectionLibraryCodec.Deserialize(Bytes(V2Json(groups: "[{ \"name\": \"Welle W2\" }]")));
        Assert.Equal("Welle W2", library.Groups[0].Name); Assert.Equal("Welle W2", library.All[0].Name);
    }
}
