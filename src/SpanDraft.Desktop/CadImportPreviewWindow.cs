using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Sections;
using SpanDraft.Engineering;
using SpanDraft.Import;

namespace SpanDraft.Desktop;

public sealed class CadImportPreviewWindow : Window
{
    private readonly CadPreviewCanvas canvas = new();
    private readonly ComboBox spaces = new() { MinWidth = 160 };
    private readonly ComboBox unit = new() { ItemsSource = new[] { "mm", "cm", "m", "inch" }, SelectedIndex = 0, Width = 75 };
    private readonly TextBox scale = new() { Text = "1:1", Width = 80 };
    private readonly TextBlock scaleEvidence = Wrapped();
    private readonly TextBlock extent = Wrapped();
    private readonly TextBox contourTolerance = new() { Text = "0,01", Width = 90 };
    private readonly TextBox connectionTolerance = new() { Text = "0,0001", Width = 90 };
    private readonly TextBox planeTolerance = new() { Text = "0,0001", Width = 90 };
    private readonly Button open = new() { Content = "DXF / DWG öffnen" };
    private readonly Button prepare = new() { Content = "Querschnitt automatisch aufbereiten", IsEnabled = false };
    private readonly Button cancel = new() { Content = "Abbrechen", IsVisible = false };
    private readonly ProgressBar progress = new() { IsIndeterminate = true, IsVisible = false };
    private readonly TextBlock phase = Wrapped();
    private readonly StackPanel preparation = new() { Spacing = 4, IsVisible = false };
    private readonly ListBox connectionList = new() { MaxHeight = 155 };
    private readonly List<CheckBox> connectionChecks = [];
    private readonly Button approve = new() { Content = "Geometrische Änderungen bestätigen" };
    private readonly TextBlock actionSummary = Wrapped();
    private readonly TextBlock outcome = Wrapped();
    private readonly TextBox diagnostics = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 100 };
    private readonly SectionPreviewControl preview = new() { Height = 220, Compact = true, IsVisible = false };
    private readonly List<RawBlock> spaceItems = [];
    private Dictionary<RawBlockId, ImmutableArray<CadSourceComponent>> components = [];
    private CadReadResult? read;
    private CadImportSession? session;
    private ImportEntityId? outer;
    private CadPreparationPlan? plan;
    private double[] scaleFactors = [];
    private CancellationTokenSource? active;
    private long revision;
    private bool updating;
    private bool closed;

    public CadImportPreviewWindow()
    {
        Title = "CAD-Import – experimentelle Vorschau";
        Width = 1200; Height = 800; MinWidth = 750; MinHeight = 500;
        var toolbar = new WrapPanel { Margin = new Thickness(8), Orientation = Orientation.Horizontal };
        var fit = new Button { Content = "Gesamtansicht" };
        var chooseOuter = new CheckBox { Content = "Außenkontur über Kante wählen" };
        var chooseComponent = new CheckBox { Content = "Geschlossene Kontur wählen" };
        var reset = new Button { Content = "Auswahl zurücksetzen" };
        foreach (var control in new Control[] { open, fit, new TextBlock { Text = " Ansicht: ", VerticalAlignment = VerticalAlignment.Center },
            spaces, chooseOuter, chooseComponent, reset, prepare, cancel })
            toolbar.Children.Add(control);

        var side = new StackPanel { Margin = new Thickness(8), Spacing = 6 };
        side.Children.Add(Labelled("Zeichnungseinheit", unit));
        side.Children.Add(Labelled("Maßstab Zeichnung : tatsächlich", scale));
        var preparationHint = Wrapped();
        preparationHint.Text = "Konturen werden bei Bedarf innerhalb der eingestellten Toleranzen aufbereitet. Offene oder mehrdeutige Anschlüsse werden zur Prüfung angezeigt.";
        side.Children.Add(preparationHint);
        side.Children.Add(scaleEvidence);
        side.Children.Add(extent);
        side.Children.Add(Labelled("Konturtoleranz (mm)", contourTolerance));
        side.Children.Add(Labelled("Anschlusstoleranz (mm)", connectionTolerance));
        side.Children.Add(Labelled("Ebenentoleranz (mm)", planeTolerance));
        side.Children.Add(progress);
        side.Children.Add(phase);
        preparation.Children.Add(actionSummary);
        preparation.Children.Add(connectionList);
        preparation.Children.Add(approve);
        side.Children.Add(preparation);
        side.Children.Add(outcome);
        side.Children.Add(preview);
        side.Children.Add(new Expander { Header = "Technische Diagnosen", Content = diagnostics });
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,350") };
        grid.Children.Add(canvas);
        var scroll = new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetColumn(scroll, 1);
        grid.Children.Add(scroll);
        var dock = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        dock.Children.Add(toolbar);
        dock.Children.Add(grid);
        Content = dock;

        open.Click += async (_, _) => await OpenAsync();
        prepare.Click += async (_, _) => await PrepareAsync();
        approve.Click += async (_, _) =>
        {
            if (plan is { } proposal)
                await PrepareAsync(new(proposal, IncludedConnections()));
        };
        cancel.Click += (_, _) => CancelCurrent();
        fit.Click += (_, _) => canvas.Fit();
        reset.Click += (_, _) => { outer = null; canvas.ResetSelection(); };
        chooseOuter.IsCheckedChanged += (_, _) => canvas.ChooseOuter = chooseOuter.IsChecked == true;
        chooseComponent.IsCheckedChanged += (_, _) => canvas.ChooseComponent = chooseComponent.IsChecked == true;
        spaces.SelectionChanged += (_, _) => ApplyView();
        unit.SelectionChanged += (_, _) => InvalidateInput();
        scale.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) InvalidateInput(); };
        foreach (var input in new[] { contourTolerance, connectionTolerance, planeTolerance })
            input.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) InvalidateInput(); };
        canvas.SelectionChanged += InvalidateSelection;
        canvas.OuterChosen += id => { outer = id; InvalidateSelection(); };
        Closed += (_, _) => { closed = true; revision++; active?.Cancel(); };
        InvalidateInput();
    }

    private static TextBlock Wrapped() => new() { TextWrapping = TextWrapping.Wrap };

    private static StackPanel Labelled(string name, Control input) =>
        new() { Spacing = 2, Children = { new TextBlock { Text = name }, input } };

    private void ApplyView()
    {
        if (updating)
            return;
        canvas.Space = spaces.SelectedIndex > 0 ? spaceItems[spaces.SelectedIndex - 1].Id : null;
        canvas.Components = canvas.Space is { } space ? components.GetValueOrDefault(space, []) :
            components.Values.SelectMany(items => items).ToArray();
        canvas.Fit();
    }

    private void InvalidateSelection()
    {
        scaleFactors = [];
        InvalidateInput();
    }

    private void InvalidateInput()
    {
        if (updating)
            return;
        revision++;
        active?.Cancel();
        ResetResult();
        ShowScaleEvidence();
        outcome.Text = session is null ? "Noch keine CAD-Datei geöffnet." :
            $"Ausgewählte Elemente: {canvas.Selected.Count}. Einheit und Maßstab prüfen und Aufbereitung starten.";
        ShowDiagnostics();
    }

    private void ResetResult()
    {
        plan = null;
        preparation.IsVisible = false;
        actionSummary.Text = "";
        connectionList.Items.Clear();
        connectionChecks.Clear();
        preview.Geometry = null;
        preview.IsVisible = false;
        ShowIndicativeExtent();
        canvas.OpenNodes = [];
        canvas.ProposedJoints = [];
        canvas.InvalidateVisual();
    }

    private void ShowIndicativeExtent()
    {
        extent.Text = "";
        if (canvas.SelectionBounds is not { } bounds || !TryScale(out var drawingScale) ||
            !drawingScale.TryMetersPerDrawingUnit(out double factor))
            return;

        double width = (bounds.MaxX - bounds.MinX) * factor;
        double height = (bounds.MaxY - bounds.MinY) * factor;
        if (double.IsFinite(width * 1000) && double.IsFinite(height * 1000))
            extent.Text = $"Außenabmessungen aus Vorschau (ca.): {Mm(width)} × {Mm(height)} mm";
    }

    private void ShowScaleEvidence(CadContourCandidateResult? candidate = null)
    {
        if (session is null)
        {
            scaleEvidence.Text = "";
            return;
        }

        bool known = session.Document.Header.InsertionUnits is { Presence: RawPresence.Stored, Value: 4 or 5 or 6 or 1 };
        scaleEvidence.Text = known ? "Einheit aus dem DXF/DWG-Header vorgeschlagen." :
            "Zeichnungseinheit unbekannt oder nicht unterstützt. Millimeter ist der Vorschlag.";
        if (candidate is not null)
            scaleFactors = candidate.ScaleCandidates
                .Where(c => c.Evidence.Any(e => e.Kind != CadScaleEvidenceKind.MillimeterFallback))
                .Select(c => c.MetersPerDrawingUnit).ToArray();
        if (scaleFactors.Length > 0)
        {
            string label = scaleFactors.Length > 1 ? "Abweichende Maßstabshinweise" : "Maßstabshinweis aus Header oder Bemaßung";
            scaleEvidence.Text += $"\n{label}: {string.Join(" / ", scaleFactors.Select(Mm))} mm je Zeichnungseinheit.";
        }
    }

    private void CancelCurrent()
    {
        active?.Cancel();
        cancel.IsEnabled = false;
        phase.Text = "Abbruch angefordert. Der synchrone Reader beendet gegebenenfalls noch seinen aktuellen Schritt.";
    }

    private async Task OpenAsync()
    {
        if (active is not null)
            return;
        open.IsEnabled = prepare.IsEnabled = approve.IsEnabled = false;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "CAD-Datei öffnen", AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("CAD") { Patterns = ["*.dxf", "*.dwg"] }],
            });
            if (closed || files.Count == 0)
                return;
            var file = files[0];
            var format = file.Name.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase) ? CadFormat.Dwg : CadFormat.Dxf;
            await using var stream = await file.OpenReadAsync();
            if (closed) return;
            await LoadAsync(token => CadReaders.CreateDefault().Read(stream, format, token));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            outcome.Text = $"Datei konnte nicht geöffnet werden: {ex.Message}";
        }
        finally
        {
            if (active is null)
                SetBusy(false);
        }
    }

    internal Task LoadDrawingAsync(CadReadResult drawing) => LoadAsync(_ => drawing);

    private Task LoadAsync(Func<CancellationToken, CadReadResult> load)
    {
        if (active is not null)
            return Task.CompletedTask;
        session = null;
        read = null;
        outer = null;
        scaleFactors = [];
        canvas.Clear();
        ResetResult();
        ShowScaleEvidence();
        return RunInBackground("CAD-Datei einlesen …", (token, report) =>
        {
            var drawing = load(token);
            token.ThrowIfCancellationRequested();
            if (drawing.Document is not { } raw)
                return (drawing, null, null, new Dictionary<RawBlockId, ImmutableArray<CadSourceComponent>>());

            report.Report("Geometrie platzieren und Vorschau vorbereiten …");
            var placed = CadImportSession.Create(raw, token);
            var curves = CadCurveDerivation.Derive(placed.Placement, .01, token);
            var geometry = CadPreviewCanvas.PrepareGeometry(placed.Placement, curves, token);
            var graphs = new Dictionary<RawBlockId, ImmutableArray<CadSourceComponent>>();
            foreach (var block in DrawingSpaces(raw))
            {
                token.ThrowIfCancellationRequested();
                graphs.Add(block.Id, CadSourceTopology.Analyze(placed, new(block.Id), token).Components);
            }
            return (drawing, (CadImportSession?)placed, (CadPreviewCanvas.Geometry?)geometry, graphs);
        }, result =>
        {
            (read, session, var curves, components) = result;
            updating = true;
            spaceItems.Clear();
            if (session?.Document is { } raw)
                spaceItems.AddRange(DrawingSpaces(raw));
            spaces.ItemsSource = new[] { "Alle Zeichnungsräume" }.Concat(spaceItems.Select(block => block.Name)).ToArray();
            spaces.SelectedIndex = spaceItems.Count == 1 ? 1 : 0;
            if (curves is not null)
                canvas.SetGeometry(curves);
            int? code = session?.Document.Header.InsertionUnits is { Presence: RawPresence.Stored, Value: var stored } ? stored : null;
            unit.SelectedIndex = code switch { 4 => 0, 5 => 1, 6 => 2, 1 => 3, _ => 0 };
            scale.Text = "1:1";
            ShowScaleEvidence();
            updating = false;
            ApplyView();
            outcome.Text = session is null ? $"Einlesen beendet ({read.Status}). Details unter Technische Diagnosen." :
                "Geometrie auswählen und Einheit sowie Maßstab prüfen.";
            ShowDiagnostics();
        });
    }

    private static IEnumerable<RawBlock> DrawingSpaces(RawCadDocument document) =>
        document.Blocks.Where(b => b.Kind is RawBlockKind.ModelSpace or RawBlockKind.PaperSpace);

    internal Task PrepareAsync(CadPreparationApproval? approval = null)
    {
        if (active is not null || session is null)
            return Task.CompletedTask;
        if (!TryScale(out var drawingScale))
            return InputRequired("Eine Zeichnungseinheit und ein gültiges positives Verhältnis eingeben.");
        if (!TryTolerance(contourTolerance.Text, out double contour) ||
            !TryTolerance(connectionTolerance.Text, out double connection) ||
            !TryTolerance(planeTolerance.Text, out double plane))
            return InputRequired("Alle drei geometrischen Toleranzen müssen positiv und endlich sein.");
        var selected = canvas.Selected.ToImmutableHashSet();
        if (selected.Count == 0)
            return InputRequired("Die Materialkonturen in der Vorschau auswählen.");
        var placed = session = session.WithParameters(new CadImportParameters(contour));
        var decisions = new CadImportDecisions
        {
            SelectedElements = selected, OuterBoundarySource = outer, Revision = placed.Revision,
        };
        var tolerances = new CadPreparationTolerances(connection, plane);
        ResetResult();
        return RunInBackground("Aufbereitung läuft …", (token, report) =>
        {
            var watch = Stopwatch.StartNew();
            var measured = CadSectionMeasurement.ImportAutomatic(placed, decisions, drawingScale, tolerances, approval,
                new PhaseReporter(report), token);
            return (measured, watch.Elapsed);
        }, result => ShowResult(result.measured, result.Elapsed, contour));
    }

    private Task InputRequired(string message)
    {
        ResetResult();
        outcome.Text = $"Nutzerentscheidung erforderlich. {message}";
        ShowDiagnostics();
        return Task.CompletedTask;
    }

    private async Task RunInBackground<T>(string text, Func<CancellationToken, IProgress<string>, T> work, Action<T> publish)
    {
        using var cancellation = new CancellationTokenSource();
        active = cancellation;
        var inputRevision = revision;
        SetBusy(true);
        phase.Text = text;
        outcome.Text = "Aufbereitung läuft.";
        var report = new UiProgress(message =>
        {
            if (active == cancellation && revision == inputRevision && !cancellation.IsCancellationRequested)
                phase.Text = message;
        });
        try
        {
            var result = await Task.Run(() => work(cancellation.Token, report), cancellation.Token);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (inputRevision != revision)
                    return;
                if (cancellation.IsCancellationRequested)
                    outcome.Text = "Import abgebrochen.";
                else
                    publish(result);
            });
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (inputRevision == revision)
                    outcome.Text = "Import abgebrochen.";
            });
        }
        catch (Exception ex)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (inputRevision != revision)
                    return;
                ResetResult();
                outcome.Text = "Import blockiert. Ein Verarbeitungsfehler ist aufgetreten.";
                ShowDiagnostics(ex.Message);
            });
        }
        finally
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                active = null;
                SetBusy(false);
            });
        }
    }

    private sealed class UiProgress(Action<string> update) : IProgress<string>
    {
        public void Report(string value) => Dispatcher.UIThread.Post(() => update(value));
    }

    private void SetBusy(bool busy)
    {
        open.IsEnabled = !busy;
        prepare.IsEnabled = !busy && session is not null;
        cancel.IsVisible = busy;
        cancel.IsEnabled = busy;
        progress.IsVisible = busy;
        if (!busy)
            phase.Text = "";
        UpdateApproval();
    }

    private sealed class PhaseReporter(IProgress<string> progress) : IProgress<CadImportPhase>
    {
        public void Report(CadImportPhase value) => progress.Report(value switch
        {
            CadImportPhase.Analyze => "Auswahl, Quellen und Konturen analysieren …",
            CadImportPhase.Plane => "Gemeinsame Konturebene nachweisen …",
            CadImportPhase.Connections => "Offene Anschlüsse prüfen …",
            CadImportPhase.Conversion => "Kurven analytisch konvertieren und bei Bedarf approximieren …",
            CadImportPhase.Topology => "Topologie und Materialregionen validieren …",
            CadImportPhase.Core => "Querschnitt berechnen …",
            _ => "Aufbereitung läuft …",
        });
    }

    private bool TryScale(out CadDrawingScale drawingScale)
    {
        drawingScale = default;
        if (unit.SelectedIndex is < 0 or > 3 || scale.Text?.Split(':') is not [var drawing, var actual] ||
            !TryPositive(drawing, out double from) || !TryPositive(actual, out double to))
            return false;
        drawingScale = new((CadDrawingUnit)unit.SelectedIndex, from, to);
        return drawingScale.TryMetersPerDrawingUnit(out _);
    }

    private static bool TryPositive(string? text, out double value) =>
        double.TryParse(text?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
        double.IsFinite(value) && value > 0;

    private static bool TryTolerance(string? text, out double meters)
    {
        meters = TryPositive(text, out double mm) ? mm / 1000 : 0;
        return meters > 0;
    }

    private static string Mm(double meters) => (meters * 1000).ToString("G6", CultureInfo.CurrentCulture);

    private ImmutableHashSet<int> IncludedConnections() =>
        Enumerable.Range(0, connectionChecks.Count).Where(i => connectionChecks[i].IsChecked == true).ToImmutableHashSet();

    private void UpdateApproval()
    {
        var included = IncludedConnections();
        approve.IsEnabled = active is null && plan is not null && included.Count != 0;
        if (plan is null)
            return;
        var proposals = plan.Connections;
        var selected = included.Order().Select(i => proposals.Items[i]).ToArray();
        canvas.ProposedJoints = selected.SelectMany(p => new[] { p.FirstOriginal, p.SecondOriginal }).ToArray();
        canvas.InvalidateVisual();
        double maximum = selected.Length == 0 ? 0 : selected.Max(p => p.DisplacementBoundMeters);
        int covered = selected.SelectMany(p => new[] { p.First, p.Second }).Distinct().Count();
        actionSummary.Text = $"{proposals.Items.Length} Reparaturen vorgeschlagen · {selected.Length} gewählt · max. {Mm(maximum)} mm\n" +
            $"Offene Endpunkte: {canvas.OpenNodes.Length} · ohne gewählten Vorschlag: {Math.Max(0, canvas.OpenNodes.Length - covered)} · Konflikte: {proposals.ConflictCount}";
    }

    private void ShowPlan(CadPreparationPlan proposed)
    {
        plan = proposed;
        preparation.IsVisible = true;
        var proposals = proposed.Connections;
        bool grouping = false;
        foreach (var proposal in proposals.Items)
        {
            var check = new CheckBox
            {
                IsChecked = true,
                Content = $"{connectionChecks.Count + 1}. {(proposal.Kind switch
                {
                    CadConnectionKind.QuarterArc => "Viertelkreis",
                    CadConnectionKind.Approximation => "Endpunkt, polygonale Ausgabe",
                    _ => "Endpunkte vereinen",
                })} · {Mm(proposal.DisplacementBoundMeters)} mm",
            };
            check.IsCheckedChanged += (_, _) =>
            {
                if (grouping)
                    return;
                if (proposal.Kind == CadConnectionKind.QuarterArc)
                {
                    grouping = true;
                    for (int i = 0; i < connectionChecks.Count; i++)
                        if (proposals.Items[i].Kind == CadConnectionKind.QuarterArc)
                            connectionChecks[i].IsChecked = check.IsChecked;
                    grouping = false;
                }
                UpdateApproval();
            };
            connectionChecks.Add(check);
            connectionList.Items.Add(check);
        }
        UpdateApproval();
    }

    private void ShowResult(CadMeasuredSection measured, TimeSpan elapsed, double contour)
    {
        var result = measured.Geometry;
        var candidate = result.Candidate;
        if (candidate?.PhysicalExtentMeters is { } size)
            extent.Text = $"Ausgewählte Außenabmessungen: {Mm(size.X)} × {Mm(size.Y)} mm";
        ShowScaleEvidence(candidate);
        canvas.OpenNodes = candidate?.Nodes.Where(n => n.Endpoints.Length == 1).Select(n => n.Point).ToArray() ?? [];
        canvas.InvalidateVisual();
        outcome.Text = measured.Status switch
        {
            CadSectionImportStatus.Verified when measured.Section is not null => "Import vollständig verifiziert.",
            CadSectionImportStatus.Cancelled => "Import abgebrochen.",
            CadSectionImportStatus.DecisionRequired => "Nutzerentscheidung erforderlich.",
            CadSectionImportStatus.ResourceFailure => "Import blockiert. Verarbeitungslimit erreicht.",
            _ => "Import blockiert.",
        };
        outcome.Text += $"\nReader: {read?.Status} · Platzierung: {session?.Placement.Status} · Konturketten: {candidate?.Chains.Length ?? 0}\n" +
            $"Offene Endpunkte: {canvas.OpenNodes.Length} · Importlaufzeit: {elapsed.TotalMilliseconds:F0} ms";
        if (candidate?.Preparation is { } proposed && measured.Status == CadSectionImportStatus.DecisionRequired)
            ShowPlan(proposed);
        if (measured.Section is { } section && result.Snapshot is { } snapshot)
        {
            preview.Geometry = SectionPreviewGeometryResolver.FromSection(section);
            preview.IsVisible = true;
            var summary = snapshot.Summary;
            var segments = snapshot.Outer.Segments.Concat(snapshot.Holes.SelectMany(h => h.Segments)).ToArray();
            int arcs = segments.Count(segment => segment.Arc is not null);
            int lines = segments.Length - arcs - summary.ApproximationSegmentCount;
            var p = section.GeometryProperties;
            outcome.Text += $"\nAußenkonturen: {result.Regions.Length} erkannt · 1 importiert · Löcher: {snapshot.Holes.Length}\n" +
                $"{lines} analytische Geraden · {arcs} analytische Bögen · {summary.ApproximationSegmentCount} approximierte Segmente\n" +
                $"Bogenkonturen polygonal aufbereitet: {summary.PolygonalContourCount}" +
                (candidate?.ExperimentalPlane is { } plane ? $" · {plane.PlaneCount} XY-Ebenen vereinigt\n" : "\n") +
                $"Normalisierungen: {summary.NormalizationCount} · Vereinigungen: {summary.MergeCount} · Lückenschlüsse: {summary.GapCloseCount} · Viertelkreise: {summary.QuarterArcRepairCount}\n" +
                $"Fehlergrenzen in mm · Anschluss {Mm(summary.RepairBoundMeters)} · Ebene {Mm(candidate?.ExperimentalPlane?.ProjectionBoundMeters ?? 0)} · Umrechnung {Mm(summary.ConversionBoundMeters)} · Approximation {Mm(summary.Stage5BoundMeters)} · Verfeinerung {Mm(summary.TopologyRefinementBoundMeters)}\n" +
                $"Gesamtgrenze {Mm(summary.TotalBoundMeters)} / {Mm(contour)} mm\n" +
                $"A = {p.Area.SquareMillimeters:G8} mm² · Schwerpunkt y/z = {Mm(p.Centroid.Y.Meters)} / {Mm(p.Centroid.Z.Meters)} mm\n" +
                $"Iy = {p.Iy.MillimetersToTheFourth:G8} · Iz = {p.Iz.MillimetersToTheFourth:G8} · Iyz = {p.Iyz.MillimetersToTheFourth:G8} mm⁴";
            ShowDiagnostics("Keine verbleibenden Importblocker.", candidate);
            return;
        }

        var findings = candidate?.Findings.Select(f => $"{f.Issue}: {f.Subject}") ?? [];
        var sourceIssues = candidate?.Source?.Findings.Select(f => $"{f.Issue}: {f.Subject} {f.RawDiagnostic?.ReaderMessage}") ?? [];
        if (result.Findings.Any(f => f.Issue == CadSectionImportIssue.DrawingSpaceSelectionRequired))
            outcome.Text += "\nDie Auswahl gehört zu keinem eindeutigen Zeichnungsraum. Mit ‚Ansicht‘ filtern und neu auswählen.";
        else if (result.Findings.Any(f => f.Issue == CadSectionImportIssue.MaterialSelectionRequired))
            outcome.Text += "\nGewünschte Außenkontur über eine Kante auswählen.";
        else if (candidate?.ExperimentalPlaneRefusal is { } planeRefusal)
            outcome.Text += $"\n{planeRefusal}";
        else if (plan is null)
        {
            var blocker = measured.CoreRefusal ?? sourceIssues.Concat(findings)
                .Concat(result.CurveDiagnostics.Select(f => f.Description))
                .Concat(result.Findings.Select(f => $"{f.Issue}: {f.Subject}")).FirstOrDefault();
            if (blocker is not null)
                outcome.Text += $"\n{blocker}";
        }
        ShowDiagnostics(string.Join("\n", sourceIssues.Concat(findings)
            .Concat(result.CurveDiagnostics.Select(f => f.ToString()))
            .Concat(result.Findings.Select(f => f.ToString())).Append(measured.CoreRefusal)), candidate);
    }

    private void ShowDiagnostics(string? additional = null, CadContourCandidateResult? candidate = null)
    {
        var original = read?.Diagnostics.Select(d => $"{d.Severity} {d.Code}: {d.Description} {d.ReaderMessage}") ?? [];
        var placement = session?.Placement.Diagnostics.Select(d => $"{d.Issue} {d.Subject}: {d.Description}") ?? [];
        diagnostics.Text = $"Aktueller Importbefund\n{additional ?? "Noch kein Importversuch."}\n\n" +
            $"Ursprüngliche Befunde\nReader: {read?.Status} · Platzierung: {session?.Placement.Status} · Ebene: {candidate?.Plane?.Status}\n" +
            string.Join("\n", original.Concat(placement).Concat(canvas.DerivationDiagnostics));
    }
}
