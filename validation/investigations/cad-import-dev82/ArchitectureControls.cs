using System.Collections.Immutable;
using System.Text.RegularExpressions;
using SpanDraft.Import;

// Counterfactuals on immutable raw documents. The originals, product stages and
// baseline decisions stay unchanged. These variants never establish source eligibility.
internal static class ArchitectureControls
{
    internal delegate CadSectionImportResult Trial(CadImportSession session, string label, CadImportDecisions choices);
    internal delegate void SelectViews(string name, CadImportDecisions choices, CadSectionImportResult confirmed,
        CadSourceTopologyResult source, Func<string, CadImportDecisions, CadSectionImportResult> run);

    internal static void ReplayInventor(string name, RawCadDocument document, CadImportDecisions choices,
        CadSourceTopologyResult source, Trial trial, SelectViews select)
    {
        string pair = name.Split(' ')[0];
        if (pair is not ("A" or "B" or "C1" or "C2" or "D1" or "D2"))
            return;

        var notices = document.Diagnostics.Where(InventorNotice).ToImmutableHashSet();
        int expected = document.Encoding == CadEncoding.Dwg ? 2 : 9;
        if (notices.Count != expected)
            throw new InvalidOperationException($"Expected {expected} exact known notice signatures for {pair}.");

        var withoutNotices = document with { Diagnostics = [.. document.Diagnostics.Where(d => !notices.Contains(d))] };
        Replay("notice isolation", withoutNotices, source, choices);
        ulong[] handles = pair switch { "D1" => [0x848], "D2" => [0x1A2, 0x1AE], _ => [] };
        if (handles.Length != 0)
        {
            var symbols = document.Entities.Where(e => e.Origin.SourceType == "SOLID" &&
                e.Origin.Handle.HasValue && handles.Contains(e.Origin.Handle.Value)).Select(e => e.Id).ToHashSet();
            if (symbols.Count != handles.Length || symbols.Any(id => source.Elements.Count(e =>
                e.Entity.Id.Entity == id && e.Entity.Id.Path.Length == 1) != 1))
                throw new InvalidOperationException("The private symbol inventory has changed.");
            Replay("symbol isolation", Without(withoutNotices, symbols), null, choices);
        }

        void Replay(string experiment, RawCadDocument input, CadSourceTopologyResult? inventory, CadImportDecisions decisions)
        {
            var session = Session(input);
            var confirmed = CadSectionImport.Derive(session, decisions);
            select(name, decisions, confirmed, inventory ?? confirmed.Candidate!.Source!,
                (label, selection) => trial(session, $"DIAGNOSTIC {experiment}: {label}", selection));
        }
    }

    private static bool InventorNotice(CadDiagnostic diagnostic) =>
        diagnostic is
        {
            Code: CadDiagnosticCode.ReaderNotice, Severity: CadDiagnosticSeverity.Warning,
            Step: CadReadStep.Reader, Impact: CadImpact.ContourCompletenessUncertain, Scope: { Block: null, Entity: null },
            ReaderException: null, ReaderMessage: { } message,
        } && (Regex.IsMatch(message, @"\AEntry without a name found in STYLE at line [0-9]+\z") ||
            message is
            "Unlisted object with DXF name ACDBDETAILVIEWSTYLE has been read as an UnknownNonGraphicalObject" or
            "Unlisted object with DXF name ACDBSECTIONVIEWSTYLE has been read as an UnknownNonGraphicalObject" or
            "NonGraphicalObject not supported read as an UnknownNonGraphicalObject: ACDBDETAILVIEWSTYLE" or
            "NonGraphicalObject not supported read as an UnknownNonGraphicalObject: ACDBSECTIONVIEWSTYLE" or
            "NonGraphicalObject not supported read as an UnknownNonGraphicalObject: CELLSTYLEMAP" or
            "[ACDBDETAILVIEWSTYLE] Unidentified subclass AcDbModelDocViewStyle" or
            "[ACDBDETAILVIEWSTYLE] Unidentified subclass AcDbDetailViewStyle" or
            "[ACDBSECTIONVIEWSTYLE] Unidentified subclass AcDbModelDocViewStyle" or
            "[ACDBSECTIONVIEWSTYLE] Unidentified subclass AcDbSectionViewStyle" or
            "[CELLSTYLEMAP] Unidentified subclass AcDbCellStyleMap");

    internal static bool Run(string name, RawCadDocument document, Trial trial)
    {
        if (name != "architecture-control.dxf")
            return false;
        var model = document.Blocks.Single(b => b.Kind == RawBlockKind.ModelSpace);
        var all = document.Entities.Where(e => e.Block == model.Id).ToArray();
        var outer = all.Where(e => e.LayerName == "OUTER").ToArray();
        var hole = all.Where(e => e.LayerName == "HOLE").ToArray();
        var remote = all.Where(e => e.LayerName == "REMOTE").ToArray();
        var elevated = all.Where(e => e.LayerName == "ELEVATED").ToArray();
        var unknown = all.Single(e => e.LayerName == "PATTERN");
        var far = all.Single(e => e.LayerName == "FAR");
        var annotation = all.Single(e => e.LayerName == "LABEL");
        var tangent = all.Where(e => e.LayerName == "TANGENT").ToArray();
        if (outer.Length != 4 || hole.Length != 4 || remote.Length != 4 || elevated.Length != 4 ||
            tangent.Length != 5 || all.Length != 24)
            throw new InvalidOperationException("Unexpected control inventory.");
        var setup = new CadImportDecisions(model.Id) { Scale = new(model.Id, 0.001) };
        var selected = setup with { OuterBoundarySource = new(outer[0].Id, []) };
        var rectangle = Only(outer);
        Evaluate("authored rectangle", rectangle, setup);
        Evaluate("with annotation", Only(outer.Append(annotation)), setup);
        Evaluate("missing edge", Only(outer.Skip(1)), setup);
        var last = outer[^1];
        var line = (RawLine)last.Geometry;
        Evaluate("real 0.5 micron gap", rectangle with
        {
            Entities = [.. rectangle.Entities.Select(e => e.Id != last.Id ? e : e with
            {
                Geometry = line with { End = line.End with { Y = line.End.Y + 0.0005 } },
            })],
        }, setup);
        Evaluate("without scale confirmation", rectangle, setup with { Scale = null });
        Evaluate("late outer choice with unrelated self-crossing ring", Only(outer.Concat(remote)), selected);
        Evaluate("late outer choice with remote elevated ring", Only(outer.Concat(elevated)), selected);
        Evaluate("outer with hole", Only(outer.Concat(hole)), selected);
        Evaluate("explicitly omitting a potential hole changes area", Only(outer.Concat(hole)), selected with
        {
            Classification = hole.ToImmutableDictionary(e => new ImportEntityId(e.Id, []), _ => CadClassificationDecision.Exclude),
        });
        var withGraphic = Only(outer.Append(unknown));
        var exclude = selected with
        {
            Classification = ImmutableDictionary<ImportEntityId, CadClassificationDecision>.Empty
                .Add(new(unknown.Id, []), CadClassificationDecision.Exclude),
        };
        Evaluate("located unsupported graphic", withGraphic, exclude);
        var crop = new CadCropRectangle(model.Id, new(new(outer[0].Id, []), CadCropPointRole.Start),
            new(new(outer[0].Id, []), CadCropPointRole.End), new(new(outer[3].Id, []), CadCropPointRole.Start),
            new(-1, -1), new(61, 41));
        Evaluate("crop with distant unsupported graphic", Only(outer.Append(far)), selected with { Crop = crop });
        Evaluate("DIAGNOSTIC distant graphic quarantined", rectangle, selected with { Crop = crop });
        // Model a loss for which the reader cannot prove any occurrence. Do not
        // let selection remove that fact or convert it to annotation.
        var loss = new CadDiagnostic(CadDiagnosticCode.ReaderNotice, CadDiagnosticSeverity.Warning,
            CadReadStep.Reader, CadImpact.ContourCompletenessUncertain, default, "Injected unlocated graphical loss.");
        Evaluate("unlocated possible missing hole", rectangle with { Diagnostics = rectangle.Diagnostics.Add(loss) }, selected);
        var broken = outer[0] with { Support = RawSupport.Incomplete, Geometry = new RawUnsupported("LINE") };
        Evaluate("selected unavailable edge", Only(outer.Skip(1).Prepend(broken)), selected);
        Evaluate("analytic ellipse touches outer edge", Only(tangent), setup);
        Evaluate("analytic ellipse has positive clearance", ShiftTangentEdge(0.125), setup);
        Evaluate("analytic ellipse crosses outer edge", ShiftTangentEdge(-0.125), setup);
        return true;

        RawCadDocument ShiftTangentEdge(double offset) => Only(tangent.Select(e =>
        {
            if (e.Geometry is not RawLine edge)
                return e;
            // Shift only the tangent side outward. The other end of each
            // connecting side keeps its original coordinate, so closure is exact.
            return e with { Geometry = edge with { Start = Offset(edge.Start), End = Offset(edge.End) } };
            RawPoint Offset(RawPoint p) => 3 * p.X + 8 * p.Y == 50 ? p with { X = p.X + offset } : p;
        }));


        RawCadDocument Only(IEnumerable<RawEntity> keep)
        {
            var entities = keep.ToDictionary(e => e.Id);
            return Without(document, all.Where(e => !entities.ContainsKey(e.Id)).Select(e => e.Id).ToHashSet()) with
            {
                Entities = [.. document.Entities.Where(e => e.Block != model.Id).Concat(entities.Values)],
            };
        }

        void Evaluate(string label, RawCadDocument input, CadImportDecisions decisions) =>
            trial(Session(input), label, decisions);
    }

    private static CadImportSession Session(RawCadDocument document) => CadImportSession.Create(document, new CadImportParameters(0.00001));

    private static RawCadDocument Without(RawCadDocument document, HashSet<RawEntityId> removed) => document with
    {
        Blocks = [.. document.Blocks.Select(b => b with { Entities = [.. b.Entities.Where(id => !removed.Contains(id))] })],
        Entities = [.. document.Entities.Where(e => !removed.Contains(e.Id))],
        Diagnostics = [.. document.Diagnostics.Where(d => d.Scope.Entity is not { } id || !removed.Contains(id))],
    };
}
