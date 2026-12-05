using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Sections;
using SpanDraft.Engineering;
using SpanDraft.Import;

namespace SpanDraft.Desktop;

public sealed class CadImportPreviewWindow : Window
{
    private readonly CadPreviewCanvas canvas = new();
    private readonly ComboBox spaces = new() { MinWidth = 160 };
    private readonly TextBox scale = new() { Text = "0.001", Width = 90 };
    private readonly TextBox connectionTolerance = new() { Text = "0,0001", Width = 90 };
    private readonly CheckBox allowApproximation = new() { Content = "Bogenringe bei Bedarf polygonal aufbereiten" };
    private readonly TextBlock connectionSummary = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly ListBox connectionList = new() { MaxHeight = 160 };
    private readonly List<CheckBox> connectionChecks = [];
    private readonly Button confirmConnections = new() { Content = "Anschlüsse bestätigen und Import testen", IsEnabled = false };
    private CadConnectionProposals? proposals;
    private CadConnectionConfirmation? confirmedConnections;
    private readonly TextBox diagnostics = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 120 };
    private readonly TextBlock results = new() { Text = "Noch kein Import getestet. Datei öffnen, Zeichnungsraum und Elemente auswählen, dann Import testen.", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly SectionPreviewControl preview = new() { Height = 220, Compact = true, IsVisible = false };
    private readonly StackPanel notices = new();
    private readonly CheckBox experiment = new() { Content = "Warnungen isolieren (experimentell, nicht freigegeben)" };
    private readonly List<(CadDiagnostic Diagnostic, CheckBox Check)> eligible = [];
    private CadImportSession? session;
    private CadReadResult? read;
    private ImportEntityId? outer;
    private CadSourceTopologyResult? topology;
    private readonly List<RawBlock> spaceItems = [];
    private bool updating;
    private bool updatingConnectionChecks;

    public CadImportPreviewWindow()
    {
        Title = "CAD-Import – experimentelle Vorschau";
        Width = 1200; Height = 800; MinWidth = 750; MinHeight = 500;
        var open = new Button { Content = "DXF / DWG öffnen" }; open.Click += async (_, _) => await Open();
        var fit = new Button { Content = "Gesamtansicht" }; fit.Click += (_, _) => canvas.Fit();
        var chooseOuter = new CheckBox { Content = "Außenkontur über Kante wählen" };
        chooseOuter.IsCheckedChanged += (_, _) => canvas.ChooseOuter = chooseOuter.IsChecked == true;
        var mode = new CheckBox { Content = "Geschlossene Kontur wählen" };
        mode.IsCheckedChanged += (_, _) => canvas.ChooseComponent = mode.IsChecked == true;
        var reset = new Button { Content = "Auswahl zurücksetzen" }; reset.Click += (_, _) => { outer = null; canvas.ResetSelection(); };
        var import = new Button { Content = "Import testen" }; import.Click += (_, _) => Import();
        var toolbar = new WrapPanel { Margin = new Thickness(8), Orientation = Orientation.Horizontal };
        foreach (var c in new Control[] { open, fit, new TextBlock { Text = " Zeichnungsraum: ", VerticalAlignment = VerticalAlignment.Center }, spaces,
            chooseOuter, mode, reset, new TextBlock { Text = " Meter / Zeichnungseinheit: ", VerticalAlignment = VerticalAlignment.Center }, scale, import }) toolbar.Children.Add(c);
        var side = new StackPanel { Margin = new Thickness(8), Spacing = 6 };
        side.Children.Add(new TextBlock { Text = "Ergebnis", FontWeight = Avalonia.Media.FontWeight.Bold });
        var findConnections = new Button { Content = "Anschlüsse mit aktuellem Maßstab suchen" };
        findConnections.Click += (_, _) => FindConnections();
        var resetConnections = new Button { Content = "Reparaturen zurücksetzen" };
        resetConnections.Click += (_, _) => Changed();
        confirmConnections.Click += (_, _) =>
        {
            if (proposals is null)
                return;
            confirmedConnections = new(proposals, IncludedConnections(), allowApproximation.IsChecked == true);
            Import();
        };
        connectionTolerance.TextChanged += (_, _) => Changed();
        allowApproximation.IsCheckedChanged += (_, _) => UpdateConnections();
        side.Children.Add(new TextBlock { Text = "Anschlusstoleranz (mm)" });
        side.Children.Add(connectionTolerance);
        side.Children.Add(findConnections);
        side.Children.Add(connectionSummary);
        side.Children.Add(connectionList);
        side.Children.Add(allowApproximation);
        side.Children.Add(confirmConnections);
        side.Children.Add(resetConnections);
        side.Children.Add(results); side.Children.Add(preview); side.Children.Add(experiment); side.Children.Add(notices);
        side.Children.Add(new TextBlock { Text = "Diagnosen", FontWeight = Avalonia.Media.FontWeight.Bold });
        var copyDiagnostics = new Button { Content = "Diagnosen kopieren" };
        copyDiagnostics.Click += async (_, _) =>
        {
            try { if (Clipboard is { } clipboard) await clipboard.SetTextAsync(diagnostics.Text ?? ""); }
            catch (Exception ex) { results.Text = $"Kopieren fehlgeschlagen: {ex.Message}"; }
        };
        side.Children.Add(copyDiagnostics); side.Children.Add(diagnostics);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,350") };
        grid.Children.Add(canvas);
        var scroll = new ScrollViewer { Content = side, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        Grid.SetColumn(scroll, 1); grid.Children.Add(scroll);
        var dock = new DockPanel(); DockPanel.SetDock(toolbar, Dock.Top); dock.Children.Add(toolbar); dock.Children.Add(grid); Content = dock;
        spaces.SelectionChanged += (_, _) => { if (!updating) { canvas.Space = SelectedSpace; canvas.Fit(); Changed(); } };
        scale.TextChanged += (_, _) => Changed();
        experiment.IsCheckedChanged += (_, _) => Changed();
        canvas.SelectionChanged += Changed;
        canvas.OuterChosen += id => { outer = id; Changed(); };
    }

    private RawBlockId? SelectedSpace => spaces.SelectedIndex > 0 && spaces.SelectedIndex <= spaceItems.Count ? spaceItems[spaces.SelectedIndex - 1].Id : null;
    private async Task Open()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "CAD-Datei öffnen", AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("CAD") { Patterns = ["*.dxf", "*.dwg"] }] });
        if (files.Count == 0) return;
        try
        {
            var file = files[0]; var format = file.Name.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase) ? CadFormat.Dwg : CadFormat.Dxf;
            read = CadReaders.CreateDefault().Read(await file.OpenReadAsync(), format);
            session = read.Document is { } doc ? CadImportSession.Create(doc, new CadImportParameters(.00001)) : null;
            eligible.Clear(); notices.Children.Clear(); outer = null; canvas.Clear();
            updating = true; spaceItems.Clear(); spaces.Items.Clear(); spaces.Items.Add("Alle Zeichnungsräume");
            if (session is not null)
            {
                foreach (var block in session.Document.Blocks.Where(b => b.Kind is RawBlockKind.ModelSpace or RawBlockKind.PaperSpace))
                { spaceItems.Add(block); spaces.Items.Add(block.Name); }
                foreach (var d in session.Document.Diagnostics.Where(IsKnownNotice))
                {
                    var check = new CheckBox { Content = d.ReaderMessage, IsChecked = false };
                    check.IsCheckedChanged += (_, _) => Changed(); eligible.Add((d, check)); notices.Children.Add(check);
                }
                var curves = CadCurveDerivation.Derive(session.Placement, .01);
                canvas.SetGeometry(session.Placement, curves);
            }
            spaces.SelectedIndex = spaceItems.Count == 1 ? 1 : 0; updating = false; canvas.Space = SelectedSpace; canvas.Fit(); Changed();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        { diagnostics.Text = $"Datei konnte nicht geöffnet werden: {ex.Message}"; }
    }

    private CadImportDecisions Decisions(CadImportSession active)
    {
        var chosen = canvas.Selected.ToImmutableHashSet();
        var selectedSpaces = active.Placement.Entities.Where(e => chosen.Contains(e.Id)).Select(e => e.Space).Distinct().ToArray();
        var space = SelectedSpace ?? (selectedSpaces.Length == 1 ? selectedSpaces[0] : (RawBlockId?)null);
        var decision = new CadImportDecisions(space) { SelectedElements = chosen, OuterBoundarySource = outer, Revision = active.Revision };
        if (space is { } confirmedSpace && double.TryParse(scale.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) && value > 0)
            decision = decision with { Scale = new(confirmedSpace, value) };
        return decision;
    }

    private void Changed()
    {
        if (updating) return;
        proposals = null;
        confirmedConnections = null;
        connectionChecks.Clear();
        connectionList.Items.Clear();
        connectionSummary.Text = "";
        confirmConnections.IsEnabled = false;
        canvas.ProposedJoints = [];
        preview.Geometry = null; preview.IsVisible = false;
        if (session is null) { results.Text = "Noch keine Datei geöffnet."; ShowDiagnostics(); return; }
        results.Text = $"Noch kein Import getestet. Ausgewählte Elemente: {canvas.Selected.Count}. " +
            (SelectedSpace is null ? "Bitte einen Zeichnungsraum wählen. " : "") +
            (outer is null ? "Außenkontur bei Bedarf über eine Kante wählen. " : "Außenkontur gewählt. ") +
            "Anschließend auf ‚Import testen‘ klicken.";
        topology = CadSourceTopology.Analyze(session, Decisions(session));
        var previewTopology = CadSourceTopology.Analyze(session, new CadImportDecisions(SelectedSpace));
        canvas.Components = previewTopology.Components;
        canvas.OpenNodes = topology.Nodes.Where(n => n.Endpoints.Length == 1).Select(n => n.Point).ToArray();
        canvas.InvalidateVisual(); ShowDiagnostics();
    }

    private void ShowDiagnostics(string? additional = null)
    {
        var blockers = new List<string>();
        var noticesList = new List<string>();
        if (read is not null) { noticesList.Add($"Reader: {read.Status}"); noticesList.AddRange(read.Diagnostics.Select(d => $"{d.Severity} {d.Code}: {d.Description} {d.ReaderMessage}")); }
        if (session is not null)
        {
            noticesList.Add($"Platzierung: {session.Placement.Status}");
            noticesList.AddRange(session.Placement.Diagnostics.Select(d => $"{d.Issue} {d.Subject}: {d.Description}"));
            noticesList.AddRange(canvas.DerivationDiagnostics);
            noticesList.AddRange(session.Placement.Entities.Where(e => e.State is PlacedEntityState.Unavailable or PlacedEntityState.Deferred or PlacedEntityState.Partial)
                .Select(e => $"Nicht vollständig darstellbar: {e.Source.Origin.SourceType}, {e.Id}, {e.State}"));
        }
        if (topology is not null) { blockers.Add($"Topologie: {topology.Status}"); blockers.AddRange(topology.Findings.Select(f => $"{f.Issue}: {f.Subject} {f.RawDiagnostic?.Description} {f.CurveDiagnostic?.Description}")); }
        static string Group(IEnumerable<string> lines) => string.Join(Environment.NewLine, lines.GroupBy(x => x).Select(g => g.Count() == 1 ? g.Key : $"{g.Key} (×{g.Count()})"));
        diagnostics.Text = "Aktuelle Blocker der Auswahl\n" + Group(blockers) + "\n\nAllgemeine Reader- und Darstellungshinweise\n" + Group(noticesList) +
            "\n\nErgebnis des letzten Importversuchs\n" + (additional ?? "Noch kein Importversuch.");
    }

    private bool TryConnectionTolerance(out double meters)
    {
        var value = connectionTolerance.Text?.Replace(',', '.');
        bool valid = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double millimeters);
        meters = millimeters / 1000;
        return valid && double.IsFinite(meters) && meters > 0;
    }

    private void FindConnections()
    {
        Changed();
        if (session is null || experiment.IsChecked == true || !TryConnectionTolerance(out double tolerance))
        {
            connectionSummary.Text = experiment.IsChecked == true
                ? "Für Anschlussvorschläge die experimentelle Warnungsisolierung deaktivieren."
                : "Zeichnung öffnen und eine positive Anschlusstoleranz eingeben.";
            return;
        }
        var candidate = CadContourCandidate.Derive(session, Decisions(session) with { ConnectionToleranceMeters = tolerance });
        proposals = candidate.ConnectionProposals;
        if (proposals is null)
        {
            connectionSummary.Text = "Anschlüsse konnten nicht ermittelt werden. Auswahl, Maßstab und Diagnosen prüfen.";
            ShowDiagnostics(string.Join("\n", candidate.Findings));
            return;
        }
        foreach (var proposal in proposals.Items)
        {
            var check = new CheckBox
            {
                IsChecked = true,
                Content = $"{connectionChecks.Count + 1}. {proposal.Kind switch { CadConnectionKind.Approximation => "Polygonal", CadConnectionKind.QuarterArc => "Viertelkreisgruppe", _ => "Endpunkte vereinen" }} · {Millimeters(proposal.DisplacementBoundMeters)} mm",
            };
            check.IsCheckedChanged += (_, _) =>
            {
                if (updatingConnectionChecks)
                    return;
                if (proposal.Kind == CadConnectionKind.QuarterArc)
                {
                    updatingConnectionChecks = true;
                    for (int i = 0; i < connectionChecks.Count; i++)
                        if (proposals.Items[i].Kind == CadConnectionKind.QuarterArc)
                            connectionChecks[i].IsChecked = check.IsChecked;
                    updatingConnectionChecks = false;
                }
                UpdateConnections();
            };
            connectionChecks.Add(check);
            connectionList.Items.Add(check);
        }
        UpdateConnections();
    }

    private ImmutableHashSet<int> IncludedConnections() =>
        Enumerable.Range(0, connectionChecks.Count).Where(i => connectionChecks[i].IsChecked == true).ToImmutableHashSet();

    private void UpdateConnections()
    {
        if (proposals is null)
            return;
        confirmedConnections = null;
        preview.Geometry = null;
        preview.IsVisible = false;
        results.Text = "Anschlüsse zur Prüfung ausgewählt.";
        var included = IncludedConnections();
        var shown = included.Order().Select(i => proposals.Items[i]).ToArray();
        canvas.ProposedJoints = shown.SelectMany(p => new[] { p.FirstOriginal, p.SecondOriginal }).ToArray();
        canvas.InvalidateVisual();
        double maximum = shown.Length == 0 ? 0 : shown.Max(p => p.DisplacementBoundMeters);
        connectionSummary.Text = $"{included.Count} von {proposals.Items.Length} Vorschlägen · max. {Millimeters(maximum)} mm\n" +
            $"{proposals.ConflictCount} freie Endpunkte mit Konflikt";
        confirmConnections.IsEnabled = included.Count > 0 &&
            (allowApproximation.IsChecked == true || shown.All(p => p.Kind != CadConnectionKind.Approximation));
    }

    private static string Millimeters(double meters) => (meters * 1000).ToString("G5", CultureInfo.CurrentCulture);

    private void Import()
    {
        if (session is null) return;
        var active = session;
        var isolated = experiment.IsChecked == true ? eligible.Where(x => x.Check.IsChecked == true).Select(x => x.Diagnostic).ToHashSet<CadDiagnostic>(ReferenceEqualityComparer.Instance) : [];
        if (experiment.IsChecked == true)
        {
            var copy = session.Document with { Diagnostics = [.. session.Document.Diagnostics.Where(d => !isolated.Contains(d))] };
            active = CadImportSession.Create(copy, new CadImportParameters(.00001));
        }
        var choices = Decisions(active);
        if (confirmedConnections is { } confirmation && TryConnectionTolerance(out double tolerance))
            choices = choices with { ConnectionToleranceMeters = tolerance, Connections = confirmation };
        var candidate = CadContourCandidate.Derive(active, choices);
        var result = CadSectionMeasurement.Import(active, choices);
        var label = experiment.IsChecked == true ? "EXPERIMENTELL – NICHT FREIGEGEBEN\n" : "";
        var extra = label + $"Kontur: {candidate.Status}\n" + string.Join("\n", candidate.Findings.Select(f => f.ToString())) +
            $"\nImport: {result.Status}\n" + string.Join("\n", result.Geometry.Findings.Select(f => f.ToString())) +
            "\n" + string.Join("\n", result.Geometry.CurveDiagnostics.Select(f => f.ToString())) + "\n" + result.CoreRefusal +
            "\nIsolierte Diagnosen:\n" + string.Join("\n", isolated.Select(d => d.ReaderMessage));
        preview.Geometry = null; preview.IsVisible = false;
        results.Text = label + (result.Status switch
        {
            CadSectionImportStatus.Verified when result.Section is not null => "Import erfolgreich.\n",
            CadSectionImportStatus.DecisionRequired => "Import noch nicht möglich: Eine Entscheidung oder Eingabe fehlt. Details stehen unter Diagnosen.\n",
            CadSectionImportStatus.Blocked => "Import abgelehnt: Die Geometrie oder ihre Vollständigkeit konnte nicht bestätigt werden. Details stehen unter Diagnosen.\n",
            CadSectionImportStatus.ResourceFailure => "Import abgebrochen: Das Verarbeitungslimit wurde erreicht. Details stehen unter Diagnosen.\n",
            CadSectionImportStatus.Cancelled => "Import abgebrochen.\n",
            _ => "Kein Querschnitt erzeugt. Details stehen unter Diagnosen.\n"
        });
        if (result.Section is { } section)
        {
            preview.Geometry = SectionPreviewGeometryResolver.FromSection(section);
            preview.IsVisible = true;
            if (result.Geometry.Snapshot is { Summary: var summary } && confirmedConnections is not null)
                results.Text += $"{summary.MergeCount} Endpunktvereinigungen · {summary.QuarterArcRepairCount} Viertelkreise · " +
                    $"{summary.ApproximationSegmentCount} approximierte Segmente\n" +
                    $"Reparatur {Millimeters(summary.RepairBoundMeters)} mm · " +
                    $"Approximation {Millimeters(summary.Stage5BoundMeters)} mm · Umrechnung {Millimeters(summary.ConversionBoundMeters)} mm\n" +
                    $"Gesamtgrenze {Millimeters(summary.TotalBoundMeters)} / {Millimeters(summary.ContourToleranceMeters)} mm\n";
            var p = section.GeometryProperties;
            results.Text += $"A = {p.Area.SquareMillimeters:G8} mm²\nSchwerpunkt y/z = {p.Centroid.Y.Meters * 1000:G8} / {p.Centroid.Z.Meters * 1000:G8} mm\nIy = {p.Iy.MillimetersToTheFourth:G8} mm⁴\nIz = {p.Iz.MillimetersToTheFourth:G8} mm⁴\nIyz = {p.Iyz.MillimetersToTheFourth:G8} mm⁴";
        }
        ShowDiagnostics(extra);
    }

    private static bool IsKnownNotice(CadDiagnostic d) => d is { Code: CadDiagnosticCode.ReaderNotice, Severity: CadDiagnosticSeverity.Warning,
        Step: CadReadStep.Reader, Impact: CadImpact.ContourCompletenessUncertain, Scope: { Block: null, Entity: null }, ReaderException: null, ReaderMessage: { } message } &&
        (Regex.IsMatch(message, @"\AEntry without a name found in STYLE at line [0-9]+\z") || message is
        "Unlisted object with DXF name ACDBDETAILVIEWSTYLE has been read as an UnknownNonGraphicalObject" or
        "Unlisted object with DXF name ACDBSECTIONVIEWSTYLE has been read as an UnknownNonGraphicalObject" or
        "NonGraphicalObject not supported read as an UnknownNonGraphicalObject: ACDBDETAILVIEWSTYLE" or
        "NonGraphicalObject not supported read as an UnknownNonGraphicalObject: ACDBSECTIONVIEWSTYLE" or
        "NonGraphicalObject not supported read as an UnknownNonGraphicalObject: CELLSTYLEMAP" or
        "[ACDBDETAILVIEWSTYLE] Unidentified subclass AcDbModelDocViewStyle" or "[ACDBDETAILVIEWSTYLE] Unidentified subclass AcDbDetailViewStyle" or
        "[ACDBSECTIONVIEWSTYLE] Unidentified subclass AcDbModelDocViewStyle" or "[ACDBSECTIONVIEWSTYLE] Unidentified subclass AcDbSectionViewStyle" or
        "[CELLSTYLEMAP] Unidentified subclass AcDbCellStyleMap");
}
