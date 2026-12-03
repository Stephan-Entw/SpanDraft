using SpanDraft.Import;
using SpanDraft.Import.Placement;
using Xunit;
using Source = SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

public sealed class CadPlacementExpansionTests
{
    [Fact]
    public void NestedInsertsComposeBasePointScaleRotationAndInsertion()
    {
        var document = Read(CadImportTestDrawing.Legacy(
            Insert("OUTER", "10\n100\n20\n200\n30\n0\n"),
            Block("INNER", 1, 1, CadImportTestDrawing.Line(1, 1, 2, 1)) +
            Block("OUTER", 0, 0, Insert("INNER", "10\n10\n20\n0\n30\n0\n41\n2\n50\n90\n"))));

        var result = CadPlacement.Place(document, TestContext.Current.CancellationToken);

        Assert.Equal(CadPlacementStatus.Complete, result.Status);
        var line = Assert.IsType<PlacedLine>(Assert.Single(result.Curves));
        AssertPoint(110, 200, 0, line.Start);
        AssertPoint(110, 202, 0, line.End);
        Assert.Equal(2, line.Id.Path.Length);
        Assert.All(line.Id.Path, step => Assert.Equal((0, 0), (step.Row, step.Column)));
        Assert.Equal(result.Entities[0].Id.Entity, line.Id.Path[0].Insert);
        Assert.Equal(result.Entities[1].Id.Entity, line.Id.Path[1].Insert);
        Assert.Equal(new[] { PlacedEntityState.Expanded, PlacedEntityState.Expanded, PlacedEntityState.Curves },
            result.Entities.Select(e => e.State));
    }

    [Fact]
    public void ArrayCellsAreOrderedAndOffsetByTheRotatedUnscaledGrid()
    {
        var document = Read(CadImportTestDrawing.Legacy(
            Insert("CELL", "10\n0\n20\n0\n30\n0\n41\n5\n42\n5\n43\n5\n50\n90\n70\n3\n71\n2\n44\n10\n45\n100\n"),
            Block("CELL", 0, 0, CadImportTestDrawing.Line(0, 0, 1, 0))));

        var result = CadPlacement.Place(document, TestContext.Current.CancellationToken);

        Assert.Equal(CadPlacementStatus.Complete, result.Status);
        var lines = result.Curves.Cast<PlacedLine>().ToArray();
        Assert.Equal(new[] { (0, 0), (0, 1), (0, 2), (1, 0), (1, 1), (1, 2) },
            lines.Select(l => (l.Id.Path[0].Row, l.Id.Path[0].Column)));
        Assert.Equal(6, lines.Select(l => l.Id).Distinct().Count());
        foreach (var line in lines)
        {
            var cell = line.Id.Path[0];
            // Offset (column * 10, row * 100) turned by 90 degrees; the line itself is scaled by five.
            AssertPoint(-100 * cell.Row, 10 * cell.Column, 0, line.Start);
            AssertPoint(-100 * cell.Row, 10 * cell.Column + 5, 0, line.End);
        }
    }

    [Fact]
    public void ZeroSpacingKeepsEveryDeclaredInstance()
    {
        // SpanDraft preserves all declared source instances even where they coincide.
        var source = new Source();
        var block = source.Block();
        source.Add(block, Source.Line(0, 0, 1, 0));
        source.Add(source.Model, Source.Insert(block, rows: 2, columns: 3));

        var result = Place(source);

        Assert.Equal(CadPlacementStatus.Complete, result.Status);
        Assert.Equal(6, result.Curves.Length);
        Assert.Equal(6, result.Curves.Select(c => c.Id).Distinct().Count());
        Assert.Single(result.Curves.Cast<PlacedLine>().Select(l => (l.Start, l.End)).Distinct());
    }

    [Fact]
    public void RepeatedPlacementIsBitwiseIdentical()
    {
        var text = CadImportTestDrawing.Legacy(
            Insert("CELL", "10\n0.1\n20\n0.7\n30\n0.3\n41\n-1.7\n50\n33.3\n70\n2\n71\n2\n44\n0.9\n45\n1.1\n210\n0.2\n220\n0.3\n230\n0.9\n"),
            Block("CELL", 0.4, 0.2, CadImportTestDrawing.Line(0.1, 0.2, 1.3, 2.9)));

        var first = CadPlacement.Place(Read(text), TestContext.Current.CancellationToken);
        var second = CadPlacement.Place(Read(text), TestContext.Current.CancellationToken);

        Assert.Equal(4, first.Curves.Length);
        Assert.Equal(first.Curves.Select(Bits), second.Curves.Select(Bits));
        Assert.Equal(first.Entities.Select(e => e.Id), second.Entities.Select(e => e.Id));

        static (ImportEntityId, long, long, long, long, long, long) Bits(PlacedCurve curve)
        {
            var line = Assert.IsType<PlacedLine>(curve);
            return (line.Id, Bit(line.Start.X), Bit(line.Start.Y), Bit(line.Start.Z),
                Bit(line.End.X), Bit(line.End.Y), Bit(line.End.Z));
        }

        static long Bit(double value) => BitConverter.DoubleToInt64Bits(value);
    }

    [Fact]
    public void ModelSpaceGeometryKeepsItsStoredCoordinates()
    {
        var source = new Source();
        source.Add(source.Model, Source.Line(0.1, -0.0, 1e-300, 3.3, 7.7, -2.2));

        var line = Assert.IsType<PlacedLine>(Assert.Single(Place(source).Curves));

        Assert.Equal(new PlacedPoint(0.1, -0.0, 7.7), line.Start);
        Assert.True(double.IsNegative(line.Start.Y));
        Assert.Equal(new PlacedPoint(1e-300, 3.3, -2.2), line.End);
    }

    [Theory]
    [InlineData(RawReferenceStatus.Missing)]
    [InlineData(RawReferenceStatus.Ambiguous)]
    [InlineData(RawReferenceStatus.External)]
    [InlineData(RawReferenceStatus.Unsupported)]
    [InlineData(RawReferenceStatus.Cyclic)]
    public void OnlyResolvedReferencesAreExpanded(RawReferenceStatus status)
    {
        var source = new Source();
        var block = source.Block();
        source.Add(block, Source.Line(0, 0, 1, 0));
        var insert = source.Add(source.Model, Source.Insert(block, status: status));

        var result = Place(source);

        AssertRefused(result, insert, CadPlacementIssue.UnresolvedReference);
        Assert.Equal(CadPlacementCategory.Reference, result.Diagnostics[0].Category);
    }

    [Fact]
    public void ReferencesToSpacesOrUnknownBlocksAreNotExpanded()
    {
        var source = new Source();
        var paper = source.Block(RawBlockKind.PaperSpace);
        var toSpace = source.Add(source.Model, Source.Insert(paper));
        var toNothing = source.Add(source.Model, Source.Insert(new RawBlockId(99)));

        var result = Place(source);

        Assert.Equal(new ImportEntityId[] { new(toSpace), new(toNothing) },
            result.Diagnostics.Select(d => d.Subject!.Value));
        Assert.All(result.Diagnostics, d => Assert.Equal(CadPlacementIssue.UnresolvedReference, d.Issue));
    }

    [Fact]
    public void ACycleThatClaimsToBeResolvedIsRejectedOnTheActivePath()
    {
        var source = new Source();
        var first = source.Block();
        var second = source.Block();
        source.Add(first, Source.Line(0, 0, 1, 0));
        source.Add(first, Source.Insert(second));
        var back = source.Add(second, Source.Insert(first));
        source.Add(source.Model, Source.Insert(first));

        var result = Place(source);

        Assert.Equal(CadPlacementStatus.Partial, result.Status);
        Assert.Single(result.Curves);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(CadPlacementIssue.UnresolvedReference, diagnostic.Issue);
        Assert.Equal(back, diagnostic.Subject!.Value.Entity);
        Assert.Equal(2, diagnostic.Subject.Value.Path.Length);
    }

    [Fact]
    public void AReadDrawingWithACyclicBlockIsNotExpanded()
    {
        var document = Read(CadImportTestDrawing.Legacy(
            Insert("LOOP", "10\n0\n20\n0\n30\n0\n"),
            Block("LOOP", 0, 0, CadImportTestDrawing.Line(0, 0, 1, 0) + Insert("LOOP", "10\n1\n20\n0\n30\n0\n"))));

        var result = CadPlacement.Place(document, TestContext.Current.CancellationToken);

        Assert.Equal(CadPlacementStatus.Partial, result.Status);
        Assert.Contains(result.Diagnostics, d => d.Issue == CadPlacementIssue.UnresolvedReference);
        Assert.True(result.Curves.Length <= 1);
    }

    [Fact]
    public void IncompleteSourceGeometryNeverBecomesAVerifiedCurve()
    {
        var source = new Source();
        var incomplete = source.Add(source.Model, Source.Line(0, 0, 1, 0), RawSupport.Incomplete);
        var unsupported = source.Add(source.Model, Source.Line(0, 1, 1, 1), RawSupport.Unsupported);
        var diagnosed = source.Add(source.Model, Source.Line(0, 2, 1, 2));
        source.Lose(diagnosed, CadImpact.GeometryUnavailable);
        var noted = source.Add(source.Model, Source.Line(0, 3, 1, 3));
        source.Lose(noted, CadImpact.OptionalInformation);

        var result = Place(source);

        Assert.Equal(noted, Assert.Single(result.Curves).Id.Entity);
        Assert.Equal(new[] { incomplete, unsupported, diagnosed }, result.Diagnostics.Select(d => d.Subject!.Value.Entity));
        Assert.All(result.Diagnostics, d => Assert.Equal(CadPlacementCategory.SourceLoss, d.Category));
        Assert.Equal(new[] { PlacedEntityState.Unavailable, PlacedEntityState.Unavailable,
            PlacedEntityState.Unavailable, PlacedEntityState.Curves }, result.Entities.Select(e => e.State));
    }

    [Theory]
    [InlineData("12-acadsharp-zero-scale-x-R14.dwg")]
    [InlineData("13-acadsharp-zero-scale-y-R14.dwg")]
    [InlineData("14-acadsharp-zero-scale-z-R14.dwg")]
    public void IncompleteDwgInsertsAreNotExpanded(string fixture)
    {
        var document = ReadFile(fixture, CadFormat.Dwg);

        var result = CadPlacement.Place(document, TestContext.Current.CancellationToken);

        Assert.Equal(CadPlacementStatus.Partial, result.Status);
        Assert.Empty(result.Curves);
        var insert = Assert.Single(result.Entities.Where(e => e.Source.Geometry is not RawLine &&
            e.State == PlacedEntityState.Unavailable));
        Assert.Contains(result.Diagnostics, d => d.Subject == insert.Id &&
            d.Issue == CadPlacementIssue.SourceGeometryUnavailable);
    }

    [Fact]
    public void NonDrawingRolesArePreservedWithoutCurves()
    {
        var source = new Source();
        source.Add(source.Model, Source.Line(0, 0, 1, 0), role: RawEntityRole.AttributeDefinition);

        var result = Place(source);

        Assert.Equal(CadPlacementStatus.Complete, result.Status);
        Assert.Empty(result.Curves);
        Assert.Equal(PlacedEntityState.Deferred, Assert.Single(result.Entities).State);
    }

    [Fact]
    public void ModelSpaceComesBeforePaperSpaceAndUnownedGraphicsAreOnlyReported()
    {
        var source = new Source();
        var unassigned = source.Block(RawBlockKind.Unassigned);
        var paper = source.Block(RawBlockKind.PaperSpace);
        var picture = source.Block(RawBlockKind.DimensionPicture);
        var definition = source.Block();
        var lost = source.Add(unassigned, Source.Line(0, 0, 1, 0));
        var sheet = source.Add(paper, Source.Line(0, 1, 1, 1));
        source.Add(picture, Source.Line(0, 2, 1, 2), role: RawEntityRole.DimensionPicture);
        source.Add(definition, Source.Line(0, 3, 1, 3));
        var model = source.Add(source.Model, Source.Line(0, 4, 1, 4));

        var result = Place(source);

        Assert.Equal(new[] { model, sheet }, result.Curves.Select(c => c.Id.Entity));
        Assert.Equal(new[] { source.Model, paper }, result.Entities.Select(e => e.Space));
        Assert.Equal(lost, Assert.Single(result.Diagnostics).Subject!.Value.Entity);
    }

    [Fact]
    public void OneClippedInsertIsDiagnosedOnceAndDescendantsKeepTheClip()
    {
        var source = new Source();
        var leaf = source.Block();
        source.Add(leaf, Source.Line(0, 0, 1, 0));
        source.Add(leaf, Source.Line(0, 1, 1, 1));
        var middle = source.Block();
        var inner = source.Add(middle, Source.Insert(leaf, clip: Source.Clip()));
        var outer = source.Add(source.Model, Source.Insert(middle, columns: 2, columnSpacing: 10, clip: Source.Clip()));
        source.Add(source.Model, Source.Line(5, 5, 6, 5));

        var result = Place(source);

        var clips = result.Diagnostics;
        Assert.All(clips, d => Assert.Equal(CadPlacementIssue.UnresolvedClip, d.Issue));
        Assert.Equal(new[] { outer, inner, inner }, clips.Select(d => d.Subject!.Value.Entity));
        Assert.Equal(3, clips.Select(d => d.Subject).Distinct().Count());
        var clipped = result.Curves.Where(c => c.Id.Path.Length == 2).ToArray();
        Assert.Equal(4, clipped.Length);
        Assert.All(clipped, c =>
        {
            Assert.Equal(new[] { outer, inner }, c.Entity.Clips.Select(x => x.Insert.Entity));
            Assert.Equal(c.Id.Path.AsSpan().ToArray(), c.Entity.Clips.Select(x => x.Cell).ToArray());
        });
        Assert.Empty(result.Curves[^1].Entity.Clips);
        Assert.Equal(10, clipped[^1].Entity.Clips[0].BlockPlacement.Translation.X);
    }

    [Fact]
    public void AReadClippedInsertKeepsItsAssociation()
    {
        var document = ReadFile("structure.dxf", CadFormat.Dxf);
        var clipped = document.Entities.Single(e => e.LayerName == "CLIP" && e.Geometry is RawInsert);

        var result = CadPlacement.Place(document, TestContext.Current.CancellationToken);

        var instance = result.Entities.Single(e => e.Id.Entity == clipped.Id);
        Assert.Single(result.Diagnostics, d => d.Issue == CadPlacementIssue.UnresolvedClip && d.Subject == instance.Id);
        var descendants = result.Entities.Where(e => e.Id.Path.Any(p => p.Insert == clipped.Id)).ToArray();
        Assert.NotEmpty(descendants);
        Assert.All(descendants, d => Assert.Contains(d.Clips, c => c.Insert == instance.Id));
    }

    [Fact]
    public void UnusableInsertDataIsRefusedWithASpecificIssue()
    {
        var source = new Source();
        var block = source.Block();
        source.Add(block, Source.Line(0, 0, 1, 0));
        var baseless = source.Block(basePresence: RawPresence.Unavailable);
        var cases = new (RawInsert Insert, CadPlacementIssue Issue)[]
        {
            (Source.Insert(block, scale: new(0, 1, 1)), CadPlacementIssue.InvalidInsert),
            (Source.Insert(block, scale: new(1, double.NaN, 1)), CadPlacementIssue.InvalidInsert),
            (Source.Insert(block, at: new(double.PositiveInfinity, 0, 0)), CadPlacementIssue.InvalidInsert),
            (Source.Insert(block, rotation: 90, unit: RawAngleUnit.Degrees), CadPlacementIssue.UnsupportedAngle),
            (Source.Insert(block, rotation: 2e6), CadPlacementIssue.UnsupportedAngle),
            (Source.Insert(block, rotation: double.NaN), CadPlacementIssue.UnsupportedAngle),
            (Source.Insert(block, normal: new(0, 0, 0)), CadPlacementIssue.DegenerateNormal),
            (Source.Insert(block, rows: 0), CadPlacementIssue.InvalidArray),
            (Source.Insert(block, columns: -1), CadPlacementIssue.InvalidArray),
            (Source.Insert(block, columns: 2, columnSpacing: double.NaN), CadPlacementIssue.InvalidArray),
            (Source.Insert(baseless), CadPlacementIssue.UnusableBlockBasePoint),
        };
        var ids = cases.Select(c => source.Add(source.Model, c.Insert)).ToArray();
        var unused = source.Add(source.Model, Source.Insert(block, rowSpacing: double.NaN));

        var result = Place(source);

        Assert.Equal(cases.Select(c => c.Issue), result.Diagnostics.Select(d => d.Issue));
        Assert.Equal(ids, result.Diagnostics.Select(d => d.Subject!.Value.Entity));
        // A spacing that no declared instance uses does not make the array unusable.
        Assert.Equal(unused, Assert.Single(result.Curves).Id.Path[0].Insert);
    }

    [Fact]
    public void AnUnrepresentableCompositionNamesTheFailingCell()
    {
        var source = new Source();
        var leaf = source.Block();
        source.Add(leaf, Source.Line(0, 0, 1, 0));
        var middle = source.Block();
        var inner = source.Add(middle, Source.Insert(leaf, scale: new(1e200, 1, 1)));
        source.Add(source.Model, Source.Insert(middle, scale: new(1e200, 1, 1)));

        var result = Place(source);

        Assert.Empty(result.Curves);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(CadPlacementIssue.NonFiniteResult, diagnostic.Issue);
        Assert.Equal(inner, diagnostic.Subject!.Value.Entity);
        Assert.Equal(inner, diagnostic.Subject.Value.Path[^1].Insert);
        Assert.Equal(PlacedEntityState.Unavailable, result.Entities[^1].State);
    }

    [Fact]
    public void AHugeArrayFailsBeforeIterationWithoutAnyGeometry()
    {
        var source = new Source();
        var block = source.Block();
        source.Add(source.Model, Source.Line(0, 0, 1, 0));
        var insert = source.Add(source.Model, Source.Insert(block, rows: int.MaxValue, columns: int.MaxValue));
        var checkpoints = 0;

        var result = CadPlacement.Place(source.Build(),
            PlacementLimits.Default with { Checkpoint = () => checkpoints++ }, TestContext.Current.CancellationToken);

        AssertAborted(result, CadPlacementStatus.Failed, CadPlacementIssue.ResourceLimit);
        Assert.Equal(insert, result.Diagnostics[0].Subject!.Value.Entity);
        Assert.InRange(checkpoints, 1, 5);
    }

    [Fact]
    public void ExponentialBlockNestingStopsAtTheBudget()
    {
        var source = new Source();
        var block = source.Block();
        for (int i = 0; i < 40; i++)
        {
            var parent = source.Block();
            source.Add(parent, Source.Insert(block));
            source.Add(parent, Source.Insert(block));
            block = parent;
        }
        source.Add(source.Model, Source.Insert(block));

        var result = CadPlacement.Place(source.Build(), new PlacementLimits(1 << 20), TestContext.Current.CancellationToken);

        AssertAborted(result, CadPlacementStatus.Failed, CadPlacementIssue.ResourceLimit);
        Assert.InRange(result.Charged, 0, 1 << 20);
    }

    [Fact]
    public void NestingIsLimitedInDepth()
    {
        Assert.Equal(CadPlacementStatus.Complete, Place(Chain(64)).Status);

        AssertAborted(Place(Chain(65)), CadPlacementStatus.Failed, CadPlacementIssue.ResourceLimit);

        static Source Chain(int depth)
        {
            var source = new Source();
            var block = source.Block();
            source.Add(block, Source.Line(0, 0, 1, 0));
            for (int i = 1; i < depth; i++)
            {
                var parent = source.Block();
                source.Add(parent, Source.Insert(block));
                block = parent;
            }
            source.Add(source.Model, Source.Insert(block));
            return source;
        }
    }

    [Fact]
    public void AnExhaustedBudgetNeverYieldsASubset()
    {
        var document = Grid(rows: 4, columns: 4, lines: 4).Build();
        var complete = CadPlacement.Place(document, TestContext.Current.CancellationToken);
        Assert.Equal(64, complete.Curves.Length);

        var exact = CadPlacement.Place(document, new PlacementLimits(complete.Charged), TestContext.Current.CancellationToken);
        var short_ = CadPlacement.Place(document, new PlacementLimits(complete.Charged - 1), TestContext.Current.CancellationToken);

        Assert.Equal(CadPlacementStatus.Complete, exact.Status);
        AssertAborted(short_, CadPlacementStatus.Failed, CadPlacementIssue.ResourceLimit);
    }

    [Fact]
    public void TheBudgetTracksTheMemoryOfALargePlacement()
    {
        var document = Grid(rows: 100, columns: 100, lines: 20).Build();
        long before = GC.GetAllocatedBytesForCurrentThread();

        var result = CadPlacement.Place(document, TestContext.Current.CancellationToken);

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(200_000, result.Curves.Length);
        // All allocations, including transient builder growth, stay within a small multiple of the charge.
        Assert.InRange(allocated, result.Charged / 2, result.Charged * 4);
    }

    [Fact]
    public void ACancelledTokenYieldsNoGeometry()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var result = CadPlacement.Place(Grid(rows: 2, columns: 2, lines: 2).Build(), cancellation.Token);

        AssertAborted(result, CadPlacementStatus.Cancelled, CadPlacementIssue.Cancelled);
    }

    [Fact]
    public void CancellationIsObservedAtEveryCheckpoint()
    {
        var source = Grid(rows: 2, columns: 3, lines: 2);
        var empty = source.Block();
        source.Add(source.Model, Source.Insert(empty, rows: 3, columns: 3));
        var document = source.Build();
        int total = 0;
        CadPlacement.Place(document, PlacementLimits.Default with { Checkpoint = () => total++ },
            TestContext.Current.CancellationToken);
        // Two inserts, six plus nine cells, twelve block lines, and one check before and after the traversal.
        Assert.Equal(31, total);

        for (int stop = 1; stop <= total; stop++)
        {
            using var cancellation = new CancellationTokenSource();
            int seen = 0;

            var result = CadPlacement.Place(document, PlacementLimits.Default with
            {
                Checkpoint = () =>
                {
                    if (++seen == stop)
                        cancellation.Cancel();
                },
            }, cancellation.Token);

            AssertAborted(result, CadPlacementStatus.Cancelled, CadPlacementIssue.Cancelled);
            Assert.Equal(stop, seen);
        }
    }

    private static Source Grid(int rows, int columns, int lines)
    {
        var source = new Source();
        var block = source.Block();
        for (int i = 0; i < lines; i++)
            source.Add(block, Source.Line(0, i, 1, i));
        source.Add(source.Model, Source.Insert(block, rows: rows, columns: columns, rowSpacing: lines, columnSpacing: 2));
        return source;
    }

    private static CadPlacementResult Place(Source source) =>
        CadPlacement.Place(source.Build(), TestContext.Current.CancellationToken);

    private static string Block(string name, double x, double y, string content) => FormattableString.Invariant(
        $"0\nBLOCK\n8\n0\n2\n{name}\n70\n0\n10\n{x}\n20\n{y}\n30\n0\n3\n{name}\n{content}0\nENDBLK\n8\n0\n");

    private static string Insert(string name, string groups) => $"0\nINSERT\n8\n0\n2\n{name}\n{groups}";

    private static RawCadDocument Read(string text) => Assert.IsType<RawCadDocument>(CadImportTestDrawing.Read(text).Document);

    private static RawCadDocument ReadFile(string name, CadFormat format) => Assert.IsType<RawCadDocument>(
        CadReaders.CreateDefault().Read(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "CadImport", name)),
            format, TestContext.Current.CancellationToken).Document);

    private static void AssertPoint(double x, double y, double z, PlacedPoint actual)
    {
        Assert.Equal(x, actual.X, tolerance: 1e-12);
        Assert.Equal(y, actual.Y, tolerance: 1e-12);
        Assert.Equal(z, actual.Z, tolerance: 1e-12);
    }

    private static void AssertRefused(CadPlacementResult result, RawEntityId entity, CadPlacementIssue issue)
    {
        Assert.Equal(CadPlacementStatus.Partial, result.Status);
        Assert.Empty(result.Curves);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal((issue, (ImportEntityId?)new ImportEntityId(entity)), (diagnostic.Issue, diagnostic.Subject));
        Assert.Equal(PlacedEntityState.Unavailable, Assert.Single(result.Entities).State);
    }

    private static void AssertAborted(CadPlacementResult result, CadPlacementStatus status, CadPlacementIssue issue)
    {
        Assert.Equal(status, result.Status);
        Assert.Empty(result.Entities);
        Assert.Empty(result.Curves);
        Assert.Empty(result.DegenerateCurves);
        Assert.Equal(issue, Assert.Single(result.Diagnostics).Issue);
    }
}
