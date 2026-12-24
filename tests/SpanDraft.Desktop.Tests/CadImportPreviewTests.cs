using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Avalonia.Threading;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Text;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Import;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class CadImportPreviewTests
{
    private const string Header = "0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|0|SECTION|2|ENTITIES|";

    [Fact]
    public void AutomaticImportReconcilesPlaneInOneRunShowsTheFilledSectionAndClearsPreviousResults()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        const string outer = "0|LWPOLYLINE|5|100|100|AcDbEntity|8|0|100|AcDbPolyline|90|4|70|1|38|2000|" +
            "10|-7.8000000000286|20|34.949988053412196|10|-30|20|34.949988053412196|10|-30|20|0|10|-7.8000000000286|20|0|";
        const string inner = "0|LWPOLYLINE|5|101|100|AcDbEntity|8|0|100|AcDbPolyline|90|4|70|1|38|2000.000000000009|" +
            "10|-18.34684788823017|20|14.23223716722237|42|-0.4297215771585148|" +
            "10|-18.72184432919675|20|14.45326059012814|10|-19|20|14.9|10|-17|20|14.9|";
        var drawing = Read(outer + inner);
        Complete(window.LoadDrawingAsync(drawing));
        Assert.Equal("Einheit in der Datei unbekannt. Millimeter wurden vorgeschlagen. Bitte die Abmessungen prüfen.", model.UnitHint);
        model.SetSelection(drawing.Document!.Entities.Select(entity => new ImportEntityId(entity.Id)));
        var run = window.PrepareAsync();
        Assert.True(Named<ProgressBar>(window, "BusyIndicator").IsVisible);
        Assert.True(Named<Button>(window, "CancelOperationButton").IsVisible);
        Assert.False(Named<Button>(window, "ApplyButton").IsEffectivelyEnabled);
        Assert.True(window.PrepareAsync().IsCompletedSuccessfully);
        Complete(run);
        Assert.False(Named<ProgressBar>(window, "BusyIndicator").IsVisible);
        Assert.False(model.HasRepairs);
        Assert.False(Named<Button>(window, "ApproveRepairsButton").IsEffectivelyEnabled);
        Assert.Equal("Querschnitt bereit", model.OutcomeTitle);
        Assert.Equal("1 Außenkontur · 1 Aussparung", model.ResultTopology);
        Assert.Equal(model.ResultTopology, model.OutcomeDetail); // no repair, no mention of one
        Assert.Contains("XY-Ebenen vereinigt", model.DetailsText);
        Assert.Contains("7 analytische Geraden · 1 analytische Bögen · 0 approximierte Segmente", model.DetailsText);
        Assert.Equal("Querschnitt bereit", model.StatusText);

        // The verified section replaces the drawing in the same area: one outer contour and one hole, filled even-odd.
        Assert.True(model.IsSectionView);
        var preview = Named<SectionPreviewControl>(window, "SectionView");
        Assert.True(preview.IsVisible);
        Assert.False(Named<CadPreviewCanvas>(window, "DrawingCanvas").IsVisible);
        Assert.Equal(2, preview.Geometry!.Contours.Count);
        // Both axis pairs with product moment and angle; there is no axis to choose.
        Assert.Equal(new[] { 2, 2 }, model.SectionProperties!.Blocks.Select(block => block.Headers.Count));
        Assert.Contains(model.SectionProperties.Blocks[0].Rows, row => row.Label.PlainText.Contains("yz", StringComparison.Ordinal));
        Assert.Contains(model.SectionProperties.Blocks[1].Rows, row => row.Cells[0].EndsWith('°'));

        var tolerance = Named<TextBox>(window, "ContourToleranceInput");
        Assert.Equal("0,01", tolerance.Text);
        tolerance.Text = "ungültig";
        Assert.Null(model.Section);
        Assert.False(model.IsSectionView);
        Assert.Null(model.SectionProperties);
        Assert.DoesNotContain("Iyz =", model.DetailsText);
        Complete(window.PrepareAsync());
        Assert.Equal("Alle drei Toleranzen müssen positiv und endlich sein.", model.OutcomeDetail);
        window.Close();
    }

    [Theory]
    [InlineData("0.00000001", true)]
    [InlineData("0.001", false)]
    public void TheResultShowsTheValuesBendingUsesWithoutANeglectedResidue(string skew, bool neglected)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        var drawing = Read("0|LWPOLYLINE|5|100|100|AcDbEntity|8|0|100|AcDbPolyline|90|4|70|1|10|0|20|0|10|60|20|0|" +
            $"10|{60 + decimal.Parse(skew, System.Globalization.CultureInfo.InvariantCulture)}|20|60|10|{skew}|20|60|".Replace(',', '.'));
        Complete(window.LoadDrawingAsync(drawing));
        model.SetSelection(drawing.Document!.Entities.Select(entity => new ImportEntityId(entity.Id)));
        Complete(window.PrepareAsync());
        Assert.Equal("Querschnitt bereit", model.OutcomeTitle);
        Assert.NotEqual(0, model.Section!.GeometryProperties.Iyz.MetersToTheFourth);
        var preview = Named<SectionPreviewControl>(window, "SectionView");
        Assert.Equal(neglected, preview.Geometry!.PrincipalAngle is null);
        Assert.Equal(neglected, model.DetailsText!.Contains("Iyz = 0 mm⁴", StringComparison.Ordinal));
        Assert.Equal(neglected ? 1 : 2, model.SectionProperties!.Blocks.Count);
        if (neglected)
            Assert.Equal("y und z", Assert.Single(model.SectionProperties.Blocks[0].Headers).PlainText);
        window.Close();
    }

    [Fact]
    public void ASmallGapIsCorrectedInOneRunAndTheResultFollowsEveryInput()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        var drawing = Read(GapSquare);
        Complete(window.LoadDrawingAsync(drawing));
        model.SetSelection(drawing.Document!.Entities.Select(entity => new ImportEntityId(entity.Id)));
        // The preparation closes this gap by itself, so it is no open end of the selection.
        Assert.Empty(model.OpenNodes);
        Named<TextBox>(window, "ConnectionToleranceInput").Text = "0,00001";
        Assert.Equal(2, model.OpenNodes.Count);
        Named<TextBox>(window, "ConnectionToleranceInput").Text = "0,0001";
        var stopped = window.PrepareAsync();
        // Cancelling the calculation in the status bar stops the run and keeps the window.
        Press(Named<Button>(window, "CancelOperationButton"));
        Complete(stopped);
        Assert.Equal("Aufbereitung abgebrochen.", model.OutcomeTitle);
        Assert.Equal("Aufbereitung abgebrochen.", model.StatusText);
        Assert.False(model.CanApply);
        Assert.False(model.HasRepairs);

        Complete(window.PrepareAsync());
        Assert.Equal("Querschnitt bereit", model.OutcomeTitle);
        Assert.Equal(CadImportTone.Success, model.OutcomeTone);
        Assert.Equal("1 Außenkontur\n1 Verbindung automatisch korrigiert", model.OutcomeDetail);
        Assert.True(model.CanApply);
        Assert.True(model.IsSectionView);
        Assert.False(model.HasProblems);
        Assert.False(Named<Button>(window, "ApproveRepairsButton").IsVisible);
        Assert.Contains("Endpunkte vereint: 1", model.DetailsText);
        Assert.Contains("Größte Korrektur: 5E-05 mm", model.DetailsText);
        Assert.Equal("1", model.ContourCountText);
        var scale = Named<TextBox>(window, "ScaleInput");
        Assert.Equal("1:1", scale.Text);
        scale.Text = "1:2";
        Assert.False(model.HasRepairs);
        Assert.False(model.CanApply);
        Assert.DoesNotContain("Iyz =", model.DetailsText);
        Assert.Equal("8 × 8 mm", model.ExtentText);
        Assert.Equal("Außenabmessungen aus der Vorschau (indikativ)", model.ExtentLabel);
        var units = Named<ComboBox>(window, "UnitSelector");
        units.SelectedIndex = 1;
        Assert.Equal("80 × 80 mm", model.ExtentText);
        units.SelectedIndex = 0;
        scale.Text = "1:0";
        Assert.Null(model.ExtentText);
        Complete(window.PrepareAsync());
        Assert.Equal("Eine Zeichnungseinheit und ein gültiges positives Verhältnis eingeben.", model.OutcomeDetail);
        Assert.NotEqual("Querschnitt bereit", model.OutcomeTitle);

        scale.Text = "1:2";
        var stale = window.PrepareAsync();
        scale.Text = "2:1";
        Complete(stale);
        Assert.Null(model.OutcomeTitle);
        Assert.False(model.HasRepairs);
        Assert.Null(model.Section);
        Assert.Equal("2 × 2 mm", model.ExtentText);
        Complete(window.PrepareAsync());
        Assert.NotNull(model.Section);
        model.ShowOriginalCommand.Execute(null);
        Press(Named<Button>(window, "ClearSelectionButton"));
        Assert.Null(model.Section);
        Assert.Null(model.ExtentText);
        Assert.False(model.HasRepairs);
        window.Close();
    }

    [Fact]
    public void ACorrectionCanBeLocatedAndExcludedAndEveryChoiceIsVerifiedAgain()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        DesktopControlEnvironment.ArrangeSection(window, 1300, 800);
        Complete(window.LoadDrawingAsync(Read(GapSquare)));
        DesktopControlEnvironment.ArrangeSection(window, 1300, 800);
        model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));
        Complete(window.PrepareAsync());
        var item = Assert.Single(model.Repairs);
        Assert.True(item.IsIncluded);

        // Selecting a row shows the place in the original drawing and keeps the verified section.
        var canvas = Named<CadPreviewCanvas>(window, "DrawingCanvas");
        double zoom = canvas.Zoom;
        model.SelectedRepair = item;
        Assert.True(model.IsOriginalView);
        Assert.Equal(item.Proposal.FirstOriginal, model.Focus!.Points[0]);
        Assert.Same(model.Focus, canvas.Focused);
        Assert.True(canvas.Zoom > zoom);
        Assert.Equal(0, Centre(canvas).X, 6);
        Assert.Equal(0, Centre(canvas).Y, 3);
        Assert.True(model.CanApply);

        // Excluding it takes the result back at once. The contour then stays open and says why.
        item.IsIncluded = false;
        Assert.Null(model.Section);
        Assert.False(model.CanApply);
        Assert.Null(model.Focus);
        Assert.Equal("Korrekturen geändert", model.OutcomeTitle);
        Complete(window.PrepareAsync());
        Assert.Null(model.Section);
        Assert.Equal("1 offene Verbindung", model.OutcomeTitle);
        Assert.Contains("von Ihnen abgewählt", model.OutcomeDetail);
        Assert.False(model.HasPendingRepairs);
        item = Assert.Single(model.Repairs);
        Assert.False(item.IsIncluded);

        item.IsIncluded = true;
        Assert.False(model.CanApply);
        Complete(window.PrepareAsync());
        Assert.Equal("Querschnitt bereit", model.OutcomeTitle);
        Assert.True(model.CanApply);

        // A choice made while the previous one is still being prepared discards that run.
        Assert.Single(model.Repairs).IsIncluded = false;
        var stale = window.PrepareAsync();
        Named<TextBox>(window, "ScaleInput").Text = "2:1";
        Complete(stale);
        Assert.Null(model.Section);
        Assert.False(model.HasRepairs);
        // The exclusion belonged to the old input.
        Complete(window.PrepareAsync());
        Assert.NotNull(model.Section);
        window.Close();
    }

    [Fact]
    public void LargerGapsNeedADecisionThatEndsWithTheInputItWasMadeFor()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        Complete(window.LoadDrawingAsync(Read(GapSquare.Replace("0.00005", "0.05", StringComparison.Ordinal))));
        model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));
        Named<TextBox>(window, "ConnectionToleranceInput").Text = "0,1";
        Named<TextBox>(window, "ContourToleranceInput").Text = "0,2";
        Complete(window.PrepareAsync());
        Assert.Null(model.Section);
        Assert.False(model.CanApply);
        Assert.Equal(CadImportTone.Warning, model.OutcomeTone);
        Assert.Equal("1 Lücke über 0,01 mm", model.OutcomeTitle);
        Assert.StartsWith("Die Enden liegen bis zu 0,05 mm auseinander.", model.OutcomeDetail);
        Assert.False(Assert.Single(model.Repairs).IsIncluded);
        Assert.Equal(2, model.OpenNodes.Count);
        Press(Named<Button>(window, "ShowProblemButton"));
        Assert.Equal(2, model.Focus!.Points.Length);

        var approve = Named<Button>(window, "ApproveRepairsButton");
        Assert.True(approve.IsVisible);
        Press(approve);
        WaitUntil(() => Named<Button>(window, "PrepareButton").IsEffectivelyEnabled);
        Assert.Equal("Querschnitt bereit", model.OutcomeTitle);
        Assert.EndsWith("1 Verbindung nach Ihrer Prüfung korrigiert", model.OutcomeDetail);
        Assert.True(Assert.Single(model.Repairs).IsIncluded);

        // The same input keeps the decision, a changed one asks again.
        Complete(window.PrepareAsync());
        Assert.NotNull(model.Section);
        Named<TextBox>(window, "ConnectionToleranceInput").Text = "0,09";
        Complete(window.PrepareAsync());
        Assert.Null(model.Section);
        Assert.True(model.HasPendingRepairs);
        window.Close();
    }

    [Fact]
    public void ProblemsAreNamedAndVisitedOneAfterTheOther()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        DesktopControlEnvironment.ArrangeSection(window, 1300, 800);
        // Three places: a gap of 0.5, an end where a second line starts just as close, and the loose end of that line.
        Complete(window.LoadDrawingAsync(Read(
            "0|LINE|5|100|100|AcDbEntity|8|0|100|AcDbLine|10|0|20|0|30|0|11|4|21|0|31|0|" +
            "0|LINE|5|101|100|AcDbEntity|8|0|100|AcDbLine|10|4|20|0.5|30|0|11|4|21|4|31|0|" +
            "0|LINE|5|102|100|AcDbEntity|8|0|100|AcDbLine|10|4|20|4|30|0|11|0|21|4|31|0|" +
            "0|LINE|5|103|100|AcDbEntity|8|0|100|AcDbLine|10|0|20|4|30|0|11|0|21|0.00005|31|0|" +
            "0|LINE|5|104|100|AcDbEntity|8|0|100|AcDbLine|10|-0.00005|20|0|30|0|11|-3|21|-3|31|0|")));
        DesktopControlEnvironment.ArrangeSection(window, 1300, 800);
        model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));
        Complete(window.PrepareAsync());
        Assert.Equal("3 offene Verbindungen", model.OutcomeTitle);
        Assert.Equal(CadImportTone.Warning, model.OutcomeTone);
        Assert.True(model.IsOriginalView);
        Assert.False(model.HasPendingRepairs);
        Assert.Equal(new[] { 3, 2, 1 }, model.Problems.Select(problem => problem.Points.Length));

        var canvas = Named<CadPreviewCanvas>(window, "DrawingCanvas");
        Press(Named<Button>(window, "ShowProblemButton"));
        Assert.Equal("1 von 3", model.ProblemPosition);
        Assert.Contains("keinen eindeutigen Verbindungspartner", model.OutcomeDetail);
        Assert.Equal(0, Centre(canvas).X, 3);
        Press(Named<Button>(window, "NextProblemButton"));
        Assert.Equal("2 von 3", model.ProblemPosition);
        Assert.StartsWith("Das nächste offene Ende ist 0,5 mm entfernt. Automatisch verbunden wird bis 0,0001 mm.", model.OutcomeDetail);
        Assert.Equal((4, .25), (Math.Round(Centre(canvas).X, 6), Math.Round(Centre(canvas).Y, 6)));
        // The gap itself is visible at this zoom.
        Assert.InRange(.5 * canvas.Zoom, 10, canvas.Bounds.Height);
        Press(Named<Button>(window, "PreviousProblemButton"));
        Press(Named<Button>(window, "PreviousProblemButton"));
        Assert.Equal("3 von 3", model.ProblemPosition);
        Assert.Equal(-3, Centre(canvas).X, 6);

        // Leaving out the element that belongs to the contour is recognised as an incomplete selection.
        model.SetSelection(model.Geometry!.Strokes.Where(stroke => stroke.Points[0].Y != .5).Select(stroke => stroke.Entity).Take(3));
        Complete(window.PrepareAsync());
        Assert.Contains(model.Problems, problem => problem.Description.StartsWith("Hier schließt ein nicht ausgewähltes Element an.", StringComparison.Ordinal));
        window.Close();
    }

    [Fact]
    public void CrossingContoursBranchesAndSeparateSectionsPointToTheirPlace()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        DesktopControlEnvironment.ArrangeSection(window, 1300, 800);
        const string circle = "0|CIRCLE|5|140|100|AcDbEntity|8|0|100|AcDbCircle|10|4|20|2|30|0|40|1|";
        Prepare(ClosedSquare + circle);
        Assert.Equal("Konturen überschneiden oder berühren sich", model.OutcomeTitle);
        Assert.Equal(CadImportTone.Error, model.OutcomeTone);
        Assert.False(model.CanApply);
        Press(Named<Button>(window, "ShowProblemButton"));
        // One of the two crossings of the circle with the right-hand side.
        var at = Assert.Single(model.Focus!.Points);
        Assert.Equal((4, 1), (Math.Round(at.X, 2), Math.Round(Math.Abs(at.Y - 2), 2)));
        Assert.Equal(2, model.Focus.Elements.Count);

        Prepare(Branch);
        Assert.Equal("1 Verzweigung", model.OutcomeTitle);
        Assert.Equal(new PlacedPoint(32, 0, 0), Assert.Single(Assert.Single(model.Problems).Points));

        Prepare(ClosedSquare + ClosedSquare.Replace("|10|0|", "|10|10|", StringComparison.Ordinal).Replace("|10|4|", "|10|14|", StringComparison.Ordinal)
            .Replace("|11|0|", "|11|10|", StringComparison.Ordinal).Replace("|11|4|", "|11|14|", StringComparison.Ordinal).Replace("|5|1", "|5|2", StringComparison.Ordinal));
        Assert.Equal("2 getrennte Querschnitte ausgewählt", model.OutcomeTitle);
        Assert.Equal(CadImportTone.Warning, model.OutcomeTone);
        Press(Named<Button>(window, "NextProblemButton"));
        Assert.Equal(4, model.Focus!.Elements.Count);
        Assert.Equal(12, Centre(Named<CadPreviewCanvas>(window, "DrawingCanvas")).X, 6);
        window.Close();

        void Prepare(string entities)
        {
            Complete(window.LoadDrawingAsync(Read(entities)));
            DesktopControlEnvironment.ArrangeSection(window, 1300, 800);
            model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));
            Complete(window.PrepareAsync());
            Assert.Null(model.Section);
            Assert.True(model.HasProblems);
        }
    }

    [Fact]
    public void ApplyIsEnabledOnlyForACurrentVerifiedSectionAndChangesNothing()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        var apply = Named<Button>(window, "ApplyButton");
        Assert.False(apply.IsEffectivelyEnabled); // no drawing
        var drawing = Read(ClosedSquare);
        Complete(window.LoadDrawingAsync(drawing));
        Assert.False(apply.IsEffectivelyEnabled); // no selection
        Complete(window.PrepareAsync());
        Assert.Equal("Eingabe erforderlich", model.OutcomeTitle);
        Assert.False(apply.IsEffectivelyEnabled);
        model.SetSelection(drawing.Document!.Entities.Select(entity => new ImportEntityId(entity.Id)));
        var run = window.PrepareAsync();
        Assert.False(apply.IsEffectivelyEnabled); // running
        Complete(run);
        Assert.NotNull(model.Section);
        Assert.True(model.CanApply);
        Assert.True(apply.IsEffectivelyEnabled);

        // Experimental stage: the action keeps the window, the result and the selection; it only reports that it is not connected.
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        Press(apply);
        Assert.False(closed);
        Assert.NotNull(model.Section);
        Assert.True(model.CanApply);
        Assert.Equal(4, model.SelectedEntities.Count);
        Assert.Contains("nicht angebunden", model.StatusText);

        // Every relevant input invalidates immediately.
        foreach (var change in new Action[]
        {
            () => Named<TextBox>(window, "ScaleInput").Text = "1:2",
            () => Named<ComboBox>(window, "UnitSelector").SelectedIndex = 1,
            () => Named<TextBox>(window, "ConnectionToleranceInput").Text = "0,0002",
            () => Named<TextBox>(window, "PlaneToleranceInput").Text = "0,0002",
            () =>
            {
                model.ShowOriginalCommand.Execute(null);
                var line = new ImportEntityId(drawing.Document.Entities[0].Id);
                model.Click(line, line);
            },
        })
        {
            Complete(window.PrepareAsync());
            Assert.NotNull(model.Section);
            Assert.True(apply.IsEffectivelyEnabled);
            change();
            Assert.False(apply.IsEffectivelyEnabled);
            Assert.False(model.IsSectionView);
            if (model.SelectedEntities.Count < 4)
                model.SetSelection(drawing.Document.Entities.Select(entity => new ImportEntityId(entity.Id)));
        }

        // Negative control: a result computed for an earlier input revision never enables the action.
        var stale = window.PrepareAsync();
        Named<TextBox>(window, "ContourToleranceInput").Text = "0,02";
        Complete(stale);
        Assert.Null(model.Section);
        Assert.False(apply.IsEffectivelyEnabled);

        // An unfinished result never enables the action. Open ends are a question about the selection, not a refusal.
        model.SetSelection([new ImportEntityId(drawing.Document.Entities[0].Id)]);
        Complete(window.PrepareAsync());
        Assert.Equal(CadImportTone.Warning, model.OutcomeTone);
        Assert.False(apply.IsEffectivelyEnabled);
        window.Close();
    }

    [Fact]
    public void ContourToolSelectsClosedContoursAndOpenChainsAndFallsBackToTheElement()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        Complete(window.LoadDrawingAsync(Read(ClosedSquare + OpenChain + SingleLine + Branch)));
        var square = Stroke(model, 0, 0, 4, 0);
        var chain = Stroke(model, 10, 0, 12, 0);
        var single = Stroke(model, 20, 0, 22, 0);
        var branch = Stroke(model, 30, 0, 32, 0);

        Assert.True(model.IsContourMode);
        Assert.True(Named<ToggleButton>(window, "ContourModeButton").IsChecked);
        model.Click(square.Entity, square.Curve);
        Assert.Equal(4, model.SelectedEntities.Count);
        Assert.Equal("1", model.ContourCountText);
        Assert.Empty(model.OpenNodes);
        model.Click(square.Entity, square.Curve);
        Assert.Empty(model.SelectedEntities);

        model.Click(chain.Entity, chain.Curve);
        Assert.Equal(2, model.SelectedEntities.Count);
        Assert.Equal("0", model.ContourCountText);
        // Open ends follow from the analysed connectivity of the drawing space, before any import run.
        Assert.Equal(2, model.OpenNodes.Count);
        model.ClearSelection();

        model.Click(single.Entity, single.Curve);
        Assert.Equal(single.Entity, Assert.Single(model.SelectedEntities));
        model.ClearSelection();

        model.Click(branch.Entity, branch.Curve);
        Assert.Equal(branch.Entity, Assert.Single(model.SelectedEntities));
        model.ClearSelection();

        // The element tool selects one element of a closed contour; the modes are mutually exclusive.
        Named<ToggleButton>(window, "ElementModeButton").Command!.Execute(null);
        Assert.True(model.IsElementMode);
        Assert.False(model.IsContourMode);
        Assert.False(model.IsOuterMode);
        Assert.True(Named<ToggleButton>(window, "ElementModeButton").IsChecked);
        Assert.False(Named<ToggleButton>(window, "ContourModeButton").IsChecked);
        model.Click(square.Entity, square.Curve);
        Assert.Equal(square.Entity, Assert.Single(model.SelectedEntities));

        // The outer tool marks one curve as outer boundary; clearing the selection also discards it.
        model.OuterModeCommand.Execute(null);
        model.Click(square.Entity, square.Curve);
        Assert.Equal(square.Curve, model.OuterBoundary);
        Assert.Equal(model.OuterBoundary, window.Model.OuterBoundary);
        model.ClearSelectionCommand.Execute(null);
        Assert.Null(model.OuterBoundary);
        Assert.Empty(model.SelectedEntities);
        window.Close();
    }

    [Fact]
    public void TheContourToolCrossesOnlyGapsThePreparationClosesItself()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        // A quarter disc whose divided arc has a rounding gap: one click takes the whole contour.
        Assert.Equal((4, "1"), Click(GapQuarterDisc));
        Complete(window.PrepareAsync());
        Assert.NotNull(model.Section);
        // A single chain whose own ends lie next to each other counts as closed, too.
        Assert.Equal((4, "1"), Click(GapSquare));
        // The rule follows the inputs: with a tighter tolerance or a larger scale the same gap ends the chain.
        Named<TextBox>(window, "ConnectionToleranceInput").Text = "0,00001";
        Assert.Equal("0", model.ContourCountText);
        Named<TextBox>(window, "ConnectionToleranceInput").Text = "0,0001";
        Named<TextBox>(window, "ScaleInput").Text = "1:10";
        Assert.Equal("0", model.ContourCountText);

        // Two gaps leave two chains. A raised tolerance does not cross what needs a decision.
        string two = GapSquare.Replace("0.00005", "0.05", StringComparison.Ordinal).Replace("10|4|20|4|", "10|4|20|4.05|", StringComparison.Ordinal);
        Named<TextBox>(window, "ConnectionToleranceInput").Text = "0,1";
        Named<TextBox>(window, "ContourToleranceInput").Text = "0,2";
        Assert.Equal((2, "0"), Click(two));
        Assert.Equal((4, "1"), Click(two.Replace("0.05", "0.005", StringComparison.Ordinal).Replace("4.05", "4.005", StringComparison.Ordinal)));

        // A third end at the gap makes it ambiguous: the contour ends there and the foreign line stays out.
        Named<TextBox>(window, "ConnectionToleranceInput").Text = "0,0001";
        var (count, closed) = Click(GapSquare + "0|LINE|5|104|100|AcDbEntity|8|0|100|AcDbLine|10|-0.00005|20|0|30|0|11|-3|21|-3|31|0|");
        Assert.Equal((4, "0"), (count, closed));
        window.Close();

        (int, string) Click(string entities)
        {
            Complete(window.LoadDrawingAsync(Read(entities)));
            var first = model.Geometry!.Strokes[0];
            model.Click(first.Entity, first.Curve);
            return (model.SelectedEntities.Count, model.ContourCountText);
        }
    }

    [Fact]
    public void ContourResolutionUsesSourceConnectivityOnly()
    {
        var a = Id(1); var b = Id(2); var c = Id(3); var d = Id(4);
        var polyline = new ImportEntityId(new RawEntityId(5), [], 0);
        var segment = new ImportEntityId(new RawEntityId(5), [], 1);
        CadSourceComponent[] components =
        [
            new(CadSourceComponentKind.ClosedCycle, [a, b]),
            new(CadSourceComponentKind.OpenChain, [c]),
            new(CadSourceComponentKind.Branched, [d]),
            new(CadSourceComponentKind.ClosedCycle, [polyline, segment]),
        ];
        Assert.Equal(new[] { a, b }, CadContourSelection.Resolve(components, a, a));
        Assert.Equal(new[] { c }, CadContourSelection.Resolve(components, c, c));
        Assert.Equal(new[] { d }, CadContourSelection.Resolve(components, d, d));
        Assert.Equal(new[] { Id(9) }, CadContourSelection.Resolve(components, Id(9), Id(9)));
        Assert.Equal(new[] { new ImportEntityId(new RawEntityId(5)) },
            CadContourSelection.Resolve(components, segment, new ImportEntityId(new RawEntityId(5))));
        // Ambiguous membership falls back to the clicked element.
        CadSourceComponent[] ambiguous = [new(CadSourceComponentKind.ClosedCycle, [a, b]), new(CadSourceComponentKind.ClosedCycle, [a, c])];
        Assert.Equal(new[] { a }, CadContourSelection.Resolve(ambiguous, a, a));

        static ImportEntityId Id(int value) => new(new RawEntityId(value));
    }

    [Fact]
    public void SwitchingViewsKeepsSelectionAndViewportAndDisablesDrawingTools()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        DesktopControlEnvironment.ArrangeSection(window, 1300, 800);
        Complete(window.LoadDrawingAsync(Read(ClosedSquare)));
        DesktopControlEnvironment.ArrangeSection(window, 1300, 800);
        var canvas = Named<CadPreviewCanvas>(window, "DrawingCanvas");
        Named<Button>(window, "ZoomInButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var (zoom, centre, width) = (canvas.Zoom, Centre(canvas), canvas.Bounds.Width);
        var square = Stroke(model, 0, 0, 4, 0);
        model.Click(square.Entity, square.Curve);
        Assert.False(Named<ToggleButton>(window, "SectionViewButton").IsEffectivelyEnabled);
        Complete(window.PrepareAsync());
        Assert.True(model.IsSectionView);
        Assert.False(Named<Button>(window, "ZoomInButton").IsEnabled);
        Assert.False(Named<ToggleButton>(window, "ContourModeButton").IsEffectivelyEnabled);
        Assert.False(Named<Button>(window, "ClearSelectionButton").IsEffectivelyEnabled);
        model.ShowOriginalCommand.Execute(null);
        Relayout(window, 1300, 800);
        Assert.Equal(width - 360, canvas.Bounds.Width, 3);
        Assert.True(canvas.IsVisible);
        // The result column narrows the drawing; zoom and the drawing point at the centre of the view stay.
        Assert.Equal(zoom, canvas.Zoom);
        Assert.Equal(centre.X, Centre(canvas).X, 6);
        Assert.Equal(centre.Y, Centre(canvas).Y, 6);
        Assert.Equal(4, canvas.Selected.Count);
        Assert.NotNull(model.Section);
        model.ShowSectionCommand.Execute(null);
        Assert.True(model.IsSectionView);
        window.Close();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void WorkspaceFitsTheMinimumWindowWithToolDrawingAndResultColumns(string cultureName)
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope(cultureName);
        var window = new CadImportPreviewWindow();
        Assert.Equal((1100d, 650d), (window.MinWidth, window.MinHeight));
        // The state with the most controls: gaps that need a decision, at two places.
        Complete(window.LoadDrawingAsync(Read(GapSquare.Replace("0.00005", "0.05", StringComparison.Ordinal).Replace("10|4|20|4|", "10|4|20|4.05|", StringComparison.Ordinal))));
        window.Model.SetSelection(window.Model.Geometry!.Strokes.Select(s => s.Entity));
        window.Model.ConnectionToleranceText = "0.1";
        window.Model.ContourToleranceText = "0.2";
        Complete(window.PrepareAsync());
        Assert.True(window.Model.HasPendingRepairs);
        Assert.True(window.Model.HasSeveralProblems);
        foreach (string name in new[] { "AccuracyGroup", "DetailsGroup", "DiagnosticsGroup" })
            Assert.False(Named<Expander>(window, name).IsExpanded);
        window.Show();
        DesktopControlEnvironment.ArrangeSection(window, 1100, 650);
        var root = (Control)window.Content!;

        var header = Named<Border>(window, "ImportHeaderBar");
        Assert.Equal(70, header.Bounds.Height);
        var actions = Named<StackPanel>(window, "ImportHeaderActions");
        Assert.True(Within(actions, root));
        Assert.True(Named<TextBlock>(window, "ImportTitle").Bounds.Right <= actions.Bounds.Left);

        var toolbar = Named<Border>(window, "ImportToolbar");
        var strip = Named<StackPanel>(window, "ImportToolStrip");
        Assert.True(strip.DesiredSize.Width <= toolbar.Bounds.Width - toolbar.Padding.Left - toolbar.Padding.Right,
            $"Toolbar needs {strip.DesiredSize.Width}, has {toolbar.Bounds.Width}.");
        foreach (var button in strip.Children.OfType<Button>())
            Assert.True(Within(button, root), button.Name);

        // Without a verified section: tool column on the left, the drawing takes all remaining width.
        var tools = Named<Border>(window, "InspectorColumn");
        var drawing = Named<Border>(window, "DrawingArea");
        var results = Named<Border>(window, "ResultColumn");
        Assert.False(results.IsVisible);
        Assert.Equal(320, tools.Bounds.Width);
        Assert.Equal(0, tools.TranslatePoint(default, root)!.Value.X, 3);
        Assert.Equal(320, drawing.TranslatePoint(default, root)!.Value.X, 3);
        Assert.Equal(1100, drawing.TranslatePoint(new Point(drawing.Bounds.Width, 0), root)!.Value.X, 3);

        // Unit and scale share one row: both captions stay on one line, so both inputs start at the same height.
        var unitCaption = Named<TextBlock>(window, "UnitCaption");
        var scaleCaption = Named<TextBlock>(window, "ScaleCaption");
        Assert.Equal(1, unitCaption.TextLayout.TextLines.Count);
        Assert.True(scaleCaption.TextLayout.TextLines.Count == 1, $"scale caption {scaleCaption.Bounds.Width} needs {scaleCaption.TextLayout.WidthIncludingTrailingWhitespace} grid {Named<Grid>(window, "ScaleInputs").Bounds.Width}");
        Assert.Equal(Named<ComboBox>(window, "UnitSelector").TranslatePoint(default, root)!.Value.Y,
            Named<TextBox>(window, "ScaleInput").TranslatePoint(default, root)!.Value.Y, 3);

        var status = Named<WorkspaceStatusBar>(window, "ImportStatusBar");
        Assert.Equal(650, status.TranslatePoint(new Point(0, status.Bounds.Height), root)!.Value.Y, 3);
        Assert.True(status.Bounds.Height >= 28);
        Assert.Equal(drawing.TranslatePoint(new Point(0, drawing.Bounds.Height), root)!.Value.Y,
            status.TranslatePoint(default, root)!.Value.Y, 3);
        // The controls of the outcome lie side by side within the tool column.
        var problem = Named<Grid>(window, "ProblemPanel");
        foreach (string name in new[] { "ShowProblemButton", "PreviousProblemButton", "NextProblemButton" })
            Assert.True(Within(Named<Button>(window, name), problem), name);
        Assert.True(Within(Named<TextBlock>(window, "ProblemPositionText"), problem));
        Assert.Equal(1, Named<TextBlock>(window, "ProblemPositionText").TextLayout.TextLines.Count);
        Assert.True(Named<TextBlock>(window, "ProblemPositionText").Bounds.Left >= Named<Button>(window, "ShowProblemButton").Bounds.Right);
        // Only the side columns scroll: the outcome stays reachable within the tool column.
        var inspector = Named<ScrollViewer>(window, "InspectorScroll");
        Assert.True(inspector.Extent.Height >= inspector.Viewport.Height);

        // The icon glyphs of the navigation group share one size and one centre line.
        var glyphs = new[] { "ZoomOutButton", "ZoomInButton", "FitButton" }
            .Select(name => Assert.Single(Named<Button>(window, name).GetLogicalDescendants().OfType<PathIcon>())).ToArray();
        Assert.All(glyphs, glyph => Assert.Equal(new Size(20, 20), glyph.Bounds.Size));
        // Compare the drawn ink, not the boxes: each glyph's geometry centre on screen, after the artboard scaling.
        var centres = glyphs.Select(glyph =>
        {
            var path = Assert.Single(glyph.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>());
            var ink = path.Data!.Bounds;
            return path.TranslatePoint(ink.Center, root)!.Value;
        }).ToArray();
        Assert.All(centres, centre => Assert.InRange(centre.Y - centres[0].Y, -1.5, 1.5));
        Assert.All(centres, centre => Assert.InRange(centre.Y - glyphs[0].TranslatePoint(new Point(10, 10), root)!.Value.Y, -2, 2));

        // With a verified section: the result column appears on the right and stays while switching views.
        Complete(window.LoadDrawingAsync(Read(ClosedSquare)));
        window.Model.SetSelection(window.Model.Geometry!.Strokes.Select(s => s.Entity));
        Complete(window.PrepareAsync());
        Assert.True(results.IsVisible);
        window.Model.ShowOriginalCommand.Execute(null);
        Assert.True(results.IsVisible);
        Named<TextBox>(window, "ScaleInput").Text = "1:2";
        Assert.False(results.IsVisible);

        // Result layout at the minimum size, arranged for the first time with the result column shown.
        var verified = new CadImportPreviewWindow();
        Complete(verified.LoadDrawingAsync(Read(ClosedSquare)));
        verified.Model.SetSelection(verified.Model.Geometry!.Strokes.Select(s => s.Entity));
        Complete(verified.PrepareAsync());
        verified.Show();
        DesktopControlEnvironment.ArrangeSection(verified, 1100, 650);
        var verifiedRoot = (Control)verified.Content!;
        var resultColumn = Named<Border>(verified, "ResultColumn");
        var sectionArea = Named<Border>(verified, "DrawingArea");
        Assert.Equal(360, resultColumn.Bounds.Width);
        Assert.Equal(1100, resultColumn.TranslatePoint(new Point(resultColumn.Bounds.Width, 0), verifiedRoot)!.Value.X, 3);
        Assert.Equal(resultColumn.TranslatePoint(default, verifiedRoot)!.Value.X,
            sectionArea.TranslatePoint(new Point(sectionArea.Bounds.Width, 0), verifiedRoot)!.Value.X, 3);
        Assert.True(sectionArea.Bounds.Width >= 400, $"Section view has {sectionArea.Bounds.Width}.");
        // The section values fit the column width; at the minimum height they scroll within the result column only.
        var values = Named<SectionPropertiesTable>(verified, "SectionPropertiesTable");
        Assert.InRange(values.Bounds.Width, 1, resultColumn.Bounds.Width - 24);
        Assert.All(values.GetVisualDescendants().OfType<TextBlock>(), text => Assert.True(Within(text, verifiedRoot), text.Text));
        Assert.True(Within(Named<ScrollViewer>(verified, "ResultScroll"), verifiedRoot));
        verified.Close();
        window.Close();
    }

    [Fact]
    public void ActualDimensionsOfARepairedArcComeFromTheVerifiedSectionNotTheEnclosureOfItsCircle()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        var drawing = Read(GapQuarterDisc);
        Complete(window.LoadDrawingAsync(drawing));
        model.SetSelection(drawing.Document!.Entities.Select(entity => new ImportEntityId(entity.Id)));
        Complete(window.PrepareAsync());
        Assert.True(model.HasRepairs);
        // The repair moves an arc end, whose import enclosure is its whole circle of 8 × 8 mm.
        Assert.Equal("Querschnitt bereit", model.OutcomeTitle);
        Assert.Equal("4 × 4 mm", model.ExtentText);
        Assert.Equal("Tatsächliche Außenabmessungen", model.ExtentLabel);
        window.Close();
    }

    [Fact]
    public void MarkersOfASectionFarFromTheOriginLieOnTheDrawing()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        // The square with a gap of 0.00005, moved by 1 km: the import works near zero, the canvas shows the drawing.
        var far = GapSquare.Replace("10|0|", "10|1000000|", StringComparison.Ordinal).Replace("11|0|", "11|1000000|", StringComparison.Ordinal)
            .Replace("10|4|", "10|1000004|", StringComparison.Ordinal).Replace("11|4|", "11|1000004|", StringComparison.Ordinal);
        Complete(window.LoadDrawingAsync(Read(far)));
        model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));
        Assert.Empty(model.OpenNodes);
        Complete(window.PrepareAsync());
        Assert.Equal("4 × 4 mm", model.ExtentText);
        model.SelectedRepair = Assert.Single(model.Repairs);
        Assert.Equal(2, model.Focus!.Points.Length);
        Assert.All(model.Focus.Points, node => Assert.Equal(1000000, node.X));

        // Excluded, the gap is an open end of the drawing and a problem at the same place.
        model.SelectedRepair.IsIncluded = false;
        Complete(window.PrepareAsync());
        Assert.Equal(2, model.OpenNodes.Count);
        Assert.All(model.OpenNodes.Concat(Assert.Single(model.Problems).Points), node => Assert.Equal(1000000, node.X));
        window.Close();
    }

    public static TheoryData<string, double, double> ArcContours() => new()
    {
        { "quarter disc, counterclockwise", 4, 4 },
        { "quarter disc, clockwise", 4, 4 },
        { "half disc over the top quadrant", 4, 2 },
        { "full circle", 4, 4 },
        { "major arc through all four quadrant points", 4, 4 },
    };

    [Theory]
    [MemberData(nameof(ArcContours))]
    public void OuterExtentIncludesExactlyTheQuadrantPointsAnArcPasses(string name, double width, double height)
    {
        static SectionPoint P(double y, double z) => SectionPoint.FromMillimeters(y, z);
        static SectionLine L(double y1, double z1, double y2, double z2) => new(P(y1, z1), P(y2, z2));
        var origin = P(0, 0);
        SectionSegment[] segments = name switch
        {
            "quarter disc, counterclockwise" => [L(0, 0, 4, 0), new SectionArc(origin, P(4, 0), P(0, 4), ArcDirection.Counterclockwise), L(0, 4, 0, 0)],
            "quarter disc, clockwise" => [L(0, 0, 0, 4), new SectionArc(origin, P(0, 4), P(4, 0), ArcDirection.Clockwise), L(4, 0, 0, 0)],
            "half disc over the top quadrant" => [L(-2, 0, 2, 0), new SectionArc(origin, P(2, 0), P(-2, 0), ArcDirection.Counterclockwise)],
            "full circle" => [new SectionArc(origin, P(2, 0), P(2, 0), ArcDirection.Counterclockwise)],
            // Counterclockwise from 53° to 37° through 90°, 180°, 270° and 0°.
            "major arc through all four quadrant points" => [L(0, 0, 1.2, 1.6), new SectionArc(origin, P(1.2, 1.6), P(1.6, 1.2), ArcDirection.Counterclockwise), L(1.6, 1.2, 0, 0)],
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
        var (min, max) = SectionPreviewGeometryResolver.Extent(new SectionContour(segments));
        Assert.Equal(width, (max.X - min.X) * 1000, 9);
        Assert.Equal(height, (max.Y - min.Y) * 1000, 9);
    }

    [Fact]
    public void MenuOpensOneModelessPreviewThatCancelsCloseAndReopensWithoutChangingTheProject()
    {
        using var environment = new DesktopControlEnvironment();
        var files = new Files();
        var startup = new DesktopStartupContext(files, new LocalSettingsStore(files, "settings"), UserSettings.Default);
        var main = HostWithLaunchArguments(startup, []).Workspaces.CreateInitial().Window;
        DesktopControlEnvironment.ShowInitialized(main);
        var title = main.Title;
        int writes = files.Writes.Count;
        var item = main.FindControl<MenuItem>("CadImportPreviewMenuItem")!;
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        var first = Assert.IsType<CadImportPreviewWindow>(Assert.Single(main.OwnedWindows));
        Assert.Single(first.GetLogicalDescendants().OfType<WorkspaceStatusBar>());
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Same(first, Assert.Single(main.OwnedWindows));

        var drawing = Read(ClosedSquare);
        Complete(first.LoadDrawingAsync(drawing));
        first.Model.SetSelection(drawing.Document!.Entities.Select(entity => new ImportEntityId(entity.Id)));
        Complete(first.PrepareAsync());
        Press(Named<Button>(first, "ApplyButton"));
        Dispatcher.UIThread.RunJobs();
        Assert.Same(first, Assert.Single(main.OwnedWindows));
        Assert.Equal(title, main.Title);
        Assert.Equal(writes, files.Writes.Count);

        // "Cancel" discards the window-local work and closes; running work is ignored.
        var running = first.PrepareAsync();
        Press(Named<Button>(first, "CancelButton"));
        Complete(running);
        Assert.Empty(main.OwnedWindows);
        Assert.Null(first.Model.Section);
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        var second = Assert.IsType<CadImportPreviewWindow>(Assert.Single(main.OwnedWindows));
        Assert.NotSame(first, second);
        Assert.False(second.Model.HasDrawing);
        Assert.Equal(title, main.Title);
        main.Close();
    }

    private const string ClosedSquare = "0|LINE|5|100|100|AcDbEntity|8|0|100|AcDbLine|10|0|20|0|30|0|11|4|21|0|31|0|" +
        "0|LINE|5|101|100|AcDbEntity|8|0|100|AcDbLine|10|4|20|0|30|0|11|4|21|4|31|0|" +
        "0|LINE|5|102|100|AcDbEntity|8|0|100|AcDbLine|10|4|20|4|30|0|11|0|21|4|31|0|" +
        "0|LINE|5|103|100|AcDbEntity|8|0|100|AcDbLine|10|0|20|4|30|0|11|0|21|0|31|0|";
    private const string GapSquare = "0|LINE|5|100|100|AcDbEntity|8|0|100|AcDbLine|10|0|20|0|30|0|11|4|21|0|31|0|" +
        "0|LINE|5|101|100|AcDbEntity|8|0|100|AcDbLine|10|4|20|0|30|0|11|4|21|4|31|0|" +
        "0|LINE|5|102|100|AcDbEntity|8|0|100|AcDbLine|10|4|20|4|30|0|11|0|21|4|31|0|" +
        "0|LINE|5|103|100|AcDbEntity|8|0|100|AcDbLine|10|0|20|4|30|0|11|0|21|0.00005|31|0|";
    // A quarter disc of radius 4 whose arc is split at 45° with a gap of about 3.5e-5 drawing units.
    private const string GapQuarterDisc = "0|LINE|5|130|100|AcDbEntity|8|0|100|AcDbLine|10|0|20|0|30|0|11|4|21|0|31|0|" +
        "0|ARC|5|131|100|AcDbEntity|8|0|100|AcDbCircle|10|0|20|0|30|0|40|4|100|AcDbArc|50|0|51|45|" +
        "0|ARC|5|132|100|AcDbEntity|8|0|100|AcDbCircle|10|0|20|0|30|0|40|4|100|AcDbArc|50|45.0005|51|90|" +
        "0|LINE|5|133|100|AcDbEntity|8|0|100|AcDbLine|10|0|20|4|30|0|11|0|21|0|31|0|";
    private const string OpenChain ="0|LINE|5|110|100|AcDbEntity|8|0|100|AcDbLine|10|10|20|0|30|0|11|12|21|0|31|0|" +
        "0|LINE|5|111|100|AcDbEntity|8|0|100|AcDbLine|10|12|20|0|30|0|11|12|21|2|31|0|";
    private const string SingleLine = "0|LINE|5|120|100|AcDbEntity|8|0|100|AcDbLine|10|20|20|0|30|0|11|22|21|0|31|0|";
    private const string Branch = "0|LINE|5|130|100|AcDbEntity|8|0|100|AcDbLine|10|30|20|0|30|0|11|32|21|0|31|0|" +
        "0|LINE|5|131|100|AcDbEntity|8|0|100|AcDbLine|10|32|20|0|30|0|11|34|21|0|31|0|" +
        "0|LINE|5|132|100|AcDbEntity|8|0|100|AcDbLine|10|32|20|0|30|0|11|32|21|2|31|0|";

    private static CadReadResult Read(string entities)
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes((Header + entities + "0|ENDSEC|0|EOF|").Replace('|', '\n')));
        var drawing = CadReaders.CreateDefault().Read(stream, CadFormat.Dxf, TestContext.Current.CancellationToken);
        Assert.NotNull(drawing.Document);
        return drawing;
    }

    private static CadPreviewCanvas.Stroke Stroke(CadImportWorkspaceViewModel model, double x1, double y1, double x2, double y2) =>
        Assert.Single(model.Geometry!.Strokes, s => s.Points[0] == new Point(x1, y1) && s.Points[^1] == new Point(x2, y2));

    // The inert environment has no layout pass of its own: a changed constraint makes the columns measure again
    // after a visibility change, then the target size is arranged.
    private static void Relayout(Window window, double width, double height)
    {
        DesktopControlEnvironment.ArrangeSection(window, width + 1, height + 1);
        DesktopControlEnvironment.ArrangeSection(window, width, height);
    }

    private static Point Centre(CadPreviewCanvas canvas) =>
        new((canvas.Bounds.Width / 2 - canvas.Offset.X) / canvas.Zoom, (canvas.Offset.Y - canvas.Bounds.Height / 2) / canvas.Zoom);

    // A command button acts through its command, as a pointer click or an automation invoke would.
    private static void Press(Button button)
    {
        Assert.True(button.IsEffectivelyEnabled, button.Name);
        button.Command!.Execute(button.CommandParameter);
    }

    private static T Named<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>(), control => control.Name == name);

    private static bool Within(Control control, Control root) =>
        control.TranslatePoint(default, root) is { } origin && origin.X >= 0 && origin.Y >= 0
        && origin.X + control.Bounds.Width <= root.Bounds.Width + 0.5 && origin.Y + control.Bounds.Height <= root.Bounds.Height + 0.5;

    private static void Complete(Task task)
    {
        WaitUntil(() => task.IsCompleted);
        Assert.True(task.IsCompletedSuccessfully, task.Exception?.ToString());
    }

    private static void WaitUntil(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.Elapsed < TimeSpan.FromSeconds(5))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Yield();
        }
        Assert.True(done(), "The background CAD operation did not complete.");
    }
}
