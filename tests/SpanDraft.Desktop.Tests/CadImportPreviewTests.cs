using System.Globalization;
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
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class CadImportPreviewTests
{
    private const string Header = "0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|0|SECTION|2|ENTITIES|";

    [Fact]
    public void ASimplifiedContourIsNamedOnlyByTheDiagnosis()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        // An ellipse of 80 x 40 mm as 512 lines.
        string points = string.Concat(Enumerable.Range(0, 512).Select(i => string.Create(CultureInfo.InvariantCulture,
            $"10|{40 * Math.Cos(Math.Tau * i / 512):R}|20|{20 * Math.Sin(Math.Tau * i / 512):R}|")));
        var drawing = Read("0|LWPOLYLINE|5|100|100|AcDbEntity|8|0|100|AcDbPolyline|90|512|70|1|" + points);
        Complete(window.LoadDrawingAsync(drawing));
        model.SetSelection(drawing.Document!.Entities.Select(entity => new ImportEntityId(entity.Id)));
        Complete(window.PrepareAsync());
        Assert.Equal("Querschnitt bereit", model.OutcomeTitle);
        int elements = model.Section!.Geometry.OuterContour.Segments.Count;
        Assert.InRange(elements, 8, 128);
        string line = Assert.Single(model.DiagnosisText().Split('\n'), line => line.StartsWith("Kontur vereinfacht", StringComparison.Ordinal));
        Assert.Matches($"^Kontur vereinfacht: 512 → {elements} Elemente · höchstens 0,000\\d+ mm Abweichung$", line);
        Assert.Contains("512 analytische Geraden · 0 analytische Bögen", model.DetailsText); // the drawing itself
        // Nothing to decide and nothing to repair, so nothing to interrupt the user with.
        Assert.Equal("Querschnitt bereit", model.StatusText);
        Assert.Equal("1 Außenkontur", model.OutcomeDetail);
        Assert.False(model.HasRepairs);
        window.Close();
    }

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
        Assert.Equal("Einheit in der Datei unbekannt, Millimeter angenommen. Bitte die Außenmaße prüfen.", model.UnitHint);
        model.SetSelection(drawing.Document!.Entities.Select(entity => new ImportEntityId(entity.Id)));
        var run = window.PrepareAsync();
        Assert.True(Named<ProgressBar>(window, "BusyIndicator").IsVisible);
        Assert.True(Named<Button>(window, "CancelOperationButton").IsVisible);
        Assert.False(Named<Button>(window, "ApplyButton").IsEffectivelyEnabled);
        Assert.True(window.PrepareAsync().IsCompletedSuccessfully);
        Complete(run);
        Assert.False(Named<ProgressBar>(window, "BusyIndicator").IsVisible);
        Assert.False(model.HasRepairs);
        Assert.False(model.ApproveRepairsCommand.CanExecute(null));
        Assert.Equal("Querschnitt bereit", model.OutcomeTitle);
        Assert.Equal("1 Außenkontur · 1 Aussparung", model.ResultTopology);
        Assert.Equal(model.ResultTopology, model.OutcomeDetail); // no repair, no mention of one
        Assert.Contains("XY-Ebenen vereinigt", model.DetailsText);
        Assert.Contains("7 analytische Geraden · 1 analytische Bögen · 0 approximierte Segmente", model.DetailsText);
        Assert.Equal("Querschnitt bereit", model.StatusText);

        // The verified section appears beside the drawing: one outer contour and one hole, filled even-odd.
        Assert.True(Named<Border>(window, "ResultColumn").IsVisible);
        var preview = Named<SectionPreviewControl>(window, "Drawing");
        Assert.True(Named<CadPreviewCanvas>(window, "DrawingCanvas").IsVisible);
        Assert.Equal(2, preview.Geometry!.Contours.Count);
        // Both axis pairs with product moment and angle; there is no axis to choose.
        Assert.Equal(new[] { 2, 2 }, model.SectionProperties!.Blocks.Select(block => block.Headers.Count));
        Assert.Contains(model.SectionProperties.Blocks[0].Rows, row => row.Label.PlainText.Contains("yz", StringComparison.Ordinal));
        Assert.Contains(model.SectionProperties.Blocks[1].Rows, row => row.Cells[0].EndsWith('°'));

        var tolerance = Named<TextBox>(window, "ContourToleranceInput");
        Assert.Equal("0,01", tolerance.Text);
        tolerance.Text = "ungültig";
        Assert.Null(model.Section);
        Assert.True(model.IsSectionOutdated);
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
        var preview = Named<SectionPreviewControl>(window, "Drawing");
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
        Assert.Equal("Berechnung abgebrochen.", model.OutcomeTitle);
        Assert.Equal("Berechnung abgebrochen.", model.StatusText);
        Assert.False(model.CanApply);
        Assert.False(model.HasRepairs);

        Complete(window.PrepareAsync());
        Assert.Equal("Querschnitt bereit", model.OutcomeTitle);
        Assert.Equal(CadImportTone.Success, model.OutcomeTone);
        Assert.Equal("1 Außenkontur\n1 Verbindung automatisch korrigiert", model.OutcomeDetail);
        Assert.True(model.CanApply);
        Assert.True(model.HasSection);
        Assert.False(model.IsSectionOutdated);
        Assert.False(model.HasProblems);
        Assert.False(model.HasSeveralPendingRepairs);
        Assert.Contains("Durch Verlängern oder Kürzen exakt verbunden: 1", model.DetailsText);
        Assert.Contains("Größte Korrektur: 5E-05 mm", model.DetailsText);
        Assert.Equal(1, model.ContourCount);
        var scale = Named<TextBox>(window, "ScaleInput");
        Assert.Equal("1:1", scale.Text);
        scale.Text = "1:2";
        Assert.False(model.HasRepairs);
        Assert.False(model.CanApply);
        Assert.DoesNotContain("Iyz =", model.DetailsText);
        Assert.Equal("8 × 8 mm", model.ExtentText);
        Assert.Equal("Außenabmessungen (vorläufig)", model.ExtentLabel);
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
        Press(Named<Button>(window, "RailClearButton"));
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

        // The section is verified with the correction. The status bar does not trouble the user with it, the diagnosis names it.
        Assert.Equal("Querschnitt bereit", model.StatusText);
        Assert.Contains("1 Verbindung automatisch korrigiert", model.DiagnosisText());
        Assert.True(model.CanApply);

        // Excluding it takes the result back at once and is prepared without another click. The contour then stays open and says why.
        item.IsIncluded = false;
        Assert.Null(model.Section);
        Assert.False(model.CanApply);
        Assert.Null(model.Focus);
        Complete(model.Running);
        Assert.Null(model.Section);
        Assert.Equal("1 offene Verbindung", model.OutcomeTitle);
        Assert.StartsWith("Lücke ", Assert.Single(model.Problems, place => !place.IsSolved).Title);
        Assert.False(model.HasPendingRepairs);
        item = Assert.Single(model.Repairs);
        Assert.False(item.IsIncluded);

        item.IsIncluded = true;
        Assert.False(model.CanApply);
        Complete(model.Running);
        Assert.Equal("Querschnitt bereit", model.OutcomeTitle);
        Assert.True(model.CanApply);

        // A choice made while the previous one is still being prepared discards that run.
        Assert.Single(model.Repairs).IsIncluded = false;
        var stale = model.Running;
        Assert.False(stale.IsCompleted);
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
        Assert.Equal(("Lücke 0,05 mm", "Automatisch verbinden mit:"), (model.ProblemTitle, model.ProblemDetail));
        Assert.False(Assert.Single(model.Repairs).IsIncluded);
        Assert.Equal(2, model.OpenNodes.Count);
        Assert.Equal(2, model.Focus!.Points.Length);

        // One gap needs no "close all".
        Assert.False(model.HasSeveralPendingRepairs);
        var close = Named<Button>(window, "CloseGapButton");
        Assert.True(close.IsVisible);
        Press(close);
        Complete(model.Running);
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
        Assert.False(model.HasSection);
        Assert.False(model.HasPendingRepairs);
        Assert.Equal(new[] { 3, 2, 1 }, model.Problems.Select(problem => problem.Points.Length));

        var canvas = Named<CadPreviewCanvas>(window, "DrawingCanvas");
        // The first place is shown at once, its explanation stands beside it and not in the tool column.
        Assert.Null(model.OutcomeDetail);
        Assert.Equal("1 von 3", model.ProblemPosition);
        Assert.Equal(("Verzweigung", "Überzählige Linie anklicken."), (model.ProblemTitle, Named<TextBlock>(window, "ReviewDetail").Text));
        Assert.Equal(0, Shown(canvas).X, 3);
        Press(Named<Button>(window, "NextProblemButton"));
        Assert.Equal("2 von 3", model.ProblemPosition);
        Assert.Equal("Lücke 0,5 mm", Named<TextBlock>(window, "ReviewTitle").Text);
        Assert.Equal((4, .25), (Math.Round(Shown(canvas).X, 6), Math.Round(Shown(canvas).Y, 6)));
        // The gap itself is visible at this zoom.
        Assert.InRange(.5 * canvas.Zoom, 10, canvas.Bounds.Height);
        Press(Named<Button>(window, "PreviousProblemButton"));
        Press(Named<Button>(window, "PreviousProblemButton"));
        Assert.Equal("3 von 3", model.ProblemPosition);
        Assert.Equal(-3, Shown(canvas).X, 6);

        // Leaving out the element that belongs to the contour is recognised as an incomplete selection.
        model.SetSelection(model.Geometry!.Strokes.Where(stroke => stroke.Points[0].Y != .5).Select(stroke => stroke.Entity).Take(3));
        Complete(window.PrepareAsync());
        Assert.Contains(model.Problems, problem => problem is { Title: "Auswahl unvollständig", Description: "Anschließende Linie anklicken." });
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
        // One of the two crossings of the circle with the right-hand side.
        var at = Assert.Single(model.Focus!.Points);
        Assert.Equal((4, 1), (Math.Round(at.X, 2), Math.Round(Math.Abs(at.Y - 2), 2)));
        Assert.Equal(2, model.Focus.Elements.Count);

        Prepare(Branch);
        // The branch comes first, the loose ends of the same lines follow as places of their own.
        Assert.Equal("3 offene Stellen", model.OutcomeTitle);
        Assert.Equal(new[] { CadImportProblemKind.Branch, CadImportProblemKind.OpenConnection, CadImportProblemKind.OpenConnection },
            model.Problems.Select(problem => problem.Kind));
        Assert.Equal(new PlacedPoint(32, 0, 0), Assert.Single(model.Problems[0].Points));

        Prepare(ClosedSquare + ClosedSquare.Replace("|10|0|", "|10|10|", StringComparison.Ordinal).Replace("|10|4|", "|10|14|", StringComparison.Ordinal)
            .Replace("|11|0|", "|11|10|", StringComparison.Ordinal).Replace("|11|4|", "|11|14|", StringComparison.Ordinal).Replace("|5|1", "|5|2", StringComparison.Ordinal));
        Assert.Equal("2 getrennte Querschnitte ausgewählt", model.OutcomeTitle);
        Assert.Equal(CadImportTone.Warning, model.OutcomeTone);
        Press(Named<Button>(window, "NextProblemButton"));
        Assert.Equal(4, model.Focus!.Elements.Count);
        Assert.Equal(12, Shown(Named<CadPreviewCanvas>(window, "DrawingCanvas")).X, 6);
        // The question is which section is meant, so the matching tool is active: one click answers it.
        Assert.True(model.IsContourMode);
        Assert.Contains("mit „Fläche“ abwählen", model.ProblemDetail);
        var side = Stroke(model, 10, 0, 14, 0);
        model.Click(side.Entity, side.Curve);
        Complete(model.Running);
        Assert.NotNull(model.Section);
        Assert.All(model.Problems, problem => Assert.True(problem.IsSolved));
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

    // Two lines that leave the closed square at one of its corners each.
    private const string LooseA = "0|LINE|5|150|100|AcDbEntity|8|0|100|AcDbLine|10|4|20|0|30|0|11|6|21|-1|31|0|";
    private const string LooseB = "0|LINE|5|151|100|AcDbEntity|8|0|100|AcDbLine|10|4|20|4|30|0|11|7|21|9|31|0|";

    [Fact]
    public void ARoundOfCorrectionsKeepsItsPlacesAndPreparesEveryChangeByItself()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        DesktopControlEnvironment.ArrangeSection(window, 1300, 800);
        Complete(window.LoadDrawingAsync(Read(ClosedSquare + LooseA + LooseB)));
        DesktopControlEnvironment.ArrangeSection(window, 1300, 800);
        // While the selection encloses nothing, nothing starts by itself: a selection in progress is no problem.
        foreach (var stroke in model.Geometry!.Strokes.Skip(1))
        {
            model.ElementModeCommand.Execute(null);
            model.Click(stroke.Entity, stroke.Curve);
        }
        Assert.True(model.Running.IsCompleted);
        Assert.Null(model.OutcomeTitle);
        Assert.Equal("Die Auswahl umschließt noch keine Fläche. Fehlende Linien dazuklicken.", model.StatusText);
        Assert.True(model.EndsAreExpected);
        model.SetSelection(model.Geometry.Strokes.Select(stroke => stroke.Entity));
        model.ContourModeCommand.Execute(null);

        Complete(window.PrepareAsync());
        // Each line is one place as a whole, not a branch and an open end.
        var first = model.Problems.Select(place => (place.Kind, Point: place.Points[0])).ToArray();
        Assert.Equal(new[] { CadImportProblemKind.Loose, CadImportProblemKind.Loose }, first.Select(place => place.Kind));
        Assert.Equal("2 lose Linien", model.OutcomeTitle);
        var canvas = Named<CadPreviewCanvas>(window, "DrawingCanvas");
        Assert.True(Named<Border>(window, "ReviewFlyout").IsVisible);
        Assert.Equal("Überstehende Linie", Named<TextBlock>(window, "ReviewTitle").Text);
        // A click concerns one line now, not the whole contour.
        Assert.True(model.IsElementMode);

        // The whole line is shown, and one button takes it out. The next open place follows by itself, and the list stays.
        var line = Stroke(model, 4, 0, 6, -1);
        var other = Stroke(model, 4, 4, 7, 9);
        Assert.Equal(line.Curve, Assert.Single(model.Problems[0].Elements));
        Assert.Equal((5, -.5), (Math.Round(Shown(canvas).X, 6), Math.Round(Shown(canvas).Y, 6)));
        double zoom = canvas.Zoom;
        Press(Named<Button>(window, "DeselectButton"));
        Assert.Equal(5, model.SelectedEntities.Count);
        Assert.DoesNotContain(line.Entity, model.SelectedEntities);
        Assert.Equal(2, model.Problems.Count);
        Assert.True(model.IsReviewOpen);
        Complete(model.Running);
        Assert.Equal("2 von 2", model.ProblemPosition);
        Assert.Same(model.Problems[1], canvas.Focused);
        Assert.Equal((5.5, 6.5), (Math.Round(Shown(canvas).X, 6), Math.Round(Shown(canvas).Y, 6)));
        Assert.True(model.CanDeselect);

        // The arrows still lead to every place, also to a solved one.
        Press(Named<Button>(window, "PreviousProblemButton"));
        Assert.Equal((5, -.5), (Math.Round(Shown(canvas).X, 6), Math.Round(Shown(canvas).Y, 6)));
        Assert.False(Named<Button>(window, "DeselectButton").IsVisible);
        Assert.Equal("1 von 2", model.ProblemPosition);
        Assert.Equal("Gelöst", Named<TextBlock>(window, "ReviewTitle").Text);
        Assert.Equal("Noch 1 Stelle ist offen.", Named<TextBlock>(window, "ReviewDetail").Text);
        Assert.Equal(first.Select(place => place.Kind), model.Problems.Select(place => place.Kind));
        Assert.Equal(new[] { true, false }, model.Problems.Select(place => place.IsSolved));
        Assert.Equal(canvas.Places, model.Problems);
        Assert.Same(model.Problems[0], canvas.Focused);

        // Another run does not lead away from a solved place the user went back to.
        model.UnitIndex = model.UnitIndex == 0 ? 1 : 0;
        Complete(model.Running);
        Assert.Equal("1 von 2", model.ProblemPosition);
        Assert.True(model.IsCurrentSolved);

        // Taking the correction back makes the same place a problem again.
        model.Click(line.Entity, line.Curve);
        Complete(model.Running);
        Assert.Equal("1 von 2", model.ProblemPosition);
        Assert.Equal(new[] { false, false }, model.Problems.Select(place => place.IsSolved));
        Assert.Equal("Überstehende Linie", model.ProblemTitle);

        // The last correction completes the section: the note closes and the section is shown as a whole.
        model.Click(line.Entity, line.Curve);
        model.Click(other.Entity, other.Curve);
        Complete(model.Running);
        Assert.NotNull(model.Section);
        Assert.Equal("Querschnitt bereit", model.OutcomeTitle);
        Assert.False(Named<Border>(window, "ReviewFlyout").IsVisible);
        Assert.True(model.IsContourMode); // the tool the user had chosen
        Assert.Null(canvas.Focused);
        CadSectionViewTests.AssertSectionFitted(canvas, model);
        Assert.True(canvas.Zoom < zoom);

        // The solved places can still be visited. That changes nothing, so the view stays there.
        Assert.False(model.HasProblems);
        Assert.Equal(new[] { true, true }, model.Problems.Select(place => place.IsSolved));
        var show = Named<MenuItem>(window, "ShowProblemMenuItem");
        Press(show);
        Assert.Equal("Alle Stellen sind gelöst.", model.ProblemDetail);
        Press(Named<Button>(window, "NextProblemButton"));
        Assert.Equal("2 von 2", model.ProblemPosition);
        Assert.Equal((5.5, 6.5), (Math.Round(Shown(canvas).X, 6), Math.Round(Shown(canvas).Y, 6)));
        Assert.True(model.IsReviewOpen);

        // Hiding the note brings back the chosen tool again. A new preparation starts a new list.
        Press(Named<Button>(window, "ReviewCloseButton"));
        Assert.False(Named<Border>(window, "ReviewFlyout").IsVisible);
        Assert.True(model.IsContourMode);
        Complete(window.PrepareAsync());
        Assert.Empty(model.Problems);
        Assert.False(show.Command!.CanExecute(null));
        window.Close();
    }

    public static TheoryData<string, string, string> FreeEnds() => new()
    {
        // drawing, lines "x1 y1 x2 y2", expected places in order
        { "centre lines", Square + "|45 30 55.6 30|50 24.7 50 35.3", "Loose 4|Loose 5" },
        { "two pairs of centre lines", Square + "|45 30 55.6 30|50 24.7 50 35.3|20 30 30.6 30|25 24.7 25 35.3", "Loose 4|Loose 5|Loose 6|Loose 7" },
        { "a line beyond a corner", Square + "|100 60 130 80", "Loose 4" },
        { "two lines in a row beyond a corner", Square + "|100 60 130 80|130 80 150 80", "Loose 4 5" },
        { "two lines beyond the same corner", Square + "|100 60 130 80|100 60 130 40", "Loose 4|Loose 5" },
        { "a line that stops just beside a corner", Square + "|100.00005 60 140 60", "Loose 4" },
        { "a line that stops just beside two corners", Square + "|0.00005 0.00005 99.99995 59.99995", "OpenConnection 4" },
        { "extension and dimension lines", Square + "|-22 0 -3 0|-22 60 -3 60|-20 0 -20 60", "Loose 4|Loose 5|Loose 6" },
        { "an extension line up to a corner", Square + "|-22 0 -3 0|-22 60 -0.00005 60|-20 0 -20 60", "Loose 4|Loose 5|Loose 6" },
        { "a line that stops near a corner with a rounding gap, beside a branch",
            "0 0 100 0|100 0 100 60|99.99995 60 0 60|0 60 0 0|100 0 130 -20|99.5 59.5 90 50", "Loose 4|Loose 5" },
        // Sides that cross at every corner are no extension lines.
        { "sides that run beyond every corner", "-2 0 102 0|100 -2 100 62|102 60 -2 60|0 62 0 -2",
            "OpenConnection 0 3|OpenConnection 0 1|OpenConnection 1 2|OpenConnection 2 3" },
        { "a missing side", OpenSquare, "OpenConnection 0 2" },
        { "a missing side and centre lines", OpenSquare + "|45 30 55.6 30|50 24.7 50 35.3", "Loose 3|Loose 4|OpenConnection 0 2" },
        { "a gap", OpenSquare + "|0 60 0 0.5", "OpenConnection 0 3" },
        { "a single side between two gaps", "0 0 100 0|100 0.5 100 60|100 60 0 60|0 60 0 0.5", "OpenConnection 0 3|OpenConnection 0 1" },
        { "a gap and a line beyond a corner", OpenSquare + "|0 60 0 0.5|100 60 130 80", "Loose 4|OpenConnection 0 3" },
        // Nothing tells the contour from the rest where every arm ends freely, and a diagonal ends nowhere.
        { "a missing side and a line beyond a corner", OpenSquare + "|100 60 130 80", "Branch 1 2 3|OpenConnection 0 2|OpenConnection 3" },
        { "a diagonal", Square + "|0 0 100 60", "Branch 0 3 4|Branch 1 2 4" },
    };

    private const string OpenSquare = "0 0 100 0|100 0 100 60|100 60 0 60", Square = OpenSquare + "|0 60 0 0";

    [Theory]
    [MemberData(nameof(FreeEnds))]
    public void ElementsThatEndFreelyAreOnePlaceEachAndGapsInTheContourStayPlacesOfTheirEnds(string name, string lines, string expected)
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        Complete(window.LoadDrawingAsync(Read(string.Concat(lines.Split('|').Select((line, i) =>
            line.Split(' ') is [var x1, var y1, var x2, var y2] ? $"0|LINE|5|{100 + i}|100|AcDbEntity|8|0|100|AcDbLine|10|{x1}|20|{y1}|30|0|11|{x2}|21|{y2}|31|0|" : "")))));
        var order = model.Geometry!.Strokes.Select(stroke => stroke.Curve).ToList();
        model.SetSelection(model.Geometry.Strokes.Select(stroke => stroke.Entity));
        Complete(window.PrepareAsync());
        Assert.True(expected == Places(), $"{name}: {Places()}");

        // Taking out what is loose leaves exactly the questions about the contour.
        while (model.Problems.Any(place => place is { Kind: CadImportProblemKind.Loose, IsSolved: false }))
        {
            Press(Named<MenuItem>(window, "ShowProblemMenuItem"));
            while (!model.CanDeselect) Press(Named<Button>(window, "NextProblemButton"));
            Press(Named<Button>(window, "DeselectButton"));
            Complete(model.Running);
        }
        bool questions = expected.Split('|').Any(place => !place.StartsWith("Loose", StringComparison.Ordinal));
        Assert.Equal(questions, model.HasProblems);
        Assert.Equal(questions, model.Section is null);
        window.Close();

        string Places() => string.Join('|', model.Problems.Select(place => place.Kind + " " + string.Join(' ', place.Elements.Select(id => order.IndexOf(id)).Order())));
    }

    [Theory]
    [InlineData(Square + "|-150 60 -0.00005 60", true)]             // a level line that ends just beside a corner
    [InlineData(Square + "|-150 60 -20 60", true)]                // the same line without a contact
    [InlineData("0 0 0 60|0 60 100 60|100 60 100 0", true)]       // a missing level side
    [InlineData(Square + "|130 -100 130 100", false)]             // an upright line
    [InlineData(OpenSquare, false)]                               // a missing upright side
    public void ALongPlaceFillsTheDrawingInItsOwnDirection(string lines, bool level)
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        Complete(window.LoadDrawingAsync(Read(string.Concat(lines.Split('|').Select((line, i) =>
            line.Split(' ') is [var x1, var y1, var x2, var y2] ? $"0|LINE|5|{100 + i}|100|AcDbEntity|8|0|100|AcDbLine|10|{x1}|20|{y1}|30|0|11|{x2}|21|{y2}|31|0|" : "")))));
        model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));
        window.Show();
        Relayout(window, 1300, 800);
        Complete(window.PrepareAsync());
        Press(Named<MenuItem>(window, "ShowProblemMenuItem"));
        var canvas = Named<CadPreviewCanvas>(window, "DrawingCanvas");
        var points = Assert.Single(model.Problems).Points;
        Assert.Equal(2, points.Length);
        double length = canvas.Zoom * (level ? Math.Abs(points[1].X - points[0].X) : Math.Abs(points[1].Y - points[0].Y));
        Assert.InRange(length / (level ? canvas.Bounds.Width : canvas.PlaceHeight), .7, .9);
        window.Close();
    }

    [Fact]
    public void TheNextOpenPlaceFollowsACorrectionInTheDrawingAndKeepsTheChosenTool()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        const string lines = Square + "|10 30 20 30|40 30 50 30|70 30 80 30";
        Complete(window.LoadDrawingAsync(Read(string.Concat(lines.Split('|').Select((line, i) =>
            line.Split(' ') is [var x1, var y1, var x2, var y2] ? $"0|LINE|5|{100 + i}|100|AcDbEntity|8|0|100|AcDbLine|10|{x1}|20|{y1}|30|0|11|{x2}|21|{y2}|31|0|" : "")))));
        var strokes = model.Geometry!.Strokes;
        model.SetSelection(strokes.Select(stroke => stroke.Entity));
        Complete(window.PrepareAsync());
        Assert.Equal(3, model.Problems.Count);

        // Solving another place than the shown one leads nowhere.
        model.Click(strokes[5].Entity, strokes[5].Curve);
        Complete(model.Running);
        Assert.Same(model.Problems[0], model.CurrentProblem);
        Assert.True(model.Problems[1].IsSolved);

        // The solved second place is passed over, and after the last place the search goes on at the first one.
        model.ContourModeCommand.Execute(null);
        Press(Named<Button>(window, "PreviousProblemButton"));
        Assert.Same(model.Problems[2], model.CurrentProblem);
        model.ContourModeCommand.Execute(null);
        model.Click(strokes[6].Entity, strokes[6].Curve);
        Complete(model.Running);
        Assert.Same(model.Problems[0], model.CurrentProblem);
        Assert.True(model.IsContourMode);

        // A hidden note stays hidden.
        model.Click(strokes[6].Entity, strokes[6].Curve);
        Complete(model.Running);
        Press(Named<Button>(window, "ReviewCloseButton"));
        model.Click(strokes[4].Entity, strokes[4].Curve);
        Complete(model.Running);
        Assert.True(model.HasProblems);
        Assert.False(model.IsReviewOpen);
        window.Close();
    }

    [Fact]
    public void ASegmentOfAPolylineIsNotOfferedForDeselectionAlone()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        // The last segment of the polyline runs on beyond the closed square. Without it, the entity would lose the contour as well.
        Complete(window.LoadDrawingAsync(Read("0|LWPOLYLINE|5|100|100|AcDbEntity|8|0|100|AcDbPolyline|90|6|70|0|10|0|20|0|10|4|20|0|10|4|20|4|10|0|20|4|10|0|20|0|10|-3|20|-1|")));
        model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));
        Complete(window.PrepareAsync());
        Assert.True(model.HasProblems);
        Assert.DoesNotContain(model.Problems, place => place.Kind == CadImportProblemKind.Loose);
        Assert.False(model.CanDeselect);
        window.Close();
    }

    [Theory]
    [InlineData("0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0|50 24.7 50 35.3")] // upright
    [InlineData("0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0|45 30 55.6 30")]   // level
    [InlineData("0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0|50 5 50 55")]      // nearly as high as the section
    [InlineData("0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0|50 -200 50 400")]  // much higher than the section
    public void TheNoteNeverCoversALooseLine(string lines)
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        Complete(window.LoadDrawingAsync(Read(string.Concat(lines.Split('|').Select((line, i) =>
            line.Split(' ') is [var x1, var y1, var x2, var y2] ? $"0|LINE|5|{100 + i}|100|AcDbEntity|8|0|100|AcDbLine|10|{x1}|20|{y1}|30|0|11|{x2}|21|{y2}|31|0|" : "")))));
        model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));
        window.Show();
        Relayout(window, 1100, 650);
        Complete(window.PrepareAsync());
        Relayout(window, 1100, 650);
        var canvas = Named<CadPreviewCanvas>(window, "DrawingCanvas");
        var note = Named<Border>(window, "ReviewFlyout");
        // The first place was shown before this size was arranged.
        Press(Named<MenuItem>(window, "ShowProblemMenuItem"));
        Relayout(window, 1100, 650);
        AssertFree();
        // Also in the overview, where the line can lie anywhere.
        Named<Button>(window, "RailFitButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Relayout(window, 1100, 650);
        AssertFree();
        window.Close();

        void AssertFree()
        {
            var place = canvas.ScreenOf(model.CurrentProblem!, model.BoundsOf(model.CurrentProblem!))!.Value;
            Assert.True(new Rect(canvas.Bounds.Size).Contains(place), $"{canvas.Bounds} {place} {note.Bounds}");
            Assert.True(Within(note, canvas));
            Assert.False(note.Bounds.Intersects(place), $"{note.Bounds} {place}");
        }
    }

    [Fact]
    public void QuickChangesEndInTheResultOfTheLastOne()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        Complete(window.LoadDrawingAsync(Read(ClosedSquare + LooseA)));
        model.SetSelection(model.Geometry!.Strokes.Take(4).Select(stroke => stroke.Entity));
        model.ElementModeCommand.Execute(null);
        Complete(window.PrepareAsync());
        var loose = model.Geometry.Strokes[4];
        for (int clicks = 1; clicks <= 6; clicks++)
        {
            for (int i = 0; i < clicks; i++) model.Click(loose.Entity, loose.Curve);
            Assert.False(model.CanApply);
            Complete(model.Running);
            Assert.False(model.IsBusy);
            Assert.Equal(model.SelectedEntities.Count == 4, model.Section is not null);
            Assert.Equal(model.SelectedEntities.Count == 5, model.HasProblems);
        }
        // Closing the window drops what is queued.
        model.Click(loose.Entity, loose.Curve);
        model.Click(loose.Entity, loose.Curve);
        var last = model.Running;
        window.Close();
        model.Discard();
        Complete(last);
        Assert.Null(model.Section);
    }

    [Fact]
    public void ANumberIsPreparedWhenItsEntryIsFinished()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        Complete(window.LoadDrawingAsync(Read(ClosedSquare)));
        model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));
        Complete(window.PrepareAsync());
        var scale = Named<TextBox>(window, "ScaleInput");
        scale.Text = "1:";
        Assert.True(model.Running.IsCompleted);
        Assert.Null(model.OutcomeTitle);
        scale.Text = "1:2";
        Assert.True(model.Running.IsCompleted);
        Assert.Null(model.Section);
        scale.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter });
        Assert.False(model.Running.IsCompleted);
        Complete(model.Running);
        Assert.Equal(64, model.Section!.GeometryProperties.Area.SquareMillimeters, 9);
        // Finishing an entry that changed nothing starts nothing.
        var finished = model.Running;
        model.CommitInputs();
        Assert.Same(finished, model.Running);
        window.Close();
    }

    [Fact]
    public void GapsAreDecidedOneByOneAndADecisionOutlivesOtherCorrections()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        Complete(window.LoadDrawingAsync(Read(GapSquare.Replace("0.00005", "0.05", StringComparison.Ordinal)
            .Replace("10|4|20|4|", "10|4|20|4.05|", StringComparison.Ordinal) + LooseA)));
        var strokes = model.Geometry!.Strokes;
        model.SetSelection(strokes.Take(4).Select(stroke => stroke.Entity));
        model.ConnectionToleranceText = "0,1";
        model.ContourToleranceText = "0,2";
        Complete(window.PrepareAsync());
        Assert.Equal("2 Lücken über 0,01 mm", model.OutcomeTitle);
        Assert.True(model.HasSeveralPendingRepairs && Named<MenuItem>(window, "ApproveRepairsMenuItem").Command!.CanExecute(null));

        // Closing one gap leaves the other as an open question, not as something the user has refused.
        Press(Named<Button>(window, "CloseGapButton"));
        Complete(model.Running);
        Assert.Equal(new[] { true, false }, model.Problems.Select(place => place.IsSolved));
        Assert.Equal("1 Lücke über 0,01 mm", model.OutcomeTitle);
        Assert.Equal("Lücke 0,05 mm", model.Problems[1].Title);
        Assert.False(model.HasSeveralPendingRepairs);
        Assert.Null(model.Section);

        // A foreign line comes and goes: the closed gap is not asked for again.
        model.Click(strokes[4].Entity, strokes[4].Curve);
        Complete(model.Running);
        Assert.Contains(model.Problems, place => place is { Kind: CadImportProblemKind.Loose, IsSolved: false });
        Assert.True(model.Problems[0].IsSolved);
        model.Click(strokes[4].Entity, strokes[4].Curve);
        Complete(model.Running);
        Assert.Equal(1, model.Problems.Count(place => !place.IsSolved));
        // The other gap has been shown since the first one was closed.
        Assert.Equal("2 von 3", model.ProblemPosition);
        Press(Named<Button>(window, "CloseGapButton"));
        Complete(model.Running);
        Assert.NotNull(model.Section);
        Assert.EndsWith("2 Verbindungen korrigiert, größere Lücken nach Ihrer Prüfung", model.OutcomeDetail);
        window.Close();
    }

    [Fact]
    public void ARoundingGapBesideABranchIsNoProblemOfItsOwn()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        Complete(window.LoadDrawingAsync(Read(GapSquare + LooseA)));
        model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));
        Complete(window.PrepareAsync());
        // The branch keeps the preparation from closing the gap, which it will do without a question afterwards.
        Assert.DoesNotContain(model.Problems.SelectMany(place => place.Points).Concat(model.OpenNodes), point => Math.Abs(point.X) < 1 && Math.Abs(point.Y) < 1);
        Assert.Equal(CadImportProblemKind.Loose, Assert.Single(model.Problems).Kind);
        model.Click(model.Geometry.Strokes[4].Entity, model.Geometry.Strokes[4].Curve);
        Complete(model.Running);
        Assert.NotNull(model.Section);
        window.Close();
    }

    [Fact]
    public void ACrossingIsOnlySolvedOnceItIsGone()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        const string right = "0|CIRCLE|5|140|100|AcDbEntity|8|0|100|AcDbCircle|10|4|20|2|30|0|40|1|";
        const string left = "0|CIRCLE|5|141|100|AcDbEntity|8|0|100|AcDbCircle|10|0|20|2|30|0|40|1|";
        Complete(window.LoadDrawingAsync(Read(ClosedSquare + right + left + LooseB)));
        var strokes = model.Geometry!.Strokes;
        model.SetSelection(strokes.Where(stroke => stroke != strokes[^1] && stroke.Points[^1] != new Point(7, 9)).Select(stroke => stroke.Entity));
        Complete(window.PrepareAsync());
        var crossing = Assert.Single(model.Problems);
        Assert.Equal(CadImportProblemKind.Contours, crossing.Kind);

        // A branch stops the preparation before it looks at crossings again: the crossing is still there and stays marked.
        var loose = Stroke(model, 4, 4, 7, 9);
        model.Click(loose.Entity, loose.Curve);
        Complete(model.Running);
        Assert.False(model.Problems[0].IsSolved);
        Assert.Contains(model.Problems, place => place.Kind == CadImportProblemKind.Loose);
        model.Click(loose.Entity, loose.Curve);
        Complete(model.Running);
        Assert.False(model.Problems[0].IsSolved);

        // Only one crossing is found at a time. The next one follows as soon as the first is gone.
        while (model.Problems.FirstOrDefault(place => place is { Kind: CadImportProblemKind.Contours, IsSolved: false }) is { } open)
        {
            int count = model.Problems.Count(place => place.IsSolved);
            var circle = open.Elements.Select(CadContourSelection.EntityOf).Single(id => strokes.First(stroke => stroke.Entity == id).Points.Length > 2);
            model.Click(circle, circle);
            Complete(model.Running);
            Assert.True(model.Problems.Count(place => place.IsSolved) > count);
        }
        Assert.Equal(2, model.Problems.Count(place => place is { Kind: CadImportProblemKind.Contours, IsSolved: true }));
        Assert.NotNull(model.Section);
        window.Close();
    }

    [Fact]
    public void TheNoteFollowsItsPlaceAndEscapeHidesItBeforeItClearsTheSelection()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        Complete(window.LoadDrawingAsync(Read(ClosedSquare + LooseA)));
        model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));
        window.Show();
        Relayout(window, 1300, 800);
        Complete(window.PrepareAsync());
        Relayout(window, 1300, 800);
        var canvas = Named<CadPreviewCanvas>(window, "DrawingCanvas");
        var note = Named<Border>(window, "ReviewFlyout");
        AssertBelow();
        double before = note.Bounds.Y;
        for (int i = 0; i < 3; i++) Named<Button>(window, "RailZoomOutButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Relayout(window, 1300, 800);
        Assert.NotEqual(before, note.Bounds.Y);
        AssertBelow();
        // Far enlarged the place leaves the drawing, the note does not.
        for (int i = 0; i < 20; i++) Named<Button>(window, "RailZoomInButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Relayout(window, 1300, 800);
        Assert.True(Within(note, canvas));

        Escape();
        Assert.False(note.IsVisible);
        Assert.Equal(5, model.SelectedEntities.Count);
        Assert.True(model.HasProblems);
        Press(Named<MenuItem>(window, "ShowProblemMenuItem"));
        Assert.True(note.IsVisible);
        Escape();
        Escape();
        Assert.Empty(model.SelectedEntities);
        Assert.Empty(model.Problems);
        window.Close();

        void Escape() => canvas.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Escape });

        void AssertBelow()
        {
            var place = canvas.ScreenOf(model.CurrentProblem!, model.BoundsOf(model.CurrentProblem!))!.Value;
            Assert.True(Within(note, canvas));
            Assert.Equal(place.Center.X, note.Bounds.Center.X, 3);
            Assert.InRange(note.Bounds.Top - place.Bottom, 0, 24);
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
            Assert.True(model.IsSectionOutdated);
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
        Assert.True(Named<ToggleButton>(window, "RailContourButton").IsChecked);
        model.Click(square.Entity, square.Curve);
        Assert.Equal(4, model.SelectedEntities.Count);
        Assert.Equal(1, model.ContourCount);
        Assert.Empty(model.OpenNodes);
        model.Click(square.Entity, square.Curve);
        Assert.Empty(model.SelectedEntities);

        model.Click(chain.Entity, chain.Curve);
        Assert.Equal(2, model.SelectedEntities.Count);
        Assert.Equal(0, model.ContourCount);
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
        Named<ToggleButton>(window, "RailElementButton").Command!.Execute(null);
        Assert.True(model.IsElementMode);
        Assert.False(model.IsContourMode);
        Assert.True(Named<ToggleButton>(window, "RailElementButton").IsChecked);
        Assert.False(Named<ToggleButton>(window, "RailContourButton").IsChecked);
        model.Click(square.Entity, square.Curve);
        Assert.Equal(square.Entity, Assert.Single(model.SelectedEntities));

        model.ClearSelectionCommand.Execute(null);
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
        Assert.Equal((4, 1), Click(GapQuarterDisc));
        Complete(model.Running);
        Assert.NotNull(model.Section);
        // A single chain whose own ends lie next to each other counts as closed, too.
        Assert.Equal((4, 1), Click(GapSquare));
        // The rule follows the inputs: with a tighter tolerance or a larger scale the same gap ends the chain.
        Named<TextBox>(window, "ConnectionToleranceInput").Text = "0,00001";
        Assert.Equal(0, model.ContourCount);
        Named<TextBox>(window, "ConnectionToleranceInput").Text = "0,0001";
        Named<TextBox>(window, "ScaleInput").Text = "1:10";
        Assert.Equal(0, model.ContourCount);

        // Two gaps leave two chains. A raised tolerance does not cross what needs a decision.
        string two = GapSquare.Replace("0.00005", "0.05", StringComparison.Ordinal).Replace("10|4|20|4|", "10|4|20|4.05|", StringComparison.Ordinal);
        Named<TextBox>(window, "ConnectionToleranceInput").Text = "0,1";
        Named<TextBox>(window, "ContourToleranceInput").Text = "0,2";
        Assert.Equal((2, 0), Click(two));
        Assert.Equal((4, 1), Click(two.Replace("0.05", "0.005", StringComparison.Ordinal).Replace("4.05", "4.005", StringComparison.Ordinal)));

        // A third end at a gap makes it ambiguous: the contour ends there and the foreign line stays out.
        Named<TextBox>(window, "ConnectionToleranceInput").Text = "0,0001";
        const string foreign = "0|LINE|5|104|100|AcDbEntity|8|0|100|AcDbLine|10|-0.00005|20|0|30|0|11|-3|21|-3|31|0|";
        string twoSmall = GapSquare.Replace("10|4|20|4|", "10|4|20|4.00005|", StringComparison.Ordinal);
        Assert.Equal((4, 1), Click(twoSmall));
        // The other gap still belongs to one chain, so all four sides are found from there. Without it, two of them stay out.
        Assert.Equal(4, Click(twoSmall + foreign).Item1);
        Assert.DoesNotContain(model.Geometry!.Strokes[4].Entity, model.SelectedEntities);
        Assert.Equal((2, 0), Click(twoSmall.Replace("4.00005", "4.5", StringComparison.Ordinal) + foreign));
        // What the status bar counts and the drawing marks concerns the selection alone, as the preparation does: without the
        // foreign line its four sides are closed.
        Assert.Equal((4, 1), Click(GapSquare + foreign));
        Assert.Empty(model.OpenNodes);
        Complete(model.Running);
        Assert.NotNull(model.Section);
        window.Close();

        (int, int) Click(string entities)
        {
            Complete(window.LoadDrawingAsync(Read(entities)));
            var first = model.Geometry!.Strokes[0];
            model.Click(first.Entity, first.Curve);
            return (model.SelectedEntities.Count, model.ContourCount);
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
    public void TheDrawingStaysActiveBesideTheSectionAndKeepsTheChosenView()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        DesktopControlEnvironment.ArrangeSection(window, 1300, 800);
        Complete(window.LoadDrawingAsync(Read(ClosedSquare)));
        Relayout(window, 1300, 800);
        var canvas = Named<CadPreviewCanvas>(window, "DrawingCanvas");
        var square = Stroke(model, 0, 0, 4, 0);
        // The click prepares the section by itself, so the view without a result is the one before it.
        var (fitted, width) = (canvas.Zoom, canvas.Bounds.Width);
        model.Click(square.Entity, square.Curve);
        Complete(window.PrepareAsync());
        WaitUntil(() => model is { IsBusy: false, HasSection: true });
        Relayout(window, 1300, 800);
        Assert.Equal(width - 360, canvas.Bounds.Width, 3);
        Assert.True(canvas.IsEffectivelyVisible);
        // A drawing shown as a whole stays whole beside the result column.
        AssertShownCompletely();
        Assert.Equal((2, 2), (Math.Round(Centre(canvas).X, 6), Math.Round(Centre(canvas).Y, 0)));
        foreach (string name in new[] { "RailElementButton", "RailContourButton", "RailClearButton", "RailLineButton", "RailArcButton", "RailZoomInButton", "RailZoomOutButton", "RailFitButton" })
            Assert.True(Named<Button>(window, name).IsEffectivelyEnabled, name);
        Assert.Equal(4, canvas.Selected.Count);
        Assert.NotNull(model.Section);

        // A view the user has chosen keeps its zoom and its centre when the result column goes and comes.
        Named<Button>(window, "RailZoomInButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var (zoom, centre) = (canvas.Zoom, Centre(canvas));
        Assert.True(zoom > fitted * .5);
        DesktopControlEnvironment.ArrangeSection(window, 1200, 760);
        Assert.Equal(zoom, canvas.Zoom);
        Assert.Equal(centre.X, Centre(canvas).X, 6);
        Assert.Equal(centre.Y, Centre(canvas).Y, 6);
        window.Close();

        void AssertShownCompletely()
        {
            foreach (var point in model.Geometry!.Strokes.SelectMany(stroke => stroke.Points))
            {
                Assert.InRange(point.X * canvas.Zoom + canvas.Offset.X, 0, canvas.Bounds.Width);
                Assert.InRange(-point.Y * canvas.Zoom + canvas.Offset.Y, 0, canvas.Bounds.Height);
            }
        }
    }

    [Fact]
    public void AnInputChangeKeepsTheLastSectionAsOutdatedUntilTheNextVerifiedOneOrAnotherFile()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        var column = Named<Border>(window, "ResultColumn");
        var notice = Named<Border>(window, "OutdatedNotice");
        var summary = Named<SectionSummaryView>(window, "ResultSummary");
        var save = Named<Button>(window, "ApplyButton");
        Assert.False(column.IsVisible); // no file
        Complete(window.LoadDrawingAsync(Read(ClosedSquare), "Winkel 4x4.dxf"));
        Select();
        Assert.False(column.IsVisible); // nothing recognized yet
        Complete(window.PrepareAsync());
        AssertCurrent();
        Assert.Equal("Winkel 4x4", Named<TextBlock>(window, "ResultTitle").Text);

        // The working tool and the visible part of the drawing are no inputs of the section.
        Named<ToggleButton>(window, "RailElementButton").Command!.Execute(null);
        Named<Button>(window, "RailZoomInButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        AssertCurrent();

        // Preparing unchanged inputs again never calls the section outdated, not even while the calculation runs.
        var again = window.PrepareAsync();
        Assert.False(notice.IsVisible);
        Assert.False(save.IsEffectivelyEnabled);
        Complete(again);
        AssertCurrent();

        foreach (var change in new Action[]
        {
            () => Named<TextBox>(window, "ScaleInput").Text = "1:2",
            () => Named<ComboBox>(window, "UnitSelector").SelectedIndex = 1,
            () => Named<TextBox>(window, "ContourToleranceInput").Text = "0,02",
            () => Named<TextBox>(window, "ConnectionToleranceInput").Text = "0,0002",
            () => Named<TextBox>(window, "PlaneToleranceInput").Text = "0,0002",
            () => model.Click(model.Geometry!.Strokes[0].Entity, model.Geometry.Strokes[0].Curve),
        })
        {
            var (geometry, properties) = (summary.Geometry, summary.Properties);
            change();
            AssertWithdrawn(geometry, properties);
            // A finished choice is prepared by itself: the notice only appears once there is no new section.
            bool typed = model.Running.IsCompleted;
            Complete(model.Running);
            if (model.Section is null) AssertOutdated(geometry, properties);
            else
            {
                Assert.False(typed);
                AssertCurrent();
                Assert.NotSame(geometry, summary.Geometry);
                (geometry, properties) = (summary.Geometry, summary.Properties);
            }
            // A preparation that ends without a section leaves the history and its notice.
            var selection = model.SelectedEntities.ToArray();
            model.SetSelection(selection.Take(1));
            Complete(window.PrepareAsync());
            Assert.Null(model.Section);
            AssertOutdated(geometry, properties);
            Select();
            var run = window.PrepareAsync();
            AssertOutdated(geometry, properties);
            Complete(run);
            AssertCurrent();
            Assert.NotSame(geometry, summary.Geometry);
        }

        // Another file has no earlier state: its drawing starts without a section.
        Complete(window.LoadDrawingAsync(Read(ClosedSquare), "Andere.dxf"));
        Assert.False(column.IsVisible);
        Assert.False(model.IsSectionOutdated);
        Assert.Null(model.SectionProperties);
        window.Close();

        void Select() => model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));

        void AssertCurrent()
        {
            Assert.NotNull(model.Section);
            Assert.True(column.IsVisible);
            Assert.False(notice.IsVisible);
            Assert.DoesNotContain("outdated", summary.Classes);
            Assert.True(save.IsEffectivelyEnabled);
        }

        // From the first moment on, the section on display is history and no action applies to it.
        void AssertWithdrawn(SectionPreviewGeometry? geometry, SectionPropertiesView? properties)
        {
            Assert.Null(model.Section);
            Assert.True(model.IsSectionOutdated);
            Assert.True(column.IsVisible);
            Assert.NotNull(geometry);
            Assert.Same(geometry, summary.Geometry);
            Assert.Same(properties, summary.Properties);
            Assert.False(save.IsEffectivelyEnabled);
            Assert.False(Named<Button>(window, "ApplyButton").IsEffectivelyEnabled);
        }

        void AssertOutdated(SectionPreviewGeometry? geometry, SectionPropertiesView? properties)
        {
            AssertWithdrawn(geometry, properties);
            Assert.True(notice.IsVisible);
            Assert.StartsWith("Veraltet:", Named<TextBlock>(window, "OutdatedText").Text);
            Assert.Contains("outdated", summary.Classes);
        }
    }

    [Fact]
    public void AnExcludedCorrectionAlsoMarksTheSectionAsOutdated()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        Complete(window.LoadDrawingAsync(Read(GapSquare)));
        model.SetSelection(model.Geometry!.Strokes.Select(stroke => stroke.Entity));
        Complete(window.PrepareAsync());
        Assert.False(model.IsSectionOutdated);
        Assert.Single(model.Repairs).IsIncluded = false;
        Assert.True(model.HasSection);
        Assert.True(model.IsSectionOutdated);
        window.Close();
    }

    [Fact]
    public void AFileIsOpenedFromTheMiddleOfTheEmptyDrawingArea()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new CadImportPreviewWindow();
        DesktopControlEnvironment.ArrangeSection(window, 1100, 650);
        var open = Named<Button>(window, "OpenFileButton");
        Assert.Same(window.Model.OpenCommand, open.Command);
        Assert.True(open.IsEffectivelyVisible && open.IsEffectivelyEnabled);
        // Blue stays reserved for the final actions.
        Assert.Contains("secondary", open.Classes);
        // The button and its hint stand in the middle of the empty drawing.
        var canvas = Named<CadPreviewCanvas>(window, "DrawingCanvas");
        var prompt = Named<StackPanel>(window, "EmptyDrawing");
        var middle = prompt.TranslatePoint(new Point(prompt.Bounds.Width / 2, prompt.Bounds.Height / 2), canvas)!.Value;
        Assert.Equal(canvas.Bounds.Width / 2, middle.X, 1.0);
        Assert.Equal(canvas.Bounds.Height / 2, middle.Y, 1.0);
        Assert.True(Within(open, prompt));

        Complete(window.LoadDrawingAsync(Read(ClosedSquare), new string('x', 300) + ".dxf"));
        Relayout(window, 1100, 650);
        Assert.False(open.IsEffectivelyVisible);
        // The file stands at the right end of the status bar. A long name is cut off there, keeps clear of the status and is complete in its tip.
        var bar = Named<WorkspaceStatusBar>(window, "ImportStatusBar");
        var name = bar.FindControl<TextBlock>("ContextLabel")!;
        var status = bar.FindControl<TextBlock>("StatusLabel")!;
        Assert.Equal(new string('x', 300) + ".dxf", name.Text);
        Assert.Equal(name.Text, ToolTip.GetTip(name));
        Assert.True(name.Bounds.Width > 0);
        Assert.True(Within(name, bar));
        double left = name.TranslatePoint(default, bar)!.Value.X;
        Assert.True(left > bar.Bounds.Width / 2);
        Assert.True(status.Bounds.Width > 0);
        Assert.True(status.TranslatePoint(new Point(status.Bounds.Width, 0), bar)!.Value.X <= left);
        window.Close();
    }

    [Fact]
    public void ThePanelCountsWhatIsSelected()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        string second = ClosedSquare.Replace("|10|0|", "|10|10|", StringComparison.Ordinal).Replace("|10|4|", "|10|14|", StringComparison.Ordinal)
            .Replace("|11|0|", "|11|10|", StringComparison.Ordinal).Replace("|11|4|", "|11|14|", StringComparison.Ordinal).Replace("|5|1", "|5|2", StringComparison.Ordinal);
        Complete(window.LoadDrawingAsync(Read(ClosedSquare + second), "Profil.dxf"));
        var group = Named<ModelGroup>(window, "SelectionGroup");
        // As in the model panel, a group without content is hidden.
        Assert.False(group.IsVisible);
        var entities = model.Geometry!.Strokes.Select(stroke => stroke.Entity).ToArray();
        model.SetSelection(entities.Take(1));
        Assert.True(group.IsVisible);
        Assert.Equal((1, 2, true), (model.SelectedCount, model.OpenEndCount, model.HasOpenEnds));
        model.SetSelection(entities.Take(4));
        Assert.Equal((4, 0, false), (model.SelectedCount, model.OpenEndCount, model.HasOpenEnds));
        Assert.True(model.IsExtentProvisional);
        Complete(window.PrepareAsync());
        Assert.Equal((0, false), (model.HoleCount, model.IsExtentProvisional));
        model.ClearSelection();
        Assert.False(group.IsVisible);
        window.Close();
    }

    [Fact]
    public void TheToolRailOffersTheDrawingToolsBesideTheDrawing()
    {
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow();
        var model = window.Model;
        DesktopControlEnvironment.ArrangeSection(window, 1100, 650);
        var rail = Named<Border>(window, "ImportToolRail");
        (string Name, string Icon, string Label)[] expected =
        [
            ("RailElementButton", "CadElement", "Element"), ("RailContourButton", "CadContour", "Fläche"),
            ("RailClearButton", "CadClearSelection", "Auswahl aufheben"),
            ("RailLineButton", "CadLine", "Linie"), ("RailArcButton", "CadArc", "Kreisbogen"),
            ("RailRotateButton", "CadRotate", "Drehen"), ("RailMirrorButton", "CadMirror", "Spiegeln"),
            ("RailZoomInButton", "ZoomIn", "Vergrößern"), ("RailZoomOutButton", "ZoomOut", "Verkleinern"), ("RailFitButton", "ZoomFit", "Ansicht einpassen"),
        ];
        var tools = Named<StackPanel>(window, "ImportRailTools").Children.OfType<Button>().ToArray();
        Assert.Equal(expected.Select(tool => tool.Name), tools.Select(tool => tool.Name));
        double previousBottom = 0;
        foreach (var (tool, (_, icon, label)) in tools.Zip(expected))
        {
            Assert.Same(Application.Current!.FindResource("ToolbarIcon." + icon), Assert.Single(tool.GetVisualDescendants().OfType<Image>()).Source);
            Assert.Equal(label, Avalonia.Automation.AutomationProperties.GetName(tool));
            string? title = ToolTip.GetTip(tool) is StackPanel tip ? Assert.IsType<TextBlock>(tip.Children[0]).Text : Assert.IsType<string>(ToolTip.GetTip(tool));
            Assert.StartsWith(label, title);
            Assert.True(Within(tool, rail), tool.Name);
            var top = tool.TranslatePoint(default, rail)!.Value;
            Assert.Equal(rail.Bounds.Width / 2, top.X + tool.Bounds.Width / 2, 1);
            Assert.True(top.Y >= previousBottom, tool.Name);
            previousBottom = top.Y + tool.Bounds.Height;
        }
        // The rail is as tall as its tools and never covers the drawing, even in the smallest window.
        var area = Named<Border>(window, "DrawingArea");
        var canvas = Named<CadPreviewCanvas>(window, "DrawingCanvas");
        Assert.True(Within(rail, area));
        Assert.True(rail.TranslatePoint(new Point(rail.Bounds.Width, 0), area)!.Value.X <= canvas.TranslatePoint(default, area)!.Value.X);
        Assert.Equal(area.Bounds.Width, canvas.TranslatePoint(new Point(canvas.Bounds.Width, 0), area)!.Value.X, 3);

        // Without a drawing there is nothing to zoom or clear.
        string[] needDrawing = ["RailClearButton", "RailLineButton", "RailArcButton", "RailRotateButton", "RailMirrorButton", "RailZoomInButton", "RailZoomOutButton", "RailFitButton"];
        Assert.All(needDrawing, name => Assert.False(Named<Button>(window, name).IsEffectivelyEnabled, name));
        Complete(window.LoadDrawingAsync(Read(ClosedSquare)));
        DesktopControlEnvironment.ArrangeSection(window, 1100, 650);

        // The rail shows the single active mode; a second click on the active tool keeps it.
        foreach (string name in new[] { "Element", "Line", "Arc", "Contour", "Contour" })
        {
            Press(Named<ToggleButton>(window, $"Rail{name}Button"));
            foreach (string mode in new[] { "Element", "Contour", "Line", "Arc" })
                Assert.Equal(mode == name, Named<ToggleButton>(window, $"Rail{mode}Button").IsChecked);
        }
        double fitted = canvas.Zoom;
        Press(Named<Button>(window, "RailZoomInButton"));
        Assert.True(canvas.Zoom > fitted);
        Press(Named<Button>(window, "RailZoomOutButton"));
        Press(Named<Button>(window, "RailZoomOutButton"));
        Assert.True(canvas.Zoom < fitted);
        Press(Named<Button>(window, "RailFitButton"));
        Assert.Equal(fitted, canvas.Zoom, 9);
        var square = Stroke(model, 0, 0, 4, 0);
        model.Click(square.Entity, square.Curve);
        Assert.Equal(4, model.SelectedEntities.Count);
        Press(Named<Button>(window, "RailClearButton"));
        Assert.Empty(model.SelectedEntities);

        window.Close();

        // The click of the control itself: it toggles, runs the command and raises the event.
        static void Press(Button button)
        {
            Assert.True(button.IsEffectivelyEnabled, button.Name);
            typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(button, null);
        }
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
        Assert.True(Named<ModelGroup>(window, "AccuracyGroup").IsCollapsed);
        window.Show();
        DesktopControlEnvironment.ArrangeSection(window, 1100, 650);
        var root = (Control)window.Content!;

        var header = Named<Border>(window, "ImportHeaderBar");
        Assert.Equal(70, header.Bounds.Height);
        var actions = Named<StackPanel>(window, "ImportHeaderActions");
        Assert.True(Within(actions, root));
        Assert.True(Named<TextBlock>(window, "ImportTitle").Bounds.Right <= actions.Bounds.Left);

        Assert.All(new[] { "ImportStatusBar", "ImportToolRail" }, name => Assert.True(Within(Named<Control>(window, name), root), name));

        // Without a verified section: the panel on the left, as wide as in a project window, and the drawing in all remaining width.
        var tools = Named<PanelHost>(window, "DrawingPanelHost");
        var drawing = Named<Border>(window, "DrawingArea");
        var results = Named<Border>(window, "ResultColumn");
        Assert.False(results.IsVisible);
        double panel = EditorViewModel.OpenModelPanelWidth(1100);
        Assert.Equal(panel, tools.Bounds.Width);
        Assert.Equal(0, tools.TranslatePoint(default, root)!.Value.X, 3);
        Assert.Equal(panel, drawing.TranslatePoint(default, root)!.Value.X, 3);
        Assert.Equal(1100, drawing.TranslatePoint(new Point(drawing.Bounds.Width, 0), root)!.Value.X, 3);

        // Every row of the panel has the same two edges, whether it shows a value or takes an input.
        Named<ModelGroup>(window, "AccuracyGroup").IsCollapsed = false;
        Relayout(window, 1100, 650);
        var rowsOfPanel = tools.GetVisualDescendants().OfType<Grid>().Where(grid => grid.Classes.Contains("panelRow") && grid.IsEffectivelyVisible).ToArray();
        Assert.InRange(rowsOfPanel.Length, 7, 9);
        Assert.Single(rowsOfPanel.Select(row => Math.Round(row.Children[0].TranslatePoint(default, tools)!.Value.X, 1)).Distinct());
        Assert.Single(rowsOfPanel.Select(row => Math.Round(row.Children[1].TranslatePoint(new Point(row.Children[1].Bounds.Width, 0), tools)!.Value.X, 1)).Distinct());
        foreach (var row in rowsOfPanel)
        {
            Assert.InRange(((TextBlock)row.Children[0]).TextLayout.TextLines.Count, 1, 2);
            foreach (var input in row.GetVisualDescendants().OfType<TextBox>().Where(input => input.IsEffectivelyVisible))
                Assert.True(input.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().Single() is { } text && text.TextLayout.WidthIncludingTrailingWhitespace <= text.Bounds.Width + .5, $"{input.Name} {input.Text}");
        }
        Named<ModelGroup>(window, "AccuracyGroup").IsCollapsed = true;
        Relayout(window, 1100, 650);

        var status = Named<WorkspaceStatusBar>(window, "ImportStatusBar");
        Assert.Equal(650, status.TranslatePoint(new Point(0, status.Bounds.Height), root)!.Value.Y, 3);
        Assert.True(status.Bounds.Height >= 28);
        Assert.Equal(drawing.TranslatePoint(new Point(0, drawing.Bounds.Height), root)!.Value.Y,
            status.TranslatePoint(default, root)!.Value.Y, 3);
        // The note lies completely within the drawing, beside its place, with its controls side by side.
        var flyout = Named<Border>(window, "ReviewFlyout");
        Relayout(window, 1100, 650);
        Assert.True(flyout.IsEffectivelyVisible && Within(flyout, drawing));
        var shown = Named<CadPreviewCanvas>(window, "DrawingCanvas");
        var place = shown.ScreenOf(window.Model.CurrentProblem!, null)!.Value;
        // The whole drawing is shown and this place is at its lower edge: the note moves above it instead of covering it.
        Assert.True(flyout.Bounds.Bottom <= place.Top, $"{flyout.Bounds} {place}");
        Press(Named<MenuItem>(window, "ShowProblemMenuItem"));
        Relayout(window, 1100, 650);
        place = shown.ScreenOf(window.Model.CurrentProblem!, null)!.Value;
        Assert.True(place.Top > 0 && flyout.Bounds.Top >= place.Bottom, $"{flyout.Bounds} {place}");
        Assert.True(Within(flyout, drawing));
        // Going through the places belongs to the title. Closing the note and all ways to close the gap share one row.
        Control[][] rows = [[Named<TextBlock>(window, "ReviewTitle"), Named<Button>(window, "PreviousProblemButton"), Named<TextBlock>(window, "ProblemPositionText"), Named<Button>(window, "NextProblemButton")],
            [Named<Button>(window, "ReviewCloseButton"), Named<Button>(window, "CloseGapButton"), Named<Button>(window, "BridgeButton"), Named<Button>(window, "CurveButton")]];
        foreach (var row in rows)
        {
            Assert.All(row, control => Assert.True(control.IsEffectivelyVisible && Within(control, flyout), control.Name));
            for (int i = 1; i < row.Length; i++)
            {
                var (left, right) = (row[i - 1].TranslatePoint(new Point(row[i - 1].Bounds.Width, row[i - 1].Bounds.Height / 2), flyout)!.Value, row[i].TranslatePoint(new Point(0, row[i].Bounds.Height / 2), flyout)!.Value);
                Assert.True(right.X >= left.X && Math.Abs(right.Y - left.Y) <= 1, $"{row[i].Name} {left} {right}");
            }
        }
        Assert.True(rows[0][0].TranslatePoint(new Point(0, rows[0][0].Bounds.Height), flyout)!.Value.Y <= rows[1][0].TranslatePoint(default, flyout)!.Value.Y);
        var position = Named<TextBlock>(window, "ProblemPositionText");
        Assert.True(Within(position, flyout));
        Assert.Equal(1, position.TextLayout.TextLines.Count);
        Assert.True(position.Bounds.Left >= Named<TextBlock>(window, "ReviewTitle").Bounds.Right);

        // With a verified section: the result column appears on the right and stays when an input changes.
        Complete(window.LoadDrawingAsync(Read(ClosedSquare)));
        window.Model.SetSelection(window.Model.Geometry!.Strokes.Select(s => s.Entity));
        Complete(window.PrepareAsync());
        Assert.True(results.IsVisible);
        Named<TextBox>(window, "ScaleInput").Text = "1:2";
        Assert.True(results.IsVisible);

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
        Assert.True(sectionArea.Bounds.Width >= 400, $"Drawing area has {sectionArea.Bounds.Width}.");
        // The section values fit the column width; at the minimum height they scroll within the result column only.
        var values = Named<SectionPropertiesTable>(verified, "ValuesTable");
        Assert.InRange(values.Bounds.Width, 1, resultColumn.Bounds.Width - 24);
        Assert.All(values.GetVisualDescendants().OfType<TextBlock>(), text => Assert.True(Within(text, verifiedRoot), text.Text));
        Assert.True(Within(Named<ScrollViewer>(verified, "ResultScroll"), verifiedRoot));
        // Name and notice stay in place above the scrolling values, also in the outdated state.
        Named<TextBox>(verified, "ScaleInput").Text = "1:2";
        Relayout(verified, 1100, 650);
        var parts = new Control[] { Named<TextBlock>(verified, "ResultTitle"), Named<Border>(verified, "OutdatedNotice"),
            Named<ScrollViewer>(verified, "ResultScroll") };
        Assert.All(parts, part => Assert.True(part.IsEffectivelyVisible && Within(part, resultColumn), part.Name));
        for (int i = 1; i < parts.Length; i++)
            Assert.True(parts[i].TranslatePoint(default, resultColumn)!.Value.Y
                >= parts[i - 1].TranslatePoint(new Point(0, parts[i - 1].Bounds.Height), resultColumn)!.Value.Y - 0.5, parts[i].Name);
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

        // Excluded, the gap is an open end of the drawing and a problem at the same place.
        Assert.Single(model.Repairs).IsIncluded = false;
        Complete(model.Running);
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

    // The drawing point in the middle of the upper part, where a located place is shown above its note.
    private static Point Shown(CadPreviewCanvas canvas) =>
        new((canvas.Bounds.Width / 2 - canvas.Offset.X) / canvas.Zoom, (canvas.Offset.Y - canvas.PlaceHeight / 2) / canvas.Zoom);

    // A command button acts through its command, as a pointer click or an automation invoke would.
    private static void Press(MenuItem item)
    {
        Assert.True(item.IsEnabled && item.Command!.CanExecute(item.CommandParameter), item.Name);
        item.Command.Execute(item.CommandParameter);
    }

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
