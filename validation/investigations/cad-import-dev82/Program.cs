using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using SpanDraft.Engineering;
using SpanDraft.Import;
using SpanDraft.Import.Placement;
using SpanDraft.Import.Topology;

if (args is ["--reader-evidence", _, _])
{
    ReaderEvidence.Run(args[1], args[2]);
    return;
}
if (args.Length is 3 or 4 && args[0] is "--selective-arc-approximation" or "--automatic-8080")
{
    string sourcePath = args[1], outputPath = args[2];
    bool automatic8080 = args[0] == "--automatic-8080";
    double[] tolerances = args.Length == 4
        ? [double.Parse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture)] :
        automatic8080 ? [1e-5, 1e-6] : [1e-5, 1e-6, 1e-7];
    using var input = File.OpenRead(sourcePath);
    var document = CadReaders.CreateDefault().Read(input, CadFormat.Dxf).Document
        ?? throw new InvalidOperationException("The drawing could not be read.");
    var space = document.Blocks.Single(b => b.Kind == RawBlockKind.ModelSpace);
    var contours = document.Entities.Where(e => space.Entities.Contains(e.Id) &&
        e.Geometry is RawPolyline p && (p.Flags & 1) != 0).ToArray();
    var results = new List<object>();
    foreach (double toleranceMeters in tolerances)
    {
        var watch = Stopwatch.StartNew();
        var session = CadImportSession.Create(document, new CadImportParameters(toleranceMeters));
        double placementMilliseconds = watch.Elapsed.TotalMilliseconds;
        var choices = new CadImportDecisions(space.Id)
        {
            Revision = session.Revision,
            Scale = new(space.Id, 0.001),
            SelectedElements = contours.Select(e => new ImportEntityId(e.Id)).ToImmutableHashSet(),
        };
        watch.Restart();
        var product = automatic8080 ? RunAutomatic(session, choices, approve: false) :
            CadSectionMeasurement.Import(session, choices = choices with
            {
                ExperimentalXyPlaneReconciliation = true,
                ExperimentalPlaneToleranceMeters = 1e-7,
                ExperimentalSelectiveArcApproximation = true,
            });
        var importMilliseconds = watch.Elapsed.TotalMilliseconds;
        SectionImportRun.PreliminaryApproximation? preliminary = null;
        if (product.Geometry.Snapshot is null && !automatic8080)
            SectionImportRun.Run(session, choices, PlacementLimits.Default.Budget, default,
                observeApproximation: value => preliminary = value);
        var snapshot = product.Geometry.Snapshot;
        var segments = snapshot is null ? [] : snapshot.Outer.Segments.Concat(
            snapshot.Holes.SelectMany(hole => hole.Segments)).ToArray();
        results.Add(new
        {
            ToleranceMeters = toleranceMeters, product.Status, product.CoreRefusal,
            product.Geometry.Findings, product.Geometry.CurveDiagnostics, product.Geometry.Regions,
            Plane = product.Geometry.Candidate?.ExperimentalPlane, Summary = snapshot?.Summary,
            HoleCount = snapshot?.Holes.Length, AnalyticArcs = snapshot is null ? (int?)null : segments.Count(s => s.Arc.HasValue),
            SegmentCount = snapshot is null ? (int?)null : segments.Length,
            FrameOrigin = DrawingPlane(product.Geometry.Candidate)?.Frame?.Origin,
            product.Geometry.EstimatedChargedBytes,
            Preliminary = preliminary, Properties = product.Section?.GeometryProperties, Axes = product.Section?.Axes,
            PlacementMilliseconds = placementMilliseconds, ImportMilliseconds = importMilliseconds,
        });
    }
    var options = new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    File.WriteAllText(outputPath, JsonSerializer.Serialize(new
    {
        Sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(sourcePath))),
        Selected = contours.Select(e => new { e.Id, Handle = e.Origin.Handle.Value.ToString("X") }),
        Results = results,
    }, options));
    return;
}

bool isolate = args.Length == 3 && args[2] == "--isolate";
bool automatic = args is [_, _, "--automatic"] or [_, _, "--automatic", "--tolerance-meters", _];
double tolerance = 0.00001;
if (args is [_, _, "--tolerance-meters", _] or [_, _, "--automatic", "--tolerance-meters", _])
    tolerance = double.Parse(args[^1], NumberStyles.Float, CultureInfo.InvariantCulture);
else if (args.Length != 2 && !isolate && !automatic)
    throw new ArgumentException("Expected input and scratch output directories, then --isolate or optional --automatic and --tolerance-meters VALUE.");

var json = new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } };
Directory.CreateDirectory(args[1]);
var reader = CadReaders.CreateDefault();

foreach (var path in Directory.EnumerateFiles(args[0]).Order(StringComparer.Ordinal))
{
    var name = Path.GetFileName(path);
    var format = Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".dxf" => CadFormat.Dxf,
        ".dwg" => CadFormat.Dwg,
        _ => (CadFormat?)null,
    };
    if (format is null)
        continue;

    var sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    var read = reader.Read(File.OpenRead(path), format.Value);
    var attempts = new List<object>();
    object? preview = null;
    var doc = read.Document;
    if (doc is not null)
    {
        var session = CadImportSession.Create(doc, new CadImportParameters(tolerance));
        if (name.StartsWith("D1 ", StringComparison.Ordinal))
        {
            var curves = CadCurveDerivation.Derive(session.Placement, .01);
            preview = new { Placement = session.Placement.Status, Curves = curves.Status,
                Exact = curves.ExactCurves.Length, Approximated = curves.Approximations.Length, curves.Diagnostics };
        }
        if (!isolate || !ArchitectureControls.Run(name, doc, RunOn))
            Baseline();

        void Baseline()
        {
            Run("as opened", new());
            foreach (var space in doc.Blocks.Where(b => b.Kind is RawBlockKind.ModelSpace or RawBlockKind.PaperSpace))
            {
                var decisions = new CadImportDecisions(space.Id);
                var baseline = Run(space.Name, decisions);
                var scales = baseline.Candidate?.ScaleCandidates ?? [];
                var scale = scales.FirstOrDefault(c => c.Evidence.Any(e => e.Kind == CadScaleEvidenceKind.InsertionUnits))
                    ?.MetersPerDrawingUnit ?? 0.001;
                decisions = decisions with { Scale = new(space.Id, scale) };
                var confirmed = Run($"{space.Name} confirmed scale", decisions);
                if (space.Kind == RawBlockKind.ModelSpace && confirmed.Candidate?.Source is { } source)
                {
                    Investigate(name, decisions, confirmed, source, Run);
                    if (isolate)
                        ArchitectureControls.ReplayInventor(name, doc, decisions, source, RunOn, Investigate);
                }
            }
        }

        CadSectionImportResult Run(string label, CadImportDecisions decisions) => RunOn(session, label, decisions);

        CadSectionImportResult RunOn(CadImportSession active, string label, CadImportDecisions decisions)
        {
            decisions = decisions with { Revision = active.Revision };
            if (!automatic && label.EndsWith(": tolerance connections", StringComparison.Ordinal))
            {
                const double connectionToleranceMeters = 1e-7;
                decisions = decisions with { ConnectionToleranceMeters = connectionToleranceMeters };
                var proposals = CadContourCandidate.Derive(active, decisions).ConnectionProposals;
                if (proposals is not null && !proposals.Items.IsEmpty)
                {
                    var indices = Enumerable.Range(0, proposals.Items.Length).ToImmutableHashSet();
                    var confirmation = new CadConnectionConfirmation(proposals, indices, false);
                    if (proposals.Items.All(p => p.Kind != CadConnectionKind.Approximation))
                    {
                        var exact = RunOn(active, label + " (analytic)", decisions with { Connections = confirmation });
                        if (exact.Status == CadSectionImportStatus.Verified)
                            return exact;
                    }
                    return RunOn(active, label + " (approximation enabled)", decisions with
                    {
                        Connections = confirmation with { AllowApproximation = true },
                        ExperimentalSelectiveArcApproximation = true,
                    });
                }
            }
            long start = Stopwatch.GetTimestamp();
            var measured = automatic ? RunAutomatic(active, decisions, label.EndsWith(": tolerance connections", StringComparison.Ordinal)) :
                CadSectionMeasurement.Import(active, decisions);
            var result = measured.Geometry;
            double totalMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var candidate = result.Candidate;
            var source = candidate?.Source;
            var snapshot = measured.Section is not null ? result.Snapshot : null;
            object? core = measured.Section is { } section ? new { section.GeometryProperties, section.Axes } :
                measured.CoreRefusal is { } refusal ? new { Error = refusal } : null;
            bool? repeated = null;
            if (snapshot != null)
            {
                var again = automatic ? RunAutomatic(active, decisions, label.EndsWith(": tolerance connections", StringComparison.Ordinal)).Geometry :
                    CadSectionImport.Derive(active, decisions);
                repeated = JsonSerializer.Serialize(snapshot, json) == JsonSerializer.Serialize(again.Snapshot, json);
            }

            attempts.Add(new
            {
                Label = label, decisions.DrawingSpace, decisions.Scale, decisions.OuterBoundarySource,
                decisions.Crop, decisions.Merges, decisions.GapCloses, decisions.QuarterArcRepairs,
                Classification = decisions.Classification.Select(c => new { c.Key, c.Value }),
                measured.Status, result.Findings, result.CurveDiagnostics, result.Regions, Snapshot = snapshot, Core = core, Repeated = repeated,
                TotalMilliseconds = totalMilliseconds, result.EstimatedChargedBytes,
                Candidate = candidate == null ? null : new
                {
                    candidate.Status, candidate.Findings, candidate.Elements, candidate.ScaleCandidates,
                    candidate.Normalizations, candidate.Merges, candidate.GapEdges, AppliedQuarters = candidate.QuarterArcRepairs,
                    candidate.Nodes, candidate.Chains, candidate.LocalOrigin, Plane = DrawingPlane(candidate), candidate.ConnectionProposals, candidate.AppliedConnections,
                    Source = source == null ? null : new
                    {
                        source.Status, source.Space, source.PlausibleSpaces, source.Findings, source.Components,
                        Elements = source.Elements.Select(e => new
                        {
                            e.Entity.Id, e.Role, e.Entity.State, e.Entity.Source.Origin, e.Entity.Source.LayerName,
                            e.Entity.Source.Location, e.Entity.Source.Support,
                        }),
                        Curves = source.Curves.Select(c => new { c.Id, c.IsClosed, c.Start, c.End, c.UsableForTopology }),
                    },
                },
            });
            return result;
        }
    }

    var report = new { Name = name, Sha256 = sha256, Read = read.Status, read.Diagnostics, Document = doc,
        RawGeometry = doc?.Entities.ToDictionary(e => e.Id.Value, e => e.Geometry switch
        {
            RawSpline s => (object)new { s.Degree, s.Flags, s.AdditionalFlags, s.KnotParameterization, s.Knots,
                s.ControlPoints, s.FitPoints, s.StartTangent, s.EndTangent },
            _ => e.Geometry,
        }),
        Preview = preview, Attempts = attempts };
    File.WriteAllText(Path.Combine(args[1], name + ".json"), JsonSerializer.Serialize(report, json));
    Console.WriteLine($"{name}: {read.Status}, {attempts.Count} attempts");
}

// The checkers compare with the stored drawing, so the frame origin is reported in drawing coordinates.
static CadCandidatePlane? DrawingPlane(CadContourCandidateResult? candidate) =>
    candidate is { LocalOrigin: { } zero, Plane: { Frame: { } frame } plane }
        ? plane with { Frame = frame with { Origin = zero.ToDrawing(frame.Origin) } } : candidate?.Plane;

static CadMeasuredSection RunAutomatic(CadImportSession session, CadImportDecisions decisions, bool approve)
{
    var tolerances = new CadPreparationTolerances(1e-7, 1e-7);
    if (decisions.Scale is not { } scale)
        return CadSectionMeasurement.ImportAutomatic(session, decisions, tolerances);

    // Qualified replay cases use mm. Convert the recorded SI factor back to their drawing ratio.
    var drawingScale = new CadDrawingScale(CadDrawingUnit.Millimeter, 1, scale.MetersPerDrawingUnit / .001);
    if (decisions.SelectedElements is not null)
        decisions = decisions with { DrawingSpace = null };
    var result = CadSectionMeasurement.ImportAutomatic(session, decisions, drawingScale, tolerances);
    // Small repairs are applied without approval. Only larger ones wait for it.
    if (approve && result.Geometry.Candidate is { DecisionPending: true, Preparation: { } plan })
    {
        var included = Enumerable.Range(0, plan.Connections.Items.Length).ToImmutableHashSet();
        result = CadSectionMeasurement.ImportAutomatic(session, decisions, drawingScale, tolerances, new(plan, included));
    }
    return result;
}

static void Investigate(string name, CadImportDecisions choices, CadSectionImportResult confirmed, CadSourceTopologyResult source,
    Func<string, CadImportDecisions, CadSectionImportResult> run)
{
    var instances = source.Elements.ToDictionary(e => e.Entity.Id);
    var rawHandles = source.Elements.GroupBy(e => e.Entity.Id.Entity)
        .ToDictionary(g => g.Key, g => g.First().Entity.Source.Origin.Handle.Value);

    ulong Handle(ImportEntityId id) => rawHandles[id.Entity];
    bool InView(ImportEntityId id, ulong a, ulong b) => id.Path.Length == 2 &&
        rawHandles[id.Path[0].Insert] == a && rawHandles[id.Path[1].Insert] == b;
    CadImportDecisions Select(Func<ImportEntityId, bool> keep) => choices with
    {
        SelectedElements = source.Elements
            .Where(e => e.Role is not (CadSourceRole.Auxiliary or CadSourceRole.Container) && keep(e.Entity.Id))
            .Select(e => e.Entity.Id).ToImmutableHashSet(),
    };

    // Explicit, file-specific investigative selections. Handles identify the observed
    // drawing entities; they are not a general rule for user-facing classification.
    var selections = name switch
    {
        var n when n.StartsWith("A – ", StringComparison.Ordinal) => new[]
        {
            ("axis-aligned rectangle", new ulong[] { 0x18F, 0x190, 0x191, 0x192 }),
            ("rotated rectangle", new ulong[] { 0x370, 0x371, 0x372, 0x373 }),
        },
        var n when n.StartsWith("B – ", StringComparison.Ordinal) => new[]
        {
            ("C section", Enumerable.Range(0x16F, 0x14).Select(x => (ulong)x).ToArray()),
            ("eccentric-hole plate", new ulong[] { 0x183, 0x184, 0x185, 0x186, 0x187 }),
        },
        var n when n.StartsWith("C1 – ", StringComparison.Ordinal) || n.StartsWith("C2 – ", StringComparison.Ordinal) => new[]
        {
            ("elliptical section", new ulong[] { 0x16F, 0x170 }),
        },
        var n when n.StartsWith("D1 – ", StringComparison.Ordinal) => new[]
        {
            ("end view exploratory", new ulong[] { 0x1BA, 0x1BB, 0x1BC }),
        },
        var n when n.StartsWith("D2 – ", StringComparison.Ordinal) => new[]
        {
            ("section view exploratory", Enumerable.Range(0x1B6, 8).Select(x => (ulong)x).ToArray()),
        },
        _ => Array.Empty<(string, ulong[])>(),
    };
    foreach (var (label, handles) in selections)
    {
        var keep = handles.ToHashSet();
        var selected = Select(id => id.Path.Length == 0 && keep.Contains(Handle(id)));
        // D2 section is explicitly labelled 2:1, corroborated by its dimensions.
        if (name.StartsWith("D2 – ", StringComparison.Ordinal))
            selected = selected with { Scale = new(choices.DrawingSpace!.Value, 0.0005) };
        var result = run(label + ": selected entities", selected);
        if (result.Candidate is not null)
            Repair(label + ": explicit close-pair joins", selected, result, 1e-8);
        if (label is "C section" or "section view exploratory")
            run(label + ": tolerance connections", selected);
        if (label == "C section")
        {
            const ImportEndpoint start = ImportEndpoint.Start, end = ImportEndpoint.End;
            run("C section: confirmed quarter repairs", selected with
            {
                // This per-file decision list addresses the reference edits in repair-proof.py.
                RepairLimitMeters = 0.0000001,
                QuarterArcRepairs = [
                    Quarter(0x16F, 3, 0x173, end,   0x17A, start),
                    Quarter(0x170, 2, 0x179, end,   0x173, start),
                    Quarter(0x171, 0, 0x17E, end,   0x174, start),
                    Quarter(0x172, 1, 0x174, end,   0x179, start),
                    Quarter(0x17F, 3, 0x178, start, 0x175, end),
                    Quarter(0x180, 0, 0x17C, start, 0x176, end),
                    Quarter(0x181, 1, 0x176, start, 0x177, end),
                    Quarter(0x182, 2, 0x177, start, 0x178, end),
                ],
            });
        }
    }

    CadQuarterArcRepair Quarter(ulong arc, int quadrant, ulong first, ImportEndpoint firstEnd,
        ulong last, ImportEndpoint lastEnd) => new(Direct(arc), quadrant, new(Direct(first), firstEnd), new(Direct(last), lastEnd));

    ImportEntityId Direct(ulong handle) => instances.Keys.Single(id => id.Path.IsEmpty && Handle(id) == handle);

    if (name.StartsWith("Zwei Viereckprofil", StringComparison.Ordinal))
    {
        bool framed = name is "Zwei Viereckprofil mit Rahmen.dxf" or "Zwei Viereckprofile Zwei Viereckprofile.dxf";
        var first = framed ? 0xECul : 0x72ul;
        var last = framed ? 0xF3ul : 0x79ul;
        var clean = Select(id => Handle(id) >= first && Handle(id) <= last);
        run("both profile outlines, frame and exploded graphics excluded", clean);
        run("50 x 60 rectangular profile", Select(id => Handle(id) >= first && Handle(id) < first + 4) with
        {
            OuterBoundarySource = instances.Keys.Single(id => Handle(id) == first),
        });
        if (framed)
        {
            // Anchor the frame at the bottom-left corner. The first direction points right,
            // the third point is directly above the origin. Allow one millimetre of margin.
            var left = instances.Keys.Single(id => Handle(id) == first);
            var bottom = instances.Keys.Single(id => Handle(id) == first + 1);
            run("50 x 60 rectangular profile by crop", clean with
            {
                Crop = new(choices.DrawingSpace!.Value, new(left, CadCropPointRole.Start),
                    new(bottom, CadCropPointRole.Start), new(left, CadCropPointRole.End),
                    new(-1, -1), new(51, 61)),
            });
        }
        run("other rectangular profile", Select(id => Handle(id) >= first + 4 && Handle(id) <= last) with
        {
            OuterBoundarySource = instances.Keys.Single(id => Handle(id) == first + 4),
        });
    }
    else if (name == "section-profile.dxf")
    {
        foreach (var layer in new[] { "PLAIN", "MIRRORED" })
        {
            var insert = source.Elements.Single(e => e.Role == CadSourceRole.Container && e.Entity.Source.LayerName == layer);
            var view = Select(id => id.Path.Length == 1 && id.Path[0].Insert == insert.Entity.Id.Entity);
            var selected = run(layer + " instance only", view);
            if (selected.Status != CadSectionImportStatus.Verified)
                Repair(layer + " with explicit joins", view, selected, 1e-8);
        }
    }
    else if (name == "8080.dxf")
    {
        run("outer legacy polyline only (diagnostic isolation)", Select(id => Handle(id) == 0x52F));
    }
    else if (name == "C-Profil-Inventor.dwg")
    {
        var section = Select(id => Handle(id) is >= 0x1AD and <= 0x1C0);
        var selected = run("right-hand C section only", section);
        Repair("C section with explicit joins", section, selected, 1e-8);
        run("right-hand C section: tolerance connections", section);
    }
    else if (name.StartsWith("Profil", StringComparison.Ordinal))
    {
        bool framed = name is "Profil.dxf" or "Profil.dwg";
        var front = Select(id => framed ? InView(id, 0x89, 0x7E) : InView(id, 0x79, 0x76));
        run("front view, excluding frame, other view and dimension pictures", front);
        // The hole centre marks are six crossing open lines, separate from the material selection.
        ulong firstCenterMark = framed ? 0xF6ul : 0x7Aul;
        run("front material contours: tolerance connections", front with
        {
            SelectedElements = front.SelectedElements!.Where(id =>
                Handle(id) < firstCenterMark || Handle(id) >= firstCenterMark + 6).ToImmutableHashSet(),
        });
        if (framed)
            run("spline side view with frame, front view and dimension pictures excluded",
                Select(id => InView(id, 0x88, 0x77)));
    }
    else if (name is "1108061.dxf" or "arc-45-rounded.dxf" or "arc-90-true-gap.dxf")
    {
        var selected = Select(id => instances[id].Role == CadSourceRole.ContourCandidate);
        var baseline = run("explicitly selected contour", selected);
        if (name == "1108061.dxf")
            run("explicitly selected contour: tolerance connections", selected);
        Repair("explicit joins on the selected contour", selected, baseline,
            name == "1108061.dxf" ? 1e-8 : 0.001);
    }

    // Investigation only. Mutual unique partner proposals among free endpoints of
    // the selected profile. The threshold limits the search for pairs to review. It grants no automatic repair.
    void Repair(string label, CadImportDecisions selected, CadSectionImportResult current, double search)
    {
        var free = current.Candidate!.Nodes.Where(n => n.Endpoints.Length == 1).ToArray();
        var merges = ImmutableArray.CreateBuilder<CadEndpointMerge>();
        var gaps = ImmutableArray.CreateBuilder<CadGapClose>();
        for (int i = 0; i < free.Length; i++)
        {
            var j = Partner(i);
            if (j <= i || Partner(j) != i)
                continue;
            var a = free[i].Endpoints[0];
            var b = free[j].Endpoints[0];
            if (Kind(a) == "LINE")
                merges.Add(new(a, b));
            else if (Kind(b) == "LINE")
                merges.Add(new(b, a));
            else
                gaps.Add(new(a, b));
        }
        run(label, selected with
        {
            Merges = merges.ToImmutable(), GapCloses = gaps.ToImmutable(),
            RepairLimitMeters = search * selected.Scale!.Value.MetersPerDrawingUnit,
        });

        string Kind(ImportEndpointId p) => instances[new(p.Segment.Entity, p.Segment.Path)].Entity.Source.Origin.SourceType;
        int Partner(int i)
        {
            var a = free[i].Point;
            int match = -1;
            for (int j = 0; j < free.Length; j++)
            {
                if (i == j || free[i].Endpoints[0].Segment == free[j].Endpoints[0].Segment)
                    continue;
                var b = free[j].Point;
                double x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z;
                if (x * x + y * y + z * z >= search * search)
                    continue;
                if (match >= 0)
                    return -1;
                match = j;
            }
            return match;
        }
    }
}

// Same neutral snapshot handoff as CadSectionImportTests. Core owns contour validation and all mechanics.
