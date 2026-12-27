using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// A finished contour is a geometric section like the shapes given by dimensions, and never a custom one: its form, name,
/// drawing, values, identity, installation and draft. Nothing here uses the CAD import.
/// </summary>
public sealed class ContourProfileTests
{
    private static Length Mm(double value) => Length.FromMillimeters(value);
    private static SectionPoint P(double y, double z) => SectionPoint.FromMeters(y / 1000, z / 1000);
    private static readonly AngleSectionGeometry Angle = new(Mm(100), Mm(60), Mm(8), Mm(10));
    private static readonly RectangularHollowSectionGeometry Tube = new(Mm(60), Mm(100), Mm(4), Mm(6));

    private static ContourSectionDefinition Contour(IGeometricSectionDefinition source) => new(source switch
    {
        IParametricSectionDefinition parametric => parametric.Geometry,
        _ => ((ContourSectionDefinition)source).Geometry
    });

    /// <summary>A plate with a round hole, drawn away from the zero point, so that nothing depends on its position.</summary>
    private static ContourSectionDefinition Plate(double width = 80, double height = 50, double hole = 30, double y = 1200, double z = -700)
    {
        SectionPoint[] corners = [P(y, z), P(y + width, z), P(y + width, z + height), P(y, z + height)];
        var start = P(y + hole + 5, z + 20);
        return new(new(new SectionContour(corners.Select((corner, i) => new SectionLine(corner, corners[(i + 1) % 4]))),
            [new SectionContour([new SectionArc(P(y + hole, z + 20), start, start, ArcDirection.Counterclockwise)])]));
    }

    /// <summary>The same elements constructed again, as reading a stored definition does it.</summary>
    private static ContourSectionDefinition Rebuilt(ContourSectionDefinition section)
    {
        SectionContour Again(SectionContour contour) => new(contour.Segments.Select(segment => segment is SectionArc arc
            ? new SectionArc(arc.Center, arc.Start, arc.End, arc.Direction) : (SectionSegment)new SectionLine(segment.Start, segment.End)));
        return new(new(Again(section.Geometry.OuterContour), section.Geometry.Holes.Select(Again)));
    }

    // ---- form and name ----------------------------------------------------------------------------------------------

    [Fact]
    public void EveryDefinitionHasItsOwnFormAndUnknownGeometryIsNeverACustomSection()
    {
        Assert.Equal(SectionEditorType.Contour, SectionForms.Of(Plate()));
        Assert.Equal(SectionEditorType.Angle, SectionForms.Of(Angle));
        Assert.Equal(SectionEditorType.Manual, SectionForms.Of(Manual()));
        Assert.Equal(SectionEditorType.Manual, SectionForms.Of(null));
        Assert.Throws<ArgumentException>(() => SectionForms.Of(new Unknown(Angle)));
        Assert.Equal(Enum.GetValues<SectionEditorType>().Order(), SectionForms.All.Order());
        // A contour is listed and filtered like every form, but cannot be started from a list of shapes.
        Assert.DoesNotContain(SectionDefinitionViewModel.AvailableForms(), form => form.Value == SectionEditorType.Contour);
        Assert.DoesNotContain(new SectionDefinitionViewModel().ShapeChoices, form => form.Value == SectionEditorType.Contour);
    }

    [Theory]
    [InlineData("de-DE", "Konturprofil 80 × 50 mm")]
    [InlineData("en-US", "Contour profile 80 × 50 mm")]
    public void TheDesignationStatesTheOuterDimensionsWhereverTheContourWasDrawn(string culture, string expected)
    {
        using var scope = new UiCultureScope(culture);
        Assert.Equal(expected, SectionDisplay.Name(Plate()));
        Assert.Equal(expected, SectionDisplay.Name(Plate(y: 0, z: 0)));
        // Results carry no rounding mark: the extent is measured, not entered.
        Assert.DoesNotContain("≈", SectionDisplay.Name(Plate(y: 1e5 / 3)));
    }

    // ---- drawing and values -----------------------------------------------------------------------------------------

    public static TheoryData<string, double[]> OutermostPoints => new()
    {
        // left and right end of the width (z), lower and upper end of the height (y), in mm from the lower left corner
        { "tube", [6, 6, 6, 6] },         // rounded corners: where the straight edge begins
        { "round", [24.15, 24.15, 24.15, 24.15] },
        { "T", [72, 72, 27, 0] },         // the width belongs to the flange, the height begins at the web
        { "tilted", [0, 0, 0, 0] },       // edges a drawing leaves slightly off the axis
    };

    [Theory]
    [MemberData(nameof(OutermostPoints))]
    public void TheDimensionsBeginAtTheOutermostPointsNearestToTheirLines(string shape, double[] expected)
    {
        SectionPoint[] tilted = [P(500, 300), P(580, 300.000001), P(580.000001, 380), P(500.000001, 380.000001)];
        var section = shape switch
        {
            "tube" => Contour(Tube),
            "round" => Contour(new CircularHollowSectionGeometry(Mm(48.3), Mm(4))),
            "T" => Contour(new TSectionGeometry(Mm(80), Mm(60), Mm(6), Mm(8), Mm(4))),
            _ => new ContourSectionDefinition(new(new SectionContour(tilted.Select((p, i) => new SectionLine(p, tilted[(i + 1) % 4])))))
        };
        var drawing = SectionPreviewGeometryResolver.FromSection(section);
        var (b, h) = (drawing.Dimensions["b"], drawing.Dimensions["h"]);
        double[] actual = [b.Start.Y, b.End.Y, h.Start.X, h.End.X];
        Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second * 1000, 4));
        Assert.Equal((0, drawing.Width, 0, drawing.Height), (b.Start.X, b.End.X, h.Start.Y, h.End.Y));
    }

    [Theory]
    [InlineData("de-DE", "b = 33,3 mm")]
    [InlineData("en-US", "b = 33.3 mm")]
    public void ADimensionIsMeasuredAndShowsTheNumberOfTheText(string culture, string expected)
    {
        using var scope = new UiCultureScope(culture);
        // The input format would mark this value as rounded.
        var section = Plate(width: 1e2 / 3, hole: 15);
        var layout = SectionPreviewDrawingLayout.Create(SectionPreviewGeometryResolver.FromSection(section), new(420, 440), UnitCatalog.Millimeter,
            text => new(text.PlainText.Length * 7, 16));
        string text = layout.Dimensions.Single(d => d.Key == "b").Text;
        Assert.DoesNotContain("≈", text);
        Assert.Contains(text["b = ".Length..^" mm".Length] + " ×", SectionDisplay.Extent(section, ResultPresentationOptions.Default));
        Assert.Equal(expected, text.Replace(SectionDisplay.NoBreakSpace, " "));
    }

    [Fact]
    public void TheDrawingAndTheValuesAreThoseOfTheGeometry()
    {
        var preview = SectionPreviewGeometryResolver.Of(Contour(Tube))!;
        var parametric = SectionPreviewGeometryResolver.Of(Tube)!;
        Assert.True(preview.IsContour);
        Assert.Equal(2, preview.Contours.Count);
        Assert.Equal(parametric.Width, preview.Width, 12);
        Assert.Equal(parametric.Height, preview.Height, 12);
        Assert.Equal(new[] { "b", "h" }, preview.Dimensions.Keys.Order());
        Assert.Equal((.06, .1), (Math.Round(preview.Dimensions["b"].Value, 12), Math.Round(preview.Dimensions["h"].Value, 12)));
        Assert.Null(SectionPreviewGeometryResolver.Of(Manual()));
        Assert.Null(SectionPreviewGeometryResolver.Of(null));

        var (expected, actual) = (SectionPropertyModel.Of(Tube), SectionPropertyModel.Of(Contour(Tube)));
        Assert.False(actual.IsGiven);
        Assert.Equal(expected.Area, actual.Area, 15);
        Assert.Equal(expected.ListAxes.Y!.Inertia, actual.ListAxes.Y!.Inertia, 1e-18);
        Assert.Equal(expected.ListAxes.Z!.ModulusMin, actual.ListAxes.Z!.ModulusMin, 1e-16);
    }

    // ---- identity ---------------------------------------------------------------------------------------------------

    [Fact]
    public void OnlyTheSameStoredGeometryIsTheSameDefinition()
    {
        var plate = Plate();
        Assert.True(ProjectState.SectionContentEquals(plate, Rebuilt(plate)));
        Assert.True(ProjectState.SectionContentEquals(Contour(Tube), Rebuilt(Contour(Tube))));
        // Area and every moment agree, the shape does not.
        var mirrored = Plate(hole: 50);
        Assert.Equal(plate.Area.SquareMeters, mirrored.Area.SquareMeters, 1e-15);
        Assert.Equal(plate.GeometryProperties.Iy.MetersToTheFourth, mirrored.GeometryProperties.Iy.MetersToTheFourth, 1e-18);
        Assert.Equal(plate.GeometryProperties.Iz.MetersToTheFourth, mirrored.GeometryProperties.Iz.MetersToTheFourth, 1e-18);
        Assert.False(ProjectState.SectionContentEquals(plate, mirrored));
        Assert.False(ProjectState.SectionContentEquals(plate, new ContourSectionDefinition(new(plate.Geometry.OuterContour))));
        Assert.False(ProjectState.SectionContentEquals(plate, Plate(height: 50.000000001)));
        // No similarity: neither a moved contour nor the parametric shape with the same outline is the same definition.
        Assert.False(ProjectState.SectionContentEquals(plate, Plate(y: 1201)));
        Assert.False(ProjectState.SectionContentEquals(Contour(Tube), Tube));
        Assert.False(ProjectState.SectionContentEquals(Contour(Tube), Manual()));
    }

    [Fact]
    public void ThePointThatFixesTheRadiusOfAnArcBelongsToTheDefinition()
    {
        // Mirroring reverses the elements, and an arc then keeps its radius from its end. Its ends alone do not tell that.
        var reversed = new ContourSectionDefinition(new(Contour(Tube).Geometry.OuterContour.Reversed()));
        Assert.True(ProjectState.SectionContentEquals(reversed, new ContourSectionDefinition(new(Contour(Tube).Geometry.OuterContour.Reversed()))));
        Assert.False(ProjectState.SectionContentEquals(reversed, Rebuilt(reversed)));
    }

    [Fact]
    public void AProjectListsEqualContoursOnceAndDifferentOnesSeparately()
    {
        var plate = Plate();
        var definitions = new ProjectDefinitions([Draft(plate), Draft(Rebuilt(plate)), Draft(Plate(hole: 50)), Draft(Angle)]);
        Assert.Equal([2, 1, 1], definitions.SectionSnapshots().Select(s => s.Segments.Count));

        static SegmentDraft Draft(ISectionDefinition section) =>
            new(Guid.NewGuid(), Length.FromMeters(1), null, section, new SegmentBending.InstalledGeometry(default), "P");
    }

    // ---- library list -----------------------------------------------------------------------------------------------

    [Fact]
    public void TheLibraryGroupsFiltersAndFindsContoursBetweenTheShapesAndCustomSections()
    {
        using var scope = new UiCultureScope("de-DE");
        var library = new UserSectionLibrary([new("Eigenes", Manual()), new("8080", Plate()), new("L", Angle), new("Schiene", Plate(hole: 50), "Maschine")],
            [new SectionLibraryGroup("Maschine")]);
        SectionListResult Build(string search = "", string? filter = null) => SectionLibraryListBuilder.Build(library, [],
            new(search, filter, SectionListColumn.Name, false, new HashSet<string> { "shape:Contour" }), ResultPresentationOptions.Default);

        Assert.Equal(["Maschine", "Winkelprofil", "Konturprofile", "Benutzerdefiniert"], Build().Rows.Where(r => r.IsHeader).Select(r => r.Title));
        var row = Build(filter: "shape:Contour").Rows.Single(r => !r.IsHeader);
        Assert.Equal(("8080", SectionEditorType.Contour), (row.DisplayName, row.IconType));
        Assert.True(row.Choice!.HasGeometry);
        Assert.NotNull(row.Choice.Profile);
        Assert.NotNull(row.Iy);
        Assert.Equal(["8080", "Schiene"], Build("Konturprofil").VisibleNames.Order());
        Assert.Equal(["8080", "Schiene"], Build("80 × 50").VisibleNames.Order());
    }

    // ---- installation -----------------------------------------------------------------------------------------------

    private static MainWindowViewModel Setup(ISectionDefinition first)
    {
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        main.Setup.SelectedSection = first;
        return main;
    }
    private static SectionInstallation Installed(MainWindowViewModel main) =>
        Assert.IsType<SegmentBending.InstalledGeometry>(main.Setup.Bending).Installation;

    [Fact]
    public void AnotherContourStartsUprightAndTheSameOneStaysInstalledAsItIs()
    {
        var turned = SectionInstallation.FromParts(1, .1234567890123);
        var plate = Plate();
        var main = Setup(plate);
        Assert.Equal(SectionInstallation.Zero, Installed(main));
        main.Setup.Bending = new SegmentBending.InstalledGeometry(turned);

        Assert.True(main.Setup.PickSection(Rebuilt(plate), "Renamed"));
        Assert.Equal(turned, Installed(main));
        Assert.True(main.Setup.PickSection(Plate(hole: 50), null));
        Assert.Equal(SectionInstallation.Zero, Installed(main));

        // A form given by dimensions keeps its angle through a change of them.
        Assert.True(main.Setup.PickSection(new RectangleSectionGeometry(Mm(40), Mm(80)), null));
        main.Setup.Bending = new SegmentBending.InstalledGeometry(turned);
        Assert.True(main.Setup.PickSection(new RectangleSectionGeometry(Mm(50), Mm(80)), null));
        Assert.Equal(turned, Installed(main));
        Assert.True(main.Setup.PickSection(plate, null));
        Assert.Equal(SectionInstallation.Zero, Installed(main));
    }

    [Fact]
    public void TheSegmentCardShowsAndTurnsAContourLikeEveryGeometry()
    {
        var card = Setup(Contour(Angle)).Setup.SelectedCard;
        Assert.Equal(SectionEditorType.Contour, card.SectionType);
        Assert.True(card.ShowAngles && card.ShowOrientation);
        Assert.Equal(1, card.Profile!.Contours.Count);
        // The principal axes are offered where bending uses them, as for an angle section.
        Assert.Equal(["0°", "90°", "180°", "270°", "U", "V"], card.Orientations.Select(o => o.Label));
    }

    [Fact]
    public void TheSegmentCardOffersOnlyOrientationsThatLookDifferent()
    {
        static string[] Labels(IGeometricSectionDefinition section) => [.. Setup(section).Setup.SelectedCard.Orientations.Select(o => o.Label)];
        var square = new RectangularHollowSectionGeometry(Mm(60), Mm(60), Mm(4), Mm(6));
        // A contour gets the same choice as the form it has the shape of.
        foreach (var form in new IGeometricSectionDefinition[] { Tube, square, new TSectionGeometry(Mm(100), Mm(60), Mm(8), Mm(10), Mm(5)),
            new ISectionGeometry(Mm(100), Mm(100), Mm(8), Mm(10), Mm(9)) })
            Assert.Equal(Labels(form), Labels(Contour(form)));
        Assert.Equal(["0°", "90°"], Labels(Contour(Tube)));
        Assert.Equal(["0°", "45°"], Labels(Contour(square)));
        Assert.Equal(["0°", "45°"], Labels(Grooved(0)));
        Assert.Equal(["0°", "90°", "180°", "270°"], Labels(Plate(hole: 40)).Take(4));

        // Turning a round tube changes nothing, whether it was entered or imported.
        var round = new CircularHollowSectionGeometry(Mm(48), Mm(4));
        foreach (var section in new IGeometricSectionDefinition[] { round, Contour(round) })
        {
            var card = Setup(section).Setup.SelectedCard;
            Assert.False(card.ShowOrientation || card.ShowAngles || card.ShowSingleAxis);
            Assert.Empty(card.Orientations);
        }
    }

    [Fact]
    public void AStoredAngleStaysAndIsShownByTheOrientationThatLooksTheSame()
    {
        var main = Setup(Grooved(0));
        var card = main.Setup.SelectedCard;
        foreach (int turn in new[] { 1, 2, 3 })
        {
            var stored = new SegmentBending.InstalledGeometry(SectionInstallation.Zero.AddQuarterTurns(turn));
            main.Setup.Bending = stored;
            var selected = Assert.Single(card.Orientations, option => option.Selected);
            Assert.Same(card.Orientations[0], selected);
            Assert.Equal(new[] { "90°", "180°", "−90°" }[turn - 1], selected.Label);
            selected.Command.Execute(null);
            Assert.Equal(stored, main.Setup.Bending);
        }
        // Any other angle can still be entered.
        main.Setup.Bending = new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(.3));
        Assert.True(card.CanChooseAngle && card.ShowInstalledIcon);
    }

    [Fact]
    public void RoundedCoordinatesNeitherHideTheSymmetryNorOfferMeaninglessPrincipalAxes()
    {
        // The rounding of a drawing couples the bending a little and gives the principal axes an arbitrary direction.
        var rounded = Grooved(.002);
        Assert.Contains(rounded.Axes, axis => axis.AxisDesignation == SectionAxisDesignation.U);
        var main = Setup(rounded);
        var card = main.Setup.SelectedCard;
        Assert.Equal(["0°", "45°"], card.Orientations.Select(option => option.Label));

        // Beside a manual section only the principal axes are possible. Both look the same, so one of them is enough.
        main.Setup.Bending = new SegmentBending.InstalledGeometry(SectionInstallation.FromPlanarAxis(rounded, SectionAxisDesignation.U));
        main.Setup.AddSegmentCommand.Execute(null);
        main.Setup.SelectedSegmentIndex = 1;
        main.Setup.SelectedSection = Manual();
        card = main.Setup.Cards[0];
        Assert.True(card.DiscreteInstallation);
        Assert.Equal("U", Assert.Single(card.Orientations, option => option.Command.CanExecute(null)).Label);
        Assert.Equal(card.Orientations.Count, card.Orientations.Select(option => option.Label).Distinct().Count());
        Assert.DoesNotContain(card.Orientations, option => option.Label == "V");
    }

    [Fact]
    public void OfTwoOrientationsThatLookTheSameThePossibleOneIsOffered()
    {
        // Drawn 0.0001° out of true: nothing the eye can see, but coupled bending in the drawn position.
        double angle = 1e-4 * Math.PI / 180;
        SectionPoint[] corners = [.. new[] { (0.0, 0.0), (40, 0), (40, 80), (0, 80) }.Select(p =>
            P(p.Item1 * Math.Cos(angle) - p.Item2 * Math.Sin(angle), p.Item1 * Math.Sin(angle) + p.Item2 * Math.Cos(angle)))];
        var skewed = new ContourSectionDefinition(new(new SectionContour(corners.Select((corner, i) => new SectionLine(corner, corners[(i + 1) % 4])))));
        var main = Setup(skewed);
        Assert.Equal(["0°", "90°"], main.Setup.SelectedCard.Orientations.Select(option => option.Label));
        main.Setup.Bending = new SegmentBending.InstalledGeometry(SectionInstallation.FromPlanarAxis(skewed, SectionAxisDesignation.U));
        main.Setup.AddSegmentCommand.Execute(null);
        main.Setup.SelectedSegmentIndex = 1;
        main.Setup.SelectedSection = Manual();
        var options = main.Setup.Cards[0].Orientations;
        Assert.Equal(["U", "V"], options.Select(option => option.Label).Order());
        Assert.All(options, option => Assert.True(option.Command.CanExecute(null)));
    }

    /// <summary>A square extrusion with a groove in every side and a round core. One groove can be wider by an error of the drawing.</summary>
    private static ContourSectionDefinition Grooved(double error)
    {
        var points = Enumerable.Range(0, 4).SelectMany(side => new[] { (20.0, -20.0), (20.0, -4.0), (12.0, -4.0), (12.0, side == 1 ? 4 + error : 4.0), (20.0, side == 1 ? 4 + error : 4.0) }
            .Select(p => side switch { 0 => p, 1 => (-p.Item2, p.Item1), 2 => (-p.Item1, -p.Item2), _ => (p.Item2, -p.Item1) })).Select(p => P(p.Item1, p.Item2)).ToArray();
        return new(new(new SectionContour(points.Select((p, i) => new SectionLine(p, points[(i + 1) % points.Length]))),
            [new SectionContour([new SectionArc(P(0, 0), P(5, 0), P(5, 0), ArcDirection.Counterclockwise)])]));
    }

    // ---- draft and history ------------------------------------------------------------------------------------------

    private static SectionDefinitionViewModel Open(ISectionDefinition section, SectionInstallation installation, string? name = "8080") =>
        new(initialState: new(section, new SegmentBending.InstalledGeometry(installation), name), otherSections: []);

    [Fact]
    public async Task AnOpenedContourIsShownUnchangedAndKeepsItsInstallationThroughARename()
    {
        using var scope = new UiCultureScope("de-DE");
        var (plate, turned) = (Plate(), SectionInstallation.FromParts(1, .1234567890123));
        var editor = Open(plate, turned);
        Assert.True(editor.IsContour);
        Assert.False(editor.IsManual);
        Assert.Empty(editor.Parameters);
        Assert.Same(plate, editor.Section);
        Assert.True(editor.HasPreview && editor.Preview!.IsContour);
        Assert.False(editor.HasPendingChanges);
        Assert.False(editor.CanUndo);
        Assert.Equal("Konturprofil 80 × 50 mm", editor.TechnicalName);
        // The designation tells no contours apart, so the name cannot be reset to it.
        Assert.False(editor.ResetNameCommand.CanExecute(null));
        editor.ResetName();
        Assert.Equal("8080", editor.DisplayName);

        editor.BeginNameEdit(); editor.PendingName = "Schiene";
        Assert.True(editor.CommitName());
        Assert.True(editor.HasPendingChanges);
        SectionDefinitionResult? result = null;
        editor.CloseRequested += value => result = value;
        Assert.True(await editor.ConfirmAsync());
        Assert.Same(plate, result!.Section);
        Assert.Equal(("Schiene", false), (result.DisplayName, result.IsAutomaticName));
        Assert.Equal(turned, Assert.IsType<SegmentBending.InstalledGeometry>(result.Bending).Installation);
    }

    [Fact]
    public void ReplacingAContourIsOneStepThatUndoAndRedoFollowExactly()
    {
        var (plate, other, turned) = (Plate(), Plate(width: 90), SectionInstallation.FromParts(1, .1234567890123));
        var editor = Open(plate, turned);
        Assert.True(editor.LoadTemplate(other, "Other"));
        Assert.Same(other, editor.Section);
        Assert.Equal(.09, editor.Preview!.Width, 12);
        Assert.Equal(SectionInstallation.Zero, editor.PreviewInstallation);
        Assert.True(editor.HasPendingChanges);

        Assert.True(editor.Undo());
        Assert.Same(plate, editor.Section);
        Assert.Equal(.08, editor.Preview!.Width, 12);
        Assert.Equal(("8080", turned), (editor.DisplayName, editor.PreviewInstallation));
        Assert.False(editor.CanUndo || editor.HasPendingChanges);

        Assert.True(editor.Redo());
        Assert.Same(other, editor.Section);
        Assert.Equal(("Other", SectionInstallation.Zero), (editor.DisplayName, editor.PreviewInstallation));
        Assert.True(editor.LoadTemplate(Rebuilt(plate), "8080"));
        Assert.Equal(turned, editor.PreviewInstallation);
        Assert.False(editor.HasPendingChanges);
        // The geometry alone is a change, also under the same name.
        Assert.True(editor.LoadTemplate(other, "8080"));
        Assert.True(editor.HasPendingChanges);
    }

    [Fact]
    public void AContourCanReplaceAnotherFormAndOnlyExistsWhereOneWasTakenOver()
    {
        var editor = Open(new RectangleSectionGeometry(Mm(40), Mm(80)), SectionInstallation.Zero, null);
        editor.SelectForm(SectionEditorType.Contour);
        Assert.Equal(SectionEditorType.Rectangle, editor.Type);
        Assert.True(editor.LoadTemplate(Contour(Angle), "Contour"));
        Assert.Equal([SectionAxisDesignation.U, SectionAxisDesignation.V], editor.Section!.Axes.Select(a => a.AxisDesignation));
        Assert.True(editor.Undo());
        Assert.IsType<RectangleSectionGeometry>(editor.Section);
        Assert.True(editor.Redo());
        Assert.IsType<ContourSectionDefinition>(editor.Section);
        editor.SelectForm(SectionEditorType.Rectangle);
        Assert.IsType<RectangleSectionGeometry>(editor.Section);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALibraryEntryWithAContourIsEditedWithoutTouchingItsGeometry(bool coupled)
    {
        var contour = coupled ? Contour(Angle) : Plate();
        SectionLibraryEntry? saved = null;
        var editor = new SectionDefinitionViewModel(showLibraryOption: false, mode: SectionEditorMode.LibraryEntry,
            initialState: new(contour, new SegmentBending.PlanarAxis(contour.Axes[0].AxisDesignation), "8080"),
            saveTemplate: entry => { saved = entry; return Task.FromResult<string?>(null); });
        editor.BeginLibraryEntry(SectionGroupTarget.Shape, false);
        Assert.False(editor.HasPendingChanges);
        Assert.True(editor.SetFavorite(true));
        Assert.True(await editor.ConfirmAsync());
        Assert.Same(contour, saved!.Section);
        Assert.Equal(("8080", false), (saved.Name, saved.IsAutomaticName));
    }

    private static ManualSectionDefinition Manual() => new(Area.FromSquareMeters(.001), new(SectionAxisDesignation.Y,
        SecondMomentOfArea.FromMetersToTheFourth(1e-6), SectionModulus.FromCubicMeters(2e-5)));

    private sealed class Unknown(AngleSectionGeometry inner) : IGeometricSectionDefinition
    {
        public SectionGeometry Geometry => inner.Geometry;
        public SectionGeometryProperties GeometryProperties => inner.GeometryProperties;
        public Area Area => inner.Area;
        public IReadOnlyList<SectionAxisProperties> Axes => inner.Axes;
        public SectionAxisProperties GetAxis(SectionAxisDesignation axis) => inner.GetAxis(axis);
    }
}
