using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Diagnostics;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Performance;

internal static class ReferenceScenarios
{
    private static readonly string[] OriginalIds = ["small", "typical", "large"];
    public static readonly string[] Ids = [.. OriginalIds, "small-coupled", "typical-coupled", "large-coupled",
        "small-manual", "typical-mixed", "large-mixed"];

    public static string[] Select(string selection, int protocol = ReferenceProtocol.Current)
    {
        var available = protocol == 1 ? OriginalIds : Ids;
        if (string.IsNullOrEmpty(selection)) throw new InvalidDataException("A scenario selection is required.");
        if (selection == "all") return available;
        var ids = selection.Split(',');
        if ((protocol == 1 && ids.Length != 1) || ids.Distinct().Count() != ids.Length
            || ids.Any(id => !available.Contains(id)))
            throw new InvalidDataException("Unknown or duplicate scenario selection.");
        return ids;
    }
    private static Guid Id(int value) => new(value, 0, 0, new byte[8]);
    private static Length M(double value) => Length.FromMeters(value);

    public static ProjectState Create(string id)
    {
        if (!Ids.Contains(id)) throw new ArgumentException("Unknown reference scenario.");
        int separator = id.IndexOf('-');
        if (separator >= 0)
        {
            var reference = Create(id[..separator]);
            var doc = reference.Document;
            bool coupled = id.EndsWith("-coupled", StringComparison.Ordinal);
            var variants = doc.Segments.Select((segment, i) => coupled
                ? segment.WithBending(new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(0.4 + 0.05 * (i % 3))))
                : i % 2 == 0 ? AsManual(segment) : segment);
            return reference with { Document = new EditorDocument(variants, doc.Supports, doc.Loads, doc.NamingState,
                doc.DistributedLoads, doc.SelfWeight, doc.MomentReleases, BeamMechanics.GlobalBending) };
        }

        bool large = id == "large";
        int segments = id == "small" ? 1 : large ? 14 : 4;
        double span = id == "small" ? 6 : large ? 1 : 3;
        var material = new Material("S235JR", Pressure.FromPascals(210e9), Pressure.FromMegapascals(235), MaterialStrengthType.Re);
        var chain = Enumerable.Range(0, segments).Select(i => new EditorSegment(material,
            new RectangularHollowSectionGeometry(M(large ? .06 : .15), M((large ? .10 : .30) + (i % 2) * .02), M(.004), M(.006)),
            new SegmentBending.InstalledGeometry(SectionInstallation.Zero)) { Id = Id(1000 + i), Length = M(span) }).ToArray();
        var supports = Enumerable.Range(0, segments + 1).Select(i => new EditorSupport(Id(2000 + i), M(i * span),
            i == 0 ? SupportType.Pinned : SupportType.Roller, "S" + (i + 1))).ToArray();
        var loads = new List<EditorPointLoad>(); var distributed = new List<EditorDistributedLoad>();
        void ForceAt(double x, double value)
        {
            int n = loads.Count(l => l.Kind == PointLoadKind.Force);
            loads.Add(new EditorPointForce(Id(3000 + n), M(x), Force.FromNewtons(n == 0 ? -10000 : value), "F" + (n + 1)));
        }
        void MomentAt(double x)
        {
            int n = loads.Count(l => l.Kind == PointLoadKind.Moment);
            loads.Add(new EditorPointMoment(Id(4000 + n), M(x), Moment.FromNewtonMeters(2500), "M" + (n + 1)));
        }
        void Uniform(double start, double end, double intensity)
        {
            int n = distributed.Count;
            distributed.Add(new(Id(5000 + n), M(start), M(end), ForcePerLength.FromNewtonsPerMeter(n == 0 ? -2000 : intensity), "q" + (n + 1)));
        }
        if (large)
        {
            // Two connected copies of the existing report overflow reference's seven-span loading pattern.
            double[] positions = [.35, 1, 1.65, 2.3, 2.95, 3.6, 4.25, 4.9, 5.55, 6.2];
            for (int module = 0; module < 2; module++)
            {
                double origin = module * 7;
                for (int i = 0; i < positions.Length; i++) ForceAt(origin + positions[i], -4000 - i * 1000);
                MomentAt(origin + 3.2);
                Uniform(origin + .2, origin + 2.4, -3000);
                Uniform(origin + 3.6, origin + 6.8, -5000);
            }
        }
        else
        {
            for (int i = 0; i < segments; i++)
            {
                ForceAt(i * span + span / 2, -10000 - i * 1000);
                if (i % 2 == 1) MomentAt(i * span + span * .7);
                Uniform(i * span + .2, (i + 1) * span - .2, -2000 - i * 500);
            }
        }
        var naming = new NamingState(supports.Length + 1, loads.Count(l => l.Kind == PointLoadKind.Force) + 1,
            loads.Count(l => l.Kind == PointLoadKind.Moment) + 1, distributed.Count + 1);
        return new(new EditorDocument(chain, supports, loads, naming, distributed), new(),
            new("DEV-75 reference", "Synthetic reference", "DEV-75", "Reference"));
    }
    private static EditorSegment AsManual(EditorSegment segment)
    {
        var axis = segment.Section.GetAxis(SectionAxisDesignation.Y);
        // The contour projection can differ by a few ulps between its symmetric faces.
        var section = new ManualSectionDefinition(segment.Section.Area,
            new ManualSectionAxis(axis.AxisDesignation, axis.SecondMomentOfArea, axis.PositiveSectionModulus));
        return segment.WithSection(section, axis.AxisDesignation, segment.SectionDisplayName);
    }
}

internal static class ReferenceProtocol
{
    public const int Current = 2;
    public const string Angle = "section-installation-angle";

    public static (string Scenario, string Action)[] Select(int version, string selection, string? action = null)
    {
        if (version == 1 && action is not null) throw new InvalidDataException("Action selection requires protocol v2.");
        var pairs = (from scenario in ReferenceScenarios.Select(selection, version)
            from candidate in Actions(version, scenario)
            where action is null || candidate == action
            select (scenario, candidate)).ToArray();
        if (pairs.Length == 0) throw new InvalidDataException("No permitted scenario/action combinations match.");
        return pairs;
    }

    private static string[] Actions(int version, string scenario) =>
        version == 2 && scenario is "small" or "typical" or "small-coupled" or "typical-coupled"
            ? [.. ReferenceActions.Ids, Angle] : ReferenceActions.Ids;
}

internal static class ReferenceActions
{
    public static readonly string[] Ids = ["point-force-value", "first-segment-length", "distributed-load-intensity"];
    public static InteractionAction Kind(string action) => action switch
    {
        "point-force-value" => InteractionAction.PointForce, "first-segment-length" or ReferenceProtocol.Angle => InteractionAction.ProjectSetup,
        "distributed-load-intensity" => InteractionAction.DistributedLoad, _ => throw new ArgumentException("Unknown reference action.")
    };

    public static async Task<Func<Task<bool>>> Prepare(MainWindowViewModel main, string action)
    {
        var editor = main.Editor ?? throw new InvalidOperationException("Missing reference editor.");
        string Input(double value, QuantityKind quantity) => InputQuantityFormatter.FormatExact(value, editor.ResultPresentation.Profile[quantity]);
        switch (action)
        {
            case "point-force-value":
                if (!editor.EditLoad(editor.Document.Loads.First(l => l.Kind == PointLoadKind.Force).Id))
                    throw new InvalidOperationException("Could not edit reference force.");
                editor.LoadDraft!.ValueText = Input(-11000, QuantityKind.TransverseForce);
                return () => Task.FromResult(editor.ConfirmLoad());
            case "first-segment-length":
                main.EditProject();
                var input = main.Setup.Cards[0].LengthInput;
                input.Begin(); input.Text = Input(editor.Document.Segments[0].Length.Meters + .1, QuantityKind.BeamLength);
                if (!input.Confirm()) throw new InvalidOperationException("Reference length draft was rejected.");
                return main.Setup.ConfirmAsync;
            case ReferenceProtocol.Angle:
                main.EditProject();
                main.Setup.SelectedSegmentIndex = 0;
                main.Setup.ShowSections();
                var angle = main.Setup.Definition?.InstallationInput
                    ?? throw new InvalidOperationException("The section has no installation input.");
                angle.PendingText = angle.ConfirmedValue == 0 ? "30" : "45";
                if (!angle.Commit() || !await main.Setup.ConfirmAsync() || !main.Setup.IsOverview)
                    throw new InvalidOperationException("Reference installation draft was rejected.");
                return main.Setup.ConfirmAsync;
            case "distributed-load-intensity":
                if (!editor.EditDistributedLoad(editor.Document.DistributedLoads[0].Id))
                    throw new InvalidOperationException("Could not edit reference distributed load.");
                editor.DistributedLoadDraft!.StartIntensityText = Input(-2200, QuantityKind.DistributedLoad);
                editor.DistributedLoadDraft.EndIntensityText = Input(-2200, QuantityKind.DistributedLoad);
                return () => Task.FromResult(editor.ConfirmDistributedLoad());
            default: throw new ArgumentException("Unknown reference action.");
        }
    }

    public static void AssertReference(MainWindowViewModel main, ProjectState reference, bool primed)
    {
        var session = main.Session ?? throw new InvalidOperationException("Missing reference session.");
        if (!reference.ContentEquals(session.CurrentRevision.State) || session.UndoHistory.Count != 0
            || session.RedoHistory.Count != (primed ? 1 : 0) || main.Editor?.IsEditorNeutral != true)
            throw new InvalidOperationException("Reference state or history changed between iterations.");
    }
}
