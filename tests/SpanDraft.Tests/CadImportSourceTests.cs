using System.Globalization;
using System.Text;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

public sealed class CadImportSourceTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void R12VerticesHaveSourceOrderAndDirectedBulges(bool binary, bool mixedHandles)
    {
        const string firstVertex = "0\nVERTEX\n8\n0\n10\n0\n20\n0\n30\n0\n42\n-0.5\n";
        string first = mixedHandles ? firstVertex.Replace("VERTEX\n", "VERTEX\n5\n10\n") : firstVertex;
        string drawing = Legacy("0\nPOLYLINE\n8\n0\n66\n1\n10\n0\n20\n0\n30\n3\n70\n1\n" + first + """
            0
            VERTEX
            8
            0
            10
            4
            20
            0
            30
            0
            42
            0.25
            0
            VERTEX
            8
            0
            10
            4
            20
            3
            30
            0
            42
            0
            0
            SEQEND
            8
            0

            """);
        var result = Read(drawing, binary);
        var document = Assert.IsType<RawCadDocument>(result.Document);
        Assert.Equal(binary ? CadEncoding.DxfBinary : CadEncoding.DxfAscii, document.Encoding);
        Assert.Equal(RawField<string>.Stored("AC1009"), document.Version);
        Assert.Equal(RawPresence.Missing, document.Header.InsertionUnits.Presence);
        var polyline = Assert.Single(document.Entities.Select(e => e.Geometry).OfType<RawPolyline>());
        Assert.True(polyline.OrderReliable, string.Join("\n", result.Diagnostics.Select(d => d.Description)));
        Assert.Equal(3, polyline.Elevation.Value);
        Assert.Equal(new RawPoint[] { new(0, 0, 0), new(4, 0, 0), new(4, 3, 0) },
            polyline.Vertices.Select(v => v.Point));
        Assert.Equal(new double[] { -.5, .25, 0 }, polyline.Vertices.Select(v => v.Bulge.Value));
        Assert.Equal(mixedHandles ? RawPresence.Stored : RawPresence.Missing, polyline.Vertices[0].Origin!.Handle.Presence);
    }

    [Fact]
    public void ExplicitUnitlessAndAbsentUnitsRemainDistinct()
    {
        var present = Assert.IsType<RawCadDocument>(Read(Legacy(Line(), units: 0)).Document);
        var absent = Assert.IsType<RawCadDocument>(Read(Legacy(Line())).Document);
        Assert.Equal(RawField<int>.Stored(0), present.Header.InsertionUnits);
        Assert.Equal(RawPresence.Missing, absent.Header.InsertionUnits.Presence);
    }

    [Fact]
    public void AValidEmptyDrawingCanBeExtractedCompletely()
    {
        string source = Dev79Text("10-endpoints.dxf");
        int start = source.IndexOf("\nENTITIES\n", StringComparison.Ordinal) + "\nENTITIES\n".Length;
        int end = source.IndexOf("  0\nENDSEC", start, StringComparison.Ordinal);
        Assert.True(end > start);
        var empty = Read(source[..start] + source[end..]);
        Assert.True(empty.Status == CadReadStatus.Complete, string.Join("\n", empty.Diagnostics.Select(d => d.ReaderMessage ?? d.Description)));
        var document = Assert.IsType<RawCadDocument>(empty.Document);
        var model = Assert.Single(document.Blocks.Where(b => b.Kind == RawBlockKind.ModelSpace));
        Assert.Empty(model.Entities);
    }

    [Fact]
    public void DuplicateHandlesAndUnknownRecordsNeverShareAnIdentity()
    {
        string drawing = Legacy(Line("A") + Line("A") + "0\nUNFAMILIAR_GRAPHIC\n5\nC\n8\n0\n10\n9\n");
        var result = Read(drawing);
        var document = Assert.IsType<RawCadDocument>(result.Document);
        Assert.Equal(CadReadStatus.Partial, result.Status);
        Assert.Contains(result.Diagnostics, d => d.Code == CadDiagnosticCode.AmbiguousReference);
        Assert.Equal(document.Entities.Length, document.Entities.Select(e => e.Id).Distinct().Count());
        Assert.DoesNotContain(document.Entities, e => e.Origin.Handle == RawField<ulong>.Stored(0xA));
        var unknown = Assert.Single(document.Entities.Where(e => e.Origin.SourceType == "UNFAMILIAR_GRAPHIC"));
        Assert.Equal(RawField<ulong>.Stored(0xC), unknown.Origin.Handle);
        Assert.Equal(RawSupport.Incomplete, unknown.Support);
        Assert.Contains(result.Diagnostics, d => d.Scope.Entity == unknown.Id && d.Impact == CadImpact.ContourCompletenessUncertain);
    }

    [Fact]
    public void BadNumericInputDoesNotBecomeAUsableZeroAndItsNeighborSurvives()
    {
        var broken = Line("B").Replace("11\n4", "11\nnot-a-number", StringComparison.Ordinal);
        var result = Read(Legacy(Line("A") + broken));
        var document = Assert.IsType<RawCadDocument>(result.Document);
        Assert.Equal(CadReadStatus.Partial, result.Status);
        Assert.Single(document.Entities.Select(e => e.Geometry).OfType<RawLine>());
        var rejected = Assert.Single(document.Entities.Where(e => e.Origin.Handle == RawField<ulong>.Stored(0xB)));
        Assert.Equal(RawSupport.Incomplete, rejected.Support);
        Assert.IsType<RawUnsupported>(rejected.Geometry);
        Assert.Contains(result.Diagnostics, d => d.Code == CadDiagnosticCode.InvalidField && d.Scope.Entity == rejected.Id &&
            d.Scope.Field == "DXF group 11");
    }

    [Fact]
    public void ArraysMissingReferencesAndAnExternalReferenceRemainExplicit()
    {
        string blocks = Block("A", Insert("B")) + Block("B", Insert("A")) + Block("EXTERNAL", "", flags: 4, path: "unopened.dwg");
        var result = Read(Legacy(Insert("A", 2, 3) + Insert("MISSING") + Insert("EXTERNAL"), blocks));
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var model = Assert.Single(document.Blocks.Where(b => b.Kind == RawBlockKind.ModelSpace));
        var inserts = document.Entities.Where(e => e.Block == model.Id).Select(e => e.Geometry).OfType<RawInsert>().ToArray();
        Assert.Equal(3, inserts.Length);
        Assert.Equal((2, 3, 7d, 5d), (inserts[0].Rows, inserts[0].Columns, inserts[0].RowSpacing, inserts[0].ColumnSpacing));
        Assert.Equal(RawReferenceStatus.Resolved, inserts[0].Reference.Status);
        Assert.Equal(RawReferenceStatus.Missing, inserts[1].Reference.Status);
        Assert.Equal(RawReferenceStatus.External, inserts[2].Reference.Status);
        Assert.Equal(2, result.Diagnostics.Count(d => d.Code == CadDiagnosticCode.CyclicReference));
        Assert.Contains(document.Blocks, b => b.Name == "EXTERNAL" && b.ExternalPath == "unopened.dwg");
        Assert.Equal(CadReadStatus.Partial, result.Status);
    }

    [Fact]
    public void DuplicateBlockDefinitionsDoNotResolveAnInsertToAnArbitraryTarget()
    {
        string blocks = Block("SAME", Line("A")) + Block("SAME", Line("B"));
        var result = Read(Legacy(Insert("SAME"), blocks));
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var entity = Assert.Single(document.Entities.Where(e => e.Geometry is RawInsert));
        var insert = Assert.IsType<RawInsert>(entity.Geometry);
        Assert.Equal(RawReferenceStatus.Ambiguous, insert.Reference.Status);
        Assert.Null(insert.Reference.Target);
        Assert.Contains(result.Diagnostics, d => d.Code == CadDiagnosticCode.AmbiguousReference && d.Scope.Entity == entity.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LegacyInsertArrayFieldsSurviveWhateverOrderTheReaderSwitchesItsSubclass(bool binary)
    {
        // ACadSharp 3.8.60 resolves pre-R13 groups through a subclass derived from the row and column counts decoded so far
        // and dropped every array group after the first count above one without a diagnostic.
        string body = ArrayInsert("A", rows: 2, columns: 3, columnSpacing: 5, rowSpacing: 7) +
            ArrayInsert("A", rows: 4, columns: 1, columnSpacing: 0, rowSpacing: 9) +
            ArrayInsert("A", rows: 1, columns: 4, columnSpacing: 6, rowSpacing: 0) +
            ArrayInsert("A", rows: 1, columns: 1, columnSpacing: 0, rowSpacing: 0);
        var result = Read(Legacy(body), binary);
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var inserts = document.Entities.Select(e => e.Geometry).OfType<RawInsert>().ToArray();
        Assert.Equal(
            new[] { (2, 3, 7d, 5d), (4, 1, 9d, 0d), (1, 4, 0d, 6d), (1, 1, 0d, 0d) },
            inserts.Select(i => (i.Rows, i.Columns, i.RowSpacing, i.ColumnSpacing)).ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LegacyLinearDimensionKeepsItsExtensionPointsAndOtherKindsAreUnchanged(bool binary)
    {
        // ACadSharp 3.8.60 looked for groups 13 and 14 of a pre-R13 rotated dimension in the wrong subclass and dropped them.
        string body = LegacyDimension(0, "*D1", (1.5, 2.5), (11.5, 2.75), "50\n15\n") +
            LegacyDimension(1, "*D2", (1.25, 12.5), (11.25, 12.75), "");
        var result = Read(Legacy(body), binary);
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var dimensions = document.Entities.Select(e => e.Geometry).OfType<RawDimension>().ToArray();
        Assert.Equal(new[] { RawDimensionKind.Linear, RawDimensionKind.Aligned }, dimensions.Select(d => d.Kind).ToArray());
        Assert.Equal(new[] { (1.5, 2.5), (11.5, 2.75) },
            dimensions[0].ReferencePoints.Select(p => (p.Location.Point.X, p.Location.Point.Y)).ToArray());
        Assert.Equal(new[] { (1.25, 12.5), (11.25, 12.75) },
            dimensions[1].ReferencePoints.Select(p => (p.Location.Point.X, p.Location.Point.Y)).ToArray());
        Assert.Equal(RawDimensionPointRole.First, dimensions[0].ReferencePoints[0].Role);
        Assert.Equal(RawDimensionPointRole.Second, dimensions[0].ReferencePoints[1].Role);
    }

    [Theory]
    [InlineData("70\n2\n70\n3\n")]
    [InlineData("71\n2\n71\n3\n")]
    [InlineData("44\n1\n44\n2\n")]
    [InlineData("45\n1\n45\n2\n")]
    public void RepeatedLegacyInsertArrayGroupsAreAmbiguousAndReported(string group)
    {
        string body = "0\nINSERT\n8\n0\n2\nA\n10\n0\n20\n0\n30\n0\n" + group + Line();
        var result = Read(Legacy(body));
        var document = Assert.IsType<RawCadDocument>(result.Document);
        Assert.Contains(document.Entities, e => e.Geometry is RawUnsupported && e.Support == RawSupport.Incomplete);
        Assert.Contains(result.Diagnostics, d => d.Code == CadDiagnosticCode.InvalidField && d.Impact == CadImpact.GeometryUnavailable);
        Assert.Equal(CadReadStatus.Partial, result.Status);
        Assert.Single(document.Entities.Select(e => e.Geometry).OfType<RawLine>(), l => l.Start.X == 1);
    }

    [Fact]
    public void DimensionMeasurementUsesCommonFieldScopeAndPreservesStoredNumber()
    {
        string original = Dev79Text("01-transform.dxf");
        const string marker = "  1\noverride\n";
        Assert.Contains(marker, original);
        string changed = original.Replace(marker, marker + " 42\n17.25\n102\n{TEST\n 42\n99.5\n102\n}\n", StringComparison.Ordinal);
        var result = Read(changed);
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var dim = Assert.Single(document.Entities.Select(e => e.Geometry).OfType<RawDimension>());
        Assert.Equal(RawField<double>.Stored(17.25), dim.StoredMeasurement);
        Assert.Equal(RawField<string>.Stored("override"), dim.TextOverride);
    }

    [Fact]
    public void DimensionTextRetainsTheDeclaredLegacyCodePage()
    {
        string original = Dev79Text("02-inch-R2000.dxf");
        const string marker = "  1\n<>\n";
        string changed = original.Replace(marker, "  1\nréférence\n", StringComparison.Ordinal);
        Assert.NotEqual(original, changed);
        var result = CadReaders.CreateDefault().Read(new MemoryStream(Encoding.Latin1.GetBytes(changed)),
            CadFormat.Dxf, TestContext.Current.CancellationToken);
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var dimension = Assert.Single(document.Entities.Select(e => e.Geometry).OfType<RawDimension>());
        Assert.Equal(RawField<string>.Stored("référence"), dimension.TextOverride);
    }

    [Fact]
    public void BoundsOversizedTokensBeforeTheyReachTheReader()
    {
        string record = "0\nTEXT\n8\n0\n1\n" + new string('A', 1024 * 1024 + 1) + "\n";
        var result = Read(Legacy(record));
        Assert.Equal(CadReadStatus.Failed, result.Status);
        Assert.Null(result.Document);
        Assert.Contains(result.Diagnostics, d => d.Code == CadDiagnosticCode.ResourceLimit && d.Step == CadReadStep.Format);
    }

    [Fact]
    public void DiagnosticLimitRetainsTheDocumentAndSummarizesLostScope()
    {
        string graphics = string.Concat(Enumerable.Repeat("0\nUNFAMILIAR_GRAPHIC\n8\n0\n", 1_100));
        var result = Read(Legacy(graphics));
        Assert.Equal(CadReadStatus.Partial, result.Status);
        Assert.Equal(1_100, Assert.IsType<RawCadDocument>(result.Document).Entities.Length);
        Assert.Equal(1_024, result.Diagnostics.Length);
        var summary = Assert.Single(result.Diagnostics.Where(d => d.Code == CadDiagnosticCode.DiagnosticsOmitted));
        Assert.Equal(CadImpact.ContourCompletenessUncertain, summary.Impact);
        Assert.Equal(default, summary.Scope);
    }

    [Fact]
    public void MissingRequiredCoordinateDoesNotBecomeAUsableZero()
    {
        string drawing = Legacy(Line("B").Replace("11\n4\n", "", StringComparison.Ordinal));
        var result = Read(drawing);
        Assert.Equal(CadReadStatus.Partial, result.Status);
        var entity = Assert.Single(Assert.IsType<RawCadDocument>(result.Document).Entities);
        Assert.IsType<RawUnsupported>(entity.Geometry);
        Assert.Null(entity.Location);
        Assert.Contains(result.Diagnostics, d => d.Scope.Entity == entity.Id && d.Scope.Field == "DXF group 11");
    }

    [Theory]
    [InlineData(0, true, RawReferenceStatus.Resolved)]
    [InlineData(4, true, RawReferenceStatus.External)]
    [InlineData(8, false, RawReferenceStatus.External)]
    [InlineData(16, false, RawReferenceStatus.External)]
    [InlineData(0, false, RawReferenceStatus.Ambiguous)]
    public void BlockPathIsProvenanceAndFlagsDetermineExternalReferences(
        int flags, bool hasLocalContents, RawReferenceStatus expected)
    {
        const string path = "source/past-export.dwg";
        var result = Read(Legacy(Insert("PART"), Block("PART", hasLocalContents ? Line("A") : "", flags, path)));
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var block = Assert.Single(document.Blocks.Where(b => b.Name == "PART"));
        Assert.Equal(path, block.ExternalPath);
        var insert = Assert.Single(document.Entities.Select(e => e.Geometry).OfType<RawInsert>());
        Assert.Equal(expected, insert.Reference.Status);
        Assert.Equal(expected == RawReferenceStatus.Ambiguous ? (RawBlockId?)null : block.Id, insert.Reference.Target);
    }

    [Theory]
    [InlineData(false, "lw-missing")]
    [InlineData(true, "lw-missing")]
    [InlineData(false, "lw-count")]
    [InlineData(true, "lw-count")]
    [InlineData(false, "lw-duplicate")]
    [InlineData(true, "lw-duplicate")]
    [InlineData(false, "lw-wrong-context")]
    [InlineData(true, "lw-wrong-context")]
    [InlineData(false, "lw-count-missing")]
    [InlineData(true, "lw-count-missing")]
    [InlineData(false, "spline-count")]
    [InlineData(true, "spline-count")]
    [InlineData(false, "spline-missing")]
    [InlineData(true, "spline-missing")]
    [InlineData(false, "spline-orphan")]
    [InlineData(true, "spline-orphan")]
    [InlineData(false, "spline-duplicate")]
    [InlineData(true, "spline-duplicate")]
    [InlineData(false, "spline-fit-missing")]
    [InlineData(true, "spline-fit-missing")]
    [InlineData(false, "spline-knot-count")]
    [InlineData(true, "spline-knot-count")]
    [InlineData(false, "spline-weight-count")]
    [InlineData(true, "spline-weight-count")]
    public void InvalidRepeatedGeometryIsIncompleteAndTheAdjacentLineSurvives(bool binary, string defect)
    {
        string entity = defect.StartsWith("lw", StringComparison.Ordinal) ? Light : Spline;
        entity = defect switch
        {
            "lw-missing" => entity.Replace("20\n7\n", ""),
            "lw-count" => entity.Replace("90\n2", "90\n3"),
            "lw-wrong-context" => entity.Replace("20\n7", "100\nAcDbEntity\n20\n7"),
            "lw-count-missing" => entity.Replace("90\n2\n", ""),
            "lw-duplicate" => entity.Replace("20\n7", "20\n7\n20\n8"),
            "spline-count" => entity.Replace("73\n2", "73\n3"),
            "spline-missing" => entity.Replace("30\n7\n", ""),
            "spline-duplicate" => entity.Replace("30\n7", "30\n7\n30\n8"),
            "spline-orphan" => entity.Replace("10\n1\n", ""),
            "spline-fit-missing" => entity.Replace("74\n0", "74\n1") + "11\n2\n21\n3\n",
            "spline-knot-count" => entity.Replace("72\n4", "72\n5"),
            "spline-weight-count" => entity.Replace("70\n0", "70\n4") + "41\n0.5\n",
            _ => throw new InvalidOperationException(defect),
        };
        var result = Modern(entity, binary);
        Assert.Equal(CadReadStatus.Partial, result.Status);
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var broken = Assert.Single(document.Entities.Where(e => e.Origin.SourceType == (defect.StartsWith("lw", StringComparison.Ordinal) ? "LWPOLYLINE" : "SPLINE")));
        Assert.Equal(RawSupport.Incomplete, broken.Support);
        Assert.Contains(result.Diagnostics, d => d.Scope.Entity == broken.Id && d.Impact == CadImpact.GeometryUnavailable);
        Assert.Contains(document.Entities, e => e.Geometry is RawLine && e.Origin.Handle.Value == 0xFFE);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ValidRepeatedGeometryPreservesExplicitZeroAndOmittedUnitWeights(bool binary)
    {
        var result = Modern(Light + Spline.Replace("70\n0", "70\n4").Replace("5\nFFF", "5\nFFD"), binary);
        var doc = Assert.IsType<RawCadDocument>(result.Document);
        var light = Assert.Single(doc.Entities.Where(e => e.Geometry is RawPolyline));
        Assert.Equal(RawSupport.Extracted, light.Support);
        Assert.Equal(0d, Assert.IsType<RawPolyline>(light.Geometry).Vertices[0].Point.Y);
        var spline = Assert.Single(doc.Entities.Where(e => e.Geometry is RawSpline));
        Assert.Equal(RawSupport.Extracted, spline.Support);
        Assert.Equal(RawPresence.Default, Assert.IsType<RawSpline>(spline.Geometry).Weights.Presence);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Legacy2dVertexAllowsOmittedZButRequiresY(bool binary, bool missingY)
    {
        string body = "0\nPOLYLINE\n8\n0\n66\n1\n10\n0\n20\n0\n30\n4\n70\n0\n" +
            "0\nVERTEX\n8\n0\n10\n1\n" + (missingY ? "" : "20\n0\n") +
            "0\nVERTEX\n8\n0\n10\n2\n20\n3\n0\nSEQEND\n8\n0\n" + Line("B");
        var result = Read(Legacy(body), binary);
        var doc = Assert.IsType<RawCadDocument>(result.Document);
        var poly = Assert.Single(doc.Entities.Where(e => e.Origin.SourceType == "POLYLINE"));
        Assert.Equal(missingY ? RawSupport.Incomplete : RawSupport.Extracted, poly.Support);
        Assert.Contains(doc.Entities, e => e.Geometry is RawLine);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StoredDxfEllipseRatioOfOneRemainsVerifiedGeometry(bool binary)
    {
        // Unlike the DWG reader result, the DXF source states the stored ratio, so a 1 is not ambiguous.
        const string ellipse = "0\nELLIPSE\n5\nFFF\n100\nAcDbEntity\n8\n0\n100\nAcDbEllipse\n" +
            "10\n0\n20\n0\n30\n0\n11\n5\n21\n0\n31\n0\n40\n1\n41\n0\n42\n6.283185307179586\n";
        var result = Modern(ellipse, binary);
        var document = Assert.IsType<RawCadDocument>(result.Document);
        var entity = Assert.Single(document.Entities.Where(e => e.Geometry is RawEllipse));
        Assert.Equal(1, ((RawEllipse)entity.Geometry).Ratio);
        Assert.Equal(RawSupport.Extracted, entity.Support);
        Assert.DoesNotContain(result.Diagnostics, d => d.Scope.Entity == entity.Id || d.Scope.Field == "Ratio");
    }

    private const string Light = "0\nLWPOLYLINE\n5\nFFF\n100\nAcDbEntity\n8\n0\n100\nAcDbPolyline\n90\n2\n70\n0\n10\n1\n20\n0\n10\n4\n20\n7\n";
    private const string Spline = "0\nSPLINE\n5\nFFF\n100\nAcDbEntity\n8\n0\n100\nAcDbSpline\n70\n0\n71\n1\n72\n4\n73\n2\n74\n0\n40\n0\n40\n0\n40\n1\n40\n1\n10\n1\n20\n0\n30\n7\n10\n2\n20\n3\n30\n0\n";

    private static CadReadResult Modern(string body, bool binary)
    {
        string text = Legacy(body + CadImportTestDrawing.ModernLine(1, 2, 4, 5, "FFE"))["999\nFixture\n".Length..]
            .Replace("AC1009", "AC1015", StringComparison.Ordinal);
        return CadReaders.CreateDefault().Read(new MemoryStream(binary ? Binary(text, legacy: false) : Encoding.ASCII.GetBytes(text)),
            CadFormat.Dxf, TestContext.Current.CancellationToken);
    }

    private static string Dev79Text(string file) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "CadImport", "DEV-79", file))
            .ReplaceLineEndings("\n");

    private static CadReadResult Read(string text, bool binary = false) => CadReaders.CreateDefault().Read(
        new MemoryStream(binary ? Binary(text, legacy: true) : Encoding.ASCII.GetBytes(text)), CadFormat.Dxf,
        TestContext.Current.CancellationToken);

    private static string Legacy(string body, string blocks = "", int? units = null) =>
        "999\nFixture\n0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n" +
        (units is { } unit ? FormattableString.Invariant($"9\n$INSUNITS\n70\n{unit}\n") : "") +
        "0\nENDSEC\n0\nSECTION\n2\nBLOCKS\n" + blocks + "0\nENDSEC\n0\nSECTION\n2\nENTITIES\n" + body + "0\nENDSEC\n0\nEOF\n";

    private static string Line(string? handle = null) => $"0\nLINE\n{(handle is null ? "" : $"5\n{handle}\n")}" +
        "8\n0\n10\n1\n20\n2\n30\n3\n11\n4\n21\n5\n31\n6\n";

    private static string Block(string name, string body, int flags = 0, string path = "") =>
        FormattableString.Invariant($"0\nBLOCK\n8\n0\n2\n{name}\n70\n{flags}\n10\n0\n20\n0\n30\n0\n3\n{name}\n1\n{path}\n") +
        body + "0\nENDBLK\n8\n0\n";

    private static string Insert(string name, int rows = 1, int columns = 1) =>
        FormattableString.Invariant($"0\nINSERT\n8\n0\n2\n{name}\n10\n0\n20\n0\n30\n0\n70\n{columns}\n71\n{rows}\n44\n5\n45\n7\n");

    private static string ArrayInsert(string name, int rows, int columns, double columnSpacing, double rowSpacing) =>
        FormattableString.Invariant($"0\nINSERT\n8\n0\n2\n{name}\n10\n0\n20\n0\n30\n0\n70\n{columns}\n71\n{rows}\n44\n{columnSpacing}\n45\n{rowSpacing}\n");

    private static string LegacyDimension(int flags, string block, (double X, double Y) first, (double X, double Y) second, string extra) =>
        FormattableString.Invariant($"0\nDIMENSION\n8\n0\n2\n{block}\n10\n10\n20\n5\n30\n0\n11\n5\n21\n6\n31\n0\n70\n{flags}\n") +
        FormattableString.Invariant($"13\n{first.X}\n23\n{first.Y}\n33\n0\n14\n{second.X}\n24\n{second.Y}\n34\n0\n") + extra;

    internal static byte[] Binary(string drawing, bool legacy)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write("AutoCAD Binary DXF\r\n\u001a\0"u8);
        using var pairs = new StringReader(drawing);
        while (pairs.ReadLine() is { } codeText && pairs.ReadLine() is { } value)
        {
            short code = short.Parse(codeText, CultureInfo.InvariantCulture);
            if (!legacy)
                writer.Write(code);
            else if (code >= 255)
            {
                writer.Write((byte)255);
                writer.Write(code);
            }
            else
                writer.Write((byte)code);

            switch (code)
            {
                case 0 or 1 or 2 or 3 or 4 or 5 or 6 or 8 or 9 or 100 or 102 or 330 or 340 or 350 or 360 or 999:
                    writer.Write(Encoding.ASCII.GetBytes(value));
                    writer.Write((byte)0);
                    break;
                case 10 or 11 or 13 or 14 or 20 or 21 or 23 or 24 or 30 or 31 or 33 or 34 or 38 or 39 or 40 or 41 or 42 or 43 or 44
                    or 45 or 50 or 51 or 210 or 220 or 230:
                    writer.Write(double.Parse(value, CultureInfo.InvariantCulture));
                    break;
                case 62 or 66 or 70 or 71 or 72 or 73 or 74 or 280 or 281:
                    writer.Write(short.Parse(value, CultureInfo.InvariantCulture));
                    break;
                case 90:
                    writer.Write(int.Parse(value, CultureInfo.InvariantCulture));
                    break;
                default:
                    throw new InvalidOperationException($"Unexpected group in the synthetic fixture: {code}");
            }
        }
        writer.Flush();
        return stream.ToArray();
    }
}
