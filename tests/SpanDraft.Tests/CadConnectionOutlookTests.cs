using System.Collections.Immutable;
using SpanDraft.Engineering;
using SpanDraft.Import;
using Xunit;
using static SpanDraft.Tests.CadPlacementDocument;

namespace SpanDraft.Tests;

/// <summary>What is announced about the connections before a preparation is what the preparation does. Lengths are in mm.</summary>
public sealed class CadConnectionOutlookTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private const double Connection = .02;

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1000, 0)]
    [InlineData(1, 1e6)]     // far from the drawing origin
    public void TheOutlookOfASelectionAgreesWithItsPreparation(double unit, double origin)
    {
        var seen = new Dictionary<string, int>();
        for (int seed = 0; seed < 400; seed++)
        {
            // Polygons whose corners are sometimes open, by gaps on both sides of the limits, with foreign ends near some of
            // them, corners of arcs and splines, and very thin shapes.
            var (random, cuts) = (new Random(seed), new Random(seed + 1000));
            var doc = new CadPlacementDocument();
            for (int ring = 0; ring < 3; ring++)
            {
                bool thin = random.Next(4) == 0;
                double x = ring * 100, height = thin ? .004 + .01 * random.NextDouble() : 30;
                (double X, double Y)[] corners = [(x, 0), (x + 40, 0), (x + 40, height), (x, height)];
                for (int i = 0; i < 4; i++)
                {
                    var (a, b) = (corners[i], corners[(i + 1) % 4]);
                    if (thin && i % 2 == 1 && random.Next(2) == 0) continue;
                    double gap = random.Next(3) switch { 0 => Math.Pow(10, -5 + 4 * random.NextDouble()), _ => 0 };
                    var (dx, dy) = (Math.Sign(b.X - a.X) * gap, Math.Sign(b.Y - a.Y) * gap);
                    if (random.Next(8) == 0)
                        doc.Add(doc.Model, new RawSpline(3, RawField<int>.Stored(8), default, default, default,
                            [P(a.X + dx, a.Y + dy), P(a.X + 2, a.Y + 2), P(b.X - 2, b.Y - 2), P(b.X, b.Y)], [], [0, 0, 0, 0, 1, 1, 1, 1],
                            default, default, default, default, default, default));
                    else
                    {
                        // Some sides are divided, in the middle or close to one end.
                        var (x1, y1, x2, y2) = ((a.X + dx + origin) / unit, (a.Y + dy + origin) / unit, (b.X + origin) / unit, (b.Y + origin) / unit);
                        double share = cuts.Next(6) switch { 0 => .5, 1 => .9995, 2 => .001, _ => 0 };
                        var (x3, y3) = (x1 + (x2 - x1) * share, y1 + (y2 - y1) * share);
                        if (share > 0) doc.Add(doc.Model, Line(x1, y1, x3, y3));
                        doc.Add(doc.Model, share > 0 ? Line(x3, y3, x2, y2) : Line(x1, y1, x2, y2));
                    }
                    if (random.Next(12) == 0)
                        doc.Add(doc.Model, Line((a.X - .003 + origin) / unit, (a.Y - .003 + origin) / unit, (a.X - 20 + origin) / unit, (a.Y - 20 + origin) / unit));
                }
            }
            var session = CadImportSession.Create(doc.Build(), new CadImportParameters(5e-3), Token);
            var selected = session.Placement.Entities.Where(_ => random.Next(10) != 0).Select(entity => entity.Id).ToImmutableHashSet();
            var measured = CadSectionMeasurement.ImportAutomatic(session, new CadImportDecisions { Revision = session.Revision, SelectedElements = selected },
                new CadDrawingScale(CadDrawingUnit.Millimeter, 1, unit), new CadPreparationTolerances(Connection / 1000, 1e-7), cancellationToken: Token);
            var candidate = measured.Geometry.Candidate!;
            // Without a common plane, or beside a branch, the preparation does not get to the connections.
            if (candidate.ConnectionProposals is null && !candidate.OpenEnds.IsEmpty) continue;

            var topology = CadSourceTopology.Analyze(session, new(doc.Model), Token);
            var outlook = new CadConnectionOutlook(session, topology).Examine(selected, unit / 1000, Connection / 1000);
            var expected = candidate.AppliedConnections.Select(c => $"{c.First}+{c.Second} joined")
                .Concat(candidate.OpenEnds.Select(end => $"{end.Endpoint} {end.Reason}")).Order().ToArray();
            var actual = outlook.Connections.SelectMany(c => c.Unattended ? new[] { $"{c.First}+{c.Second} joined" }
                    : [$"{c.First} {CadOpenEndReason.DecisionRequired}", $"{c.Second} {CadOpenEndReason.DecisionRequired}"])
                .Concat(outlook.Open.Select(end => $"{end.Key} {end.Value}")).Order().ToArray();
            Assert.True(expected.SequenceEqual(actual), $"seed {seed}\n{string.Join("\n", expected.Except(actual))}\n--\n{string.Join("\n", actual.Except(expected))}");
            foreach (string kind in actual.Select(line => line[(line.LastIndexOf(' ') + 1)..]).Distinct())
                seen[kind] = seen.GetValueOrDefault(kind) + 1;
        }
        // The comparison is worth something only if every answer occurs.
        foreach (string kind in new[] { "joined", "NoPartner", "SeveralPartners", "UnsupportedCurve", "DecisionRequired" })
            Assert.True(seen.GetValueOrDefault(kind) > 10, $"{kind}: {seen.GetValueOrDefault(kind)}");

        RawPoint P(double x, double y) => new((x + origin) / unit, (y + origin) / unit, 0);
    }

    [Fact]
    public void ElementsOutsideTheSelectionCountOnlyForTheWholeDrawing()
    {
        var doc = new CadPlacementDocument();
        foreach (var (x1, y1, x2, y2) in new[] { (0d, 0d, 40d, 0d), (40, 0, 40, 30), (40, 30, 0, 30), (0, 30, 0, .001), (-.001, 0, -9, -9) })
            doc.Add(doc.Model, Line(x1, y1, x2, y2));
        var session = CadImportSession.Create(doc.Build(), new CadImportParameters(1e-5), Token);
        var outlook = new CadConnectionOutlook(session, CadSourceTopology.Analyze(session, new(doc.Model), Token));
        var ring = session.Placement.Entities.Take(4).Select(entity => entity.Id).ToHashSet();
        Assert.True(Assert.Single(outlook.Examine(ring, .001, 5e-6).Connections).Unattended);
        Assert.Empty(outlook.Examine(ring, .001, 5e-6).Open);
        var whole = outlook.Examine(null, .001, 5e-6);
        Assert.Empty(whole.Connections);
        Assert.Equal(3, whole.Open.Count(end => end.Value == CadOpenEndReason.SeveralPartners));
        // Unit and tolerance belong to the question, and without valid ones no connection is promised.
        Assert.Empty(outlook.Examine(ring, 1, 5e-6).Connections);
        Assert.Empty(outlook.Examine(ring, .001, 5e-7).Connections);
        Assert.Equal(2, outlook.Examine(ring, .001, 0).Open.Count);
    }
}
