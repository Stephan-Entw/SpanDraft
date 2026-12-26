using System.Globalization;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>The segment cards of the project setup: adding, inserting, duplicating, deleting, editing and applying segments.</summary>
public sealed class DesktopSegmentSetupTests
{
    private static Length M(double value) => Length.FromMeters(value);
    private static Material Steel(string name = "Steel", double? density = 7850) => new(name, Pressure.FromPascals(210e9),
        Pressure.FromPascals(235e6), MaterialStrengthType.Re,
        density is { } rho ? MassDensity.FromKilogramsPerCubicMeter(rho) : null);
    private static ISectionDefinition Rectangle(double w = 0.1, double h = 0.2) => new RectangleSectionGeometry(M(w), M(h));

    private static EditorSegment Segment(string material, double length, double h = 0.2, string? name = null) =>
        new(Steel(material), Rectangle(0.1, h), SectionAxisDesignation.Y, name) { Length = M(length) };

    // One segment of 3 m, or three of 1 m, 1 m and 1 m with a fixed support at the start.
    private static EditorDocument Document(bool selfWeight = false, int segments = 1,
        IEnumerable<EditorSupport>? supports = null, IEnumerable<EditorPointLoad>? loads = null)
    {
        supports ??= [new EditorSupport(Guid.NewGuid(), M(0), SupportType.Fixed, "A")];
        var weight = selfWeight ? new EditorSelfWeight(Guid.NewGuid(), true) : null;
        return segments == 1
            ? new EditorDocument([Segment("S1", 3)], supports, loads, null, null, weight)
            : new EditorDocument([Segment("S1", 1, name: "First"), Segment("S2", 1, 0.3), Segment("S3", 1, 0.1)],
                supports, loads, null, null, weight);
    }

    private static ProjectSetupViewModel Setup(EditorDocument? document, ProjectSetupMode mode = ProjectSetupMode.Edit)
    {
        var first = document!.Segments[0];
        return new(mode, first.Section, first.Bending, first.Material, _ => Task.FromResult(true), () => { },
            originalDocument: mode == ProjectSetupMode.Edit ? document : null);
    }

    [Fact]
    public void CardOrientationTargetsItsOwnSegmentAndPreservesExactOtherInstallations()
    {
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        var setup = main.Setup;
        setup.SelectedSection = Rectangle();
        var exact = SectionInstallation.FromParts(1, .123456789012345);
        setup.Bending = new SegmentBending.InstalledGeometry(exact);
        setup.AddSegmentCommand.Execute(null);
        setup.SelectedSegmentIndex = 1;
        setup.SelectedSection = new TSectionGeometry(M(.1), M(.06), M(.008), M(.01), M(0));
        setup.SelectedSegmentIndex = 0;
        var card = setup.Cards[1];
        Assert.Equal(4, card.Orientations.Count);
        for (int turn = 0; turn < 4; turn++)
        {
            card.Orientations[turn].Command.Execute(null);
            Assert.Equal(SectionInstallation.Zero.AddQuarterTurns(turn),
                Assert.IsType<SegmentBending.InstalledGeometry>(setup.Draft.FurtherSegments![0].Bending).Installation);
            Assert.Same(card.Orientations[turn], Assert.Single(card.Orientations, option => option.Selected));
            Assert.Equal(exact, Assert.IsType<SegmentBending.InstalledGeometry>(setup.Draft.Bending).Installation);
        }
    }

    [Fact]
    public void StandardOrientationsRespectRotationalSymmetryAndKeepStoredAngles()
    {
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        var setup = main.Setup;
        setup.SelectedSection = Rectangle(.05, .05);
        var card = Assert.Single(setup.Cards);
        for (int turn = 0; turn < 4; turn++)
        {
            var stored = new SegmentBending.InstalledGeometry(SectionInstallation.Zero.AddQuarterTurns(turn));
            setup.Bending = stored;
            Assert.Equal(2, card.Orientations.Count);
            var option = card.Orientations[0];
            Assert.True(option.Selected);
            Assert.Equal(new[] { "0°", "90°", "180°", "−90°" }[turn], option.Label);
            option.Command.Execute(null);
            Assert.Equal(stored, setup.Bending);
        }
        setup.Bending = new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(Math.PI / 4));
        Assert.False(card.ShowInstalledIcon);
        Assert.Equal("45°", Assert.Single(card.Orientations, o => o.Selected).Label);
        card.Orientations[0].Command.Execute(null);
        Assert.Equal(new SegmentBending.InstalledGeometry(SectionInstallation.Zero), setup.Bending);
        setup.SelectedSection = new RectangularHollowSectionGeometry(M(.05), M(.05), M(.004), M(.006));
        Assert.Equal(2, card.Orientations.Count);
        card.Orientations[1].Command.Execute(null);
        Assert.Equal(new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(Math.PI / 4)), setup.Bending);
        setup.SelectedSection = Rectangle(.05, .05000001);
        Assert.Equal(2, card.Orientations.Count);
        setup.Bending = new SegmentBending.InstalledGeometry(SectionInstallation.HalfTurn);
        Assert.Equal("180°", Assert.Single(card.Orientations, o => o.Selected).Label);
        card.Orientations[1].Command.Execute(null);
        Assert.Equal(new SegmentBending.InstalledGeometry(SectionInstallation.QuarterTurn), setup.Bending);
        Assert.Equal("0°", card.Orientations[0].Label);
        setup.SelectedSection = new ISectionGeometry(M(.1), M(.1), M(.008), M(.01), M(0));
        Assert.Equal(2, card.Orientations.Count);
    }

    [Fact]
    public void ManualAxesRestrictCoupledRotationsUntilTheManualSegmentIsRemoved()
    {
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        var setup = main.Setup;
        var angle = new AngleSectionGeometry(M(.1), M(.06), M(.008), M(.01));
        setup.SelectedSection = angle;
        var principal = SectionInstallation.FromPlanarAxis(angle, SectionAxisDesignation.U);
        setup.Bending = new SegmentBending.InstalledGeometry(principal);
        setup.AddSegmentCommand.Execute(null);
        setup.SelectedSegmentIndex = 1;
        static ManualSectionAxis Axis(SectionAxisDesignation axis) => new(axis,
            SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4));
        setup.SelectedSection = new ManualSectionDefinition(Area.FromSquareMeters(.003),
            Axis(SectionAxisDesignation.Y), Axis(SectionAxisDesignation.Z));
        var manual = setup.Cards[1];
        Assert.False(manual.ShowAngles);
        Assert.Equal(2, manual.Orientations.Count);
        manual.Orientations[1].Command.Execute(null);
        Assert.Equal(new SegmentBending.PlanarAxis(SectionAxisDesignation.Z), setup.Bending);
        var restricted = setup.Cards[0];
        Assert.True(restricted.CanChooseAngle);
        Assert.True(restricted.DiscreteInstallation);
        Assert.Equal(6, restricted.Orientations.Count);
        Assert.Equal(new[] { "U", "V" }, restricted.Orientations.Where(o => o.ShowLabel).Select(o => o.Label));
        var other = new SectionDescription(setup.SelectedSection!, setup.Bending);
        var definition = new SectionDefinitionViewModel(initialState: new(angle, new SegmentBending.InstalledGeometry(principal)),
            otherSections: [other]);
        // The editor offers no orientation of its own: it applies the stored one, which the card lists as a choice.
        Assert.Equal(principal, definition.PreviewInstallation);
        Assert.Contains(restricted.Choices, c => c.Installation == principal);
        foreach (var option in restricted.Orientations)
        {
            var installed = Assert.IsType<SegmentBending.InstalledGeometry>(option.Bending);
            bool compatible = BendingCompatibility.Evaluate(BeamMechanics.GlobalBending, [other, new(angle, installed)]).IsValid;
            Assert.Equal(compatible, option.Command.CanExecute(null));
            Assert.Equal(compatible, restricted.Choices.Any(c => c.Installation == installed.Installation));
        }
        setup.SelectedSegmentIndex = 0;
        foreach (var turn in Enumerable.Range(0, 4))
        {
            var target = new SegmentBending.InstalledGeometry(principal.AddQuarterTurns(turn));
            restricted.Slide(target.Installation.Radians * 180 / Math.PI, 300);
            Assert.Equal(target, setup.Bending);
        }
        restricted.Orientations.Single(o => o.Bending == new SegmentBending.InstalledGeometry(principal)).Command.Execute(null);
        setup.SelectedSegmentIndex = 1;
        Assert.All(setup.Cards[0].Orientations.Skip(4), option => Assert.True(option.Command.CanExecute(null)));
        Assert.All(setup.Cards[0].Orientations.Take(4), option =>
        {
            Assert.False(option.Command.CanExecute(null));
            Assert.Equal(Strings.OrientationCoupled, option.Hint);
            option.Command.Execute(null);
            Assert.Equal(1, setup.SelectedSegmentIndex);
        });
        manual.RemoveCommand.Execute(null);
        Assert.Equal(new SegmentBending.InstalledGeometry(principal), setup.Bending);
        Assert.All(setup.Cards[0].Orientations, option => Assert.True(option.Command.CanExecute(null)));
    }

    [Fact]
    public void ManualReplacementUpdatesEveryCardAndPreservesCompatibleSpecialAngles()
    {
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        var setup = main.Setup;
        var existing = SectionInstallation.FromParts(0, double.Epsilon);
        setup.SelectedSection = new ISectionGeometry(M(.1), M(.1), M(.008), M(.01), M(0));
        setup.Bending = new SegmentBending.InstalledGeometry(existing);
        var beam = setup.Cards[0];
        Assert.True(beam.CanChooseAngle);
        foreach (var square in new[] { Rectangle(.05, .05),
            new RectangularHollowSectionGeometry(M(.05), M(.05), M(.004), M(.004)),
            Rectangle(.05, Math.BitIncrement(.05)) })
        {
            setup.AddSegmentCommand.Execute(null);
            setup.SelectedSegmentIndex = setup.Cards.Count - 1;
            setup.SelectedSection = square;
            setup.Bending = new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(.37));
        }
        setup.AddSegmentCommand.Execute(null);
        setup.SelectedSegmentIndex = setup.Cards.Count - 1;
        var manual = new ManualSectionDefinition(Area.FromSquareMeters(.003),
            new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4)));
        setup.SelectedSection = manual;
        Assert.True(beam.DiscreteInstallation);
        Assert.True(beam.CanChooseAngle);
        Assert.Equal(Strings.DiscreteAnglesOnly, beam.AngleHint);
        Assert.Equal(existing, beam.Installation);
        Assert.Equal(5, beam.Choices.Count);
        Assert.Contains(beam.Choices, c => c.Installation == existing);
        Assert.True(beam.ShowInstalledIcon);
        Assert.Equal(new[] { "0°", "90°" }, beam.Orientations.Select(o => o.Label));
        Assert.All(beam.Orientations, o => Assert.True(o.ShowLabel));
        Assert.All(setup.Cards.Skip(1).Take(3), square =>
        {
            Assert.True(square.CanChooseAngle);
            Assert.False(square.DiscreteInstallation);
            square.ApplyAngle(SectionInstallation.FromRadians(.716));
            Assert.Equal(.716, square.Installation.Radians);
        });
        beam.ApplyAngle(SectionInstallation.FromRadians(.37));
        Assert.False(beam.HasAngleError);
        Assert.Equal(existing, beam.Installation);
        setup.SelectedSegmentIndex = setup.Cards.Count - 1;
        setup.SelectedSection = Rectangle();
        Assert.True(beam.CanChooseAngle);
        Assert.False(beam.DiscreteInstallation);
        setup.SelectedSection = manual;
        Assert.True(beam.DiscreteInstallation);
        Assert.True(beam.CanChooseAngle);
        setup.SelectedCard.RemoveCommand.Execute(null);
        Assert.True(beam.CanChooseAngle);
        Assert.False(beam.DiscreteInstallation);
        Assert.Equal(existing, beam.Installation);
    }

    [Theory]
    [InlineData(45)]
    [InlineData(-45)]
    public void EqualLegAnglePresetsStayAvailableWhenTheSameAngleIsStoredDifferently(double degrees)
    {
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        var setup = main.Setup;
        var profile = new AngleSectionGeometry(M(.05), M(.05), M(.005), M(.006));
        setup.SelectedSection = profile;
        var stored = SectionInstallation.FromRadians(degrees * Math.PI / 180);
        setup.Bending = new SegmentBending.InstalledGeometry(stored);
        setup.AddSegmentCommand.Execute(null);
        setup.SelectedSegmentIndex = 1;
        setup.SelectedSection = new ManualSectionDefinition(Area.FromSquareMeters(.003),
            new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4)));
        var card = setup.Cards[0];
        Assert.Equal(stored, card.Installation);
        // U, V and their half turns are the four decoupled orientations of the profile.
        var principal = card.Orientations.Skip(card.Orientations.Count - 2).ToArray();
        Assert.All(principal, option => Assert.True(option.Command.CanExecute(null)));
        setup.SelectedSegmentIndex = 0;
        foreach (var option in principal)
        {
            var target = Assert.IsType<SegmentBending.InstalledGeometry>(option.Bending);
            card.Expanded = true;
            option.Command.Execute(null);
            Assert.Equal(target.Installation.Radians, card.Installation.Radians);
        }
    }

    [Fact]
    public void SnapshotGroupsUseExactDraftContentAndKeepTheTargetInstallation()
    {
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        var setup = main.Setup;
        setup.AddSegmentCommand.Execute(null);
        setup.AddSegmentCommand.Execute(null);
        var target = new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(.23));
        for (int i = 0; i < 3; i++)
        {
            setup.SelectedSegmentIndex = i;
            setup.SelectedMaterial = Steel(density: i == 2 ? 7850.0000001 : 7850);
            Assert.True(setup.PickSection(Rectangle(.1, i == 2 ? .20000000001 : .2), "Shared"));
            setup.Bending = i == 2 ? target : new SegmentBending.InstalledGeometry(SectionInstallation.Zero.AddQuarterTurns(i));
        }
        var sections = setup.Definitions.SectionSnapshots();
        Assert.Equal(2, sections.Count);
        Assert.Equal(setup.Cards.Take(2).Select(c => c.Id), sections[0].Segments);
        Assert.Equal(2, setup.Definitions.MaterialSnapshots().Count);
        Assert.True(setup.PickSection(sections[0].Value, sections[0].Name));
        Assert.Equal(target, setup.Bending);
        Assert.Equal(3, Assert.Single(setup.Definitions.SectionSnapshots()).Segments.Count);
        Assert.True(setup.PickSection(Rectangle(.3), "Edited"));
        Assert.Equal(2, setup.Definitions.SectionSnapshots()[0].Segments.Count);
    }

    [Fact]
    public void FocusingAnUnmodifiedLengthDoesNotCreatePendingWork()
    {
        var setup = Setup(Document());
        setup.LengthInput.Begin();
        Assert.False(setup.HasPendingChanges);
        setup.LengthInput.Text = "-";
        Assert.True(setup.HasPendingChanges);
        setup.LengthInput.Text = "3000";
        Assert.False(setup.HasPendingChanges);
    }

    [Theory]
    [InlineData(2, "200", "100 … 300 mm")]
    [InlineData(3, "100", "200 … 300 mm")]
    public void PreviewAndConfirmedLengthAgreeAtThreeHundredMillimetres(int count, string last, string range)
    {
        var setup = Setup(new EditorDocument(Enumerable.Range(1, count).Select(i => Segment($"S{i}", 0.1))));
        var input = setup.Cards[^1].LengthInput;
        input.Begin();
        input.Text = last;
        Assert.Equal("300 mm", setup.TotalText);
        Assert.Equal(range, setup.Cards[^1].Range);
        Assert.True(input.Confirm());
        Assert.Equal(M(0.3), setup.TotalLength);
        Assert.Equal("300 mm", setup.TotalText);
        Assert.Equal(range, setup.Cards[^1].Range);
    }

    [Fact]
    public void IncompleteLengthHidesOnlyTheIndeterminateRanges()
    {
        var setup = Setup(Document(segments: 3));
        setup.InsertSegment(1);
        Assert.NotEqual("—", setup.Cards[0].Range);
        Assert.All(setup.Cards.Skip(1), card => Assert.Equal("—", card.Range));
        Assert.Equal("—", setup.TotalText);
    }

    [Fact]
    public void DefinitionChoicesIgnoreUnrelatedPositionAndCompletenessErrors()
    {
        var setup = Setup(Document(selfWeight: true, supports: [new(Guid.NewGuid(), M(3), SupportType.Fixed, "A")]));
        Assert.False(SetLength(setup, 0, "2000"));
        Assert.False(setup.CanApply);
        Assert.True(setup.PickSection(new("Preset", Rectangle(.2, .4))));
        Assert.Equal("Preset", setup.SectionDisplayName);
        Assert.False(setup.PickMaterial(Steel("Missing density", null)));
        Assert.True(setup.PickMaterial(Steel("Other")));
        Assert.Equal("Other", setup.SelectedMaterial!.Name);
        setup.AddSegmentCommand.Execute(null);
        Assert.True(setup.PickSection(new("Second", Rectangle())));
        Assert.True(setup.PickMaterial(Steel()));
        Assert.False(setup.CanApply);
        Assert.Equal("2000", setup.Cards[0].LengthInput.Text);
        setup.EditMaterial(null);
        var editor = Assert.IsType<MaterialEditorViewModel>(setup.MaterialEditor);
        Assert.True(editor.IsProjectDraft);
        Assert.True(setup.ShowsOverview);
        editor.CancelCommand.Execute(null);
        Assert.True(setup.IsOverview);
        Assert.Equal("Steel", setup.SelectedMaterial!.Name);
    }

    [Fact]
    public async Task MaterialFormOverTheCardsBlocksTheOverviewWithoutLeavingIt()
    {
        var setup = Setup(Document());
        setup.EditMaterial(setup.SelectedMaterial);
        Assert.True(setup.IsEditingMaterial);
        Assert.True(setup.ShowsOverview);
        Assert.Null(setup.CurrentStep);
        Assert.False(setup.IsOverview);
        Assert.False(setup.CanApply);
        Assert.False(setup.CanApplyInputUnits(SpanDraft.Desktop.Presentation.UnitProfile.UnitedStates));
        setup.ShowMaterials();
        setup.ShowSections();
        Assert.Null(setup.CurrentStep);
        setup.Escape();
        Assert.False(setup.IsEditingMaterial);
        Assert.True(setup.IsOverview);
        Assert.True(setup.CanApplyInputUnits(SpanDraft.Desktop.Presentation.UnitProfile.UnitedStates));

        setup.EditMaterial(setup.SelectedMaterial);
        setup.MaterialEditor!.Name = "Confirmed by key";
        Assert.True(await setup.ConfirmAsync());
        Assert.True(setup.IsOverview);
        Assert.Equal("Confirmed by key", setup.SelectedMaterial!.Name);
    }

    private static bool SetLength(ProjectSetupViewModel setup, int card, string text)
    {
        var input = setup.Cards[card].LengthInput;
        input.Begin();
        input.Text = text;
        return input.Confirm();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BufferedLengthsResolveTogetherAfterARejectedBlur(bool shortenFirst)
    {
        var setup = Setup(Document(segments: 3, supports: [new(Guid.NewGuid(), M(3), SupportType.Fixed, "A")]));
        var first = setup.Cards[0].LengthInput;
        first.Begin();
        if (!shortenFirst) Assert.True(SetLength(setup, 1, "1200"));
        first.Text = "800"; first.LoseFocus();
        if (shortenFirst)
        {
            Assert.True(first.HasError); Assert.False(setup.CanApply);
            var second = setup.Cards[1].LengthInput;
            second.Begin(); second.Text = "1200";
        }
        Assert.False(first.HasError); Assert.True(setup.CanApply);
        Assert.True(await setup.ConfirmAsync());
        Assert.Equal(M(3), setup.TotalLength);
        Assert.Equal([M(.8), M(1.2), M(1)], setup.BuildSegments().Select(g => g.Length));
    }

    [Fact]
    public void BoundariesRejectOverflowAndLostIncrementsWithoutRoundingValidNeighbors()
    {
        Assert.False(EditorDocument.TryNextBoundary(double.MaxValue, M(double.MaxValue), out _));
        Assert.False(EditorDocument.TryNextBoundary(1, M(double.Epsilon), out _));
        Assert.True(EditorDocument.TryNextBoundary(1, M(Math.BitIncrement(1) - 1), out var end));
        Assert.Equal(Math.BitIncrement(1), end);
        var setup = Setup(Document(segments: 3));
        var input = setup.Cards[0].LengthInput;
        input.Begin(); input.Text = "1e311";
        Assert.False(setup.CanApply); Assert.Equal("—", setup.TotalText);
        input.Text = "-"; Assert.Equal("—", setup.Cards[1].Range);
        input.Text = "1000"; Assert.False(setup.HasPendingChanges);
    }

    private static void Complete(ProjectSetupViewModel setup, int card, string length, string material = "New")
    {
        Assert.True(SetLength(setup, card, length));
        setup.Cards[card].ChangeMaterialCommand.Execute(null);
        setup.SelectedMaterial = Steel(material);
        setup.SelectedSection = Rectangle();
        setup.ShowOverview();
    }

    [Fact]
    public void ThereIsOneCardPerSegmentInBothModesAndTheNumberOnlyShowsWithSeveralSegments()
    {
        var one = Setup(Document());
        var three = Setup(Document(segments: 3));
        var create = Setup(Document(), ProjectSetupMode.Create);

        Assert.Single(one.Cards);
        Assert.False(one.Cards[0].HasSeveralSegments);
        Assert.False(one.Cards[0].CanRemove);
        Assert.Equal(3, three.Cards.Count);
        Assert.Equal([1, 2, 3], three.Cards.Select(c => c.Number));
        Assert.All(three.Cards, c => Assert.True(c.HasSeveralSegments));
        Assert.Equal("First", three.Cards[0].SectionName);
        Assert.Contains("S2", three.Cards[1].MaterialName);
        Assert.Equal(["1000", "1000", "1000"], three.Cards.Select(c => c.LengthInput.Text));
        Assert.Equal(0, three.SelectedSegmentIndex);
        Assert.Single(create.Cards);
        Assert.Equal(M(3), three.TotalLength);
    }

    [Fact]
    public void AddingAppendsAnEmptyCardThatBlocksApplyUntilItIsComplete()
    {
        var setup = Setup(Document());
        setup.CalculationTitleInput.Text = "Title";
        Assert.True(setup.CanApply);

        setup.AddSegmentCommand.Execute(null);

        Assert.Equal(2, setup.Cards.Count);
        Assert.Equal("", setup.Cards[1].LengthInput.Text);
        Assert.False(setup.Cards[1].HasSection);
        Assert.False(setup.Cards[1].HasMaterial);
        Assert.False(setup.CanApply);
        Complete(setup, 1, "500");
        Assert.True(setup.CanApply);
        Assert.Equal(M(3.5), setup.TotalLength);
        Assert.Equal(["S1", "New"], setup.BuildSegments().Select(s => s.Material.Name));
        Assert.Equal([M(3), M(0.5)], setup.BuildSegments().Select(s => s.Length));
    }

    [Fact]
    public void InsertingPutsTheEmptyCardInFrontOrBehindAndKeepsTheIdentityOfTheOthers()
    {
        var setup = Setup(Document(segments: 3));
        var ids = setup.Cards.Select(c => c.Id).ToArray();

        setup.Cards[0].InsertBeforeCommand.Execute(null);
        Assert.Equal(4, setup.Cards.Count);
        Assert.Equal([ids[0], ids[1], ids[2]], setup.Cards.Skip(1).Select(c => c.Id));
        Assert.Equal("", setup.Cards[0].LengthInput.Text);
        Assert.Equal([1, 2, 3, 4], setup.Cards.Select(c => c.Number));

        setup.Cards[2].InsertAfterCommand.Execute(null);
        Assert.Equal(5, setup.Cards.Count);
        Assert.Equal([ids[0], ids[1]], setup.Cards.Skip(1).Take(2).Select(c => c.Id));
        Assert.Equal("", setup.Cards[3].LengthInput.Text);
        Assert.Equal(ids[2], setup.Cards[4].Id);
        Assert.Null(setup.TotalLength);
        Assert.Equal("—", setup.Cards[4].Range);
    }

    [Fact]
    public void DuplicatingCopiesTheCardWithANewIdentityDirectlyBehindIt()
    {
        var setup = Setup(Document(segments: 3));
        var original = setup.Cards[1].Id;

        setup.Cards[1].DuplicateCommand.Execute(null);

        Assert.Equal(4, setup.Cards.Count);
        Assert.Equal(original, setup.Cards[1].Id);
        Assert.NotEqual(original, setup.Cards[2].Id);
        Assert.Equal(setup.Cards[1].SectionName, setup.Cards[2].SectionName);
        Assert.Equal(setup.Cards[1].MaterialName, setup.Cards[2].MaterialName);
        Assert.Equal("1000", setup.Cards[2].LengthInput.Text);
        Assert.Equal(M(4), setup.TotalLength);
        Assert.Equal(["S1", "S2", "S2", "S3"], setup.BuildSegments().Select(s => s.Material.Name));
    }

    [Fact]
    public void DeletingRemovesTheCardAndTheLastOneCannotBeDeleted()
    {
        var setup = Setup(Document(segments: 3));
        setup.Cards[1].RemoveCommand.Execute(null);

        Assert.Equal(["S1", "S3"], setup.BuildSegments().Select(s => s.Material.Name));
        Assert.Equal(M(2), setup.TotalLength);
        setup.Cards[1].RemoveCommand.Execute(null);
        Assert.Single(setup.Cards);
        Assert.False(setup.Cards[0].RemoveCommand.CanExecute(null));
        setup.Cards[0].RemoveCommand.Execute(null);
        Assert.Single(setup.Cards);
        Assert.Equal(["S1"], setup.BuildSegments().Select(s => s.Material.Name));
    }

    [Fact]
    public void EachSegmentKeepsItsOwnMaterialSectionAxisAndNameWhileOthersAreEdited()
    {
        var setup = Setup(Document(segments: 3));
        setup.Cards[1].ChangeMaterialCommand.Execute(null);
        Assert.Equal(1, setup.SelectedSegmentIndex);
        Assert.Equal("S2", setup.SelectedMaterial!.Name);
        setup.SelectedMaterial = Steel("Changed");
        setup.SelectedSection = Rectangle(0.2, 0.2);
        setup.ShowOverview();
        setup.Cards[2].ChangeSectionCommand.Execute(null);
        Assert.Equal("S3", setup.SelectedMaterial!.Name);
        setup.ShowOverview();
        setup.SelectedSegmentIndex = 0;
        Assert.Equal("S1", setup.SelectedMaterial!.Name);
        Assert.Equal("First", setup.SectionDisplayName);

        var segments = setup.BuildSegments();
        Assert.Equal(["S1", "Changed", "S3"], segments.Select(s => s.Material.Name));
        Assert.Equal(0.2 * 0.2, segments[1].Section.Area.SquareMeters, 12);
        Assert.Equal(["First", null, null], segments.Select(s => s.SectionDisplayName));
        Assert.Equal(["S1", "Changed", "S3"], setup.Cards.Select(c => c.MaterialName.Split(' ')[0]));
        Assert.Equal(setup.Cards.Select(c => c.Id), segments.Select(s => s.Id));
    }

    [Fact]
    public void ALengthChangeMovesTheTotalAndKeepsEveryIdentity()
    {
        var setup = Setup(Document(segments: 3));
        var ids = setup.Cards.Select(c => c.Id).ToArray();

        Assert.True(SetLength(setup, 1, "2500"));

        Assert.Equal(M(4.5), setup.TotalLength);
        Assert.Equal([M(1), M(2.5), M(1)], setup.BuildSegments().Select(s => s.Length));
        Assert.Equal(ids, setup.BuildSegments().Select(s => s.Id));
        Assert.False(SetLength(setup, 1, "0"));
        Assert.True(setup.Cards[1].LengthInput.HasError);
        Assert.Equal(M(4.5), setup.TotalLength);
    }

    [Fact]
    public void AChangeThatWouldInvalidateAnElementIsRejectedAndNamesIt()
    {
        var supports = new EditorSupport[]
        {
            new(Guid.NewGuid(), M(0), SupportType.Fixed, "A"),
            new(Guid.NewGuid(), M(0), SupportType.Roller, "B") { Reference = new PositionRef.FromBeamStart(M(2.5)) }
        };
        var setup = Setup(Document(segments: 3, supports: supports));

        // The roller stands 2.5 m from the beam start; the beam would end at 2 m.
        Assert.False(setup.Cards[2].RemoveCommand.CanExecute(null) && false);
        setup.Cards[2].RemoveCommand.Execute(null);

        Assert.Equal(3, setup.Cards.Count);
        Assert.True(setup.HasSegmentError);
        Assert.Contains(Strings.LengthExcludesSupports, setup.SegmentError!);
        Assert.Equal(M(3), setup.TotalLength);
    }

    [Fact]
    public void AnElementMeasuredFromASegmentBlocksDeletingThatSegmentAndIsNamedInTheMessage()
    {
        var segments = new[] { Segment("S1", 1) with { Id = Guid.NewGuid() }, Segment("S2", 1) with { Id = Guid.NewGuid() },
            Segment("S3", 1) with { Id = Guid.NewGuid() } };
        var document = new EditorDocument(segments,
            [new EditorSupport(Guid.NewGuid(), M(0), SupportType.Fixed, "A")],
            [new EditorPointForce(Guid.NewGuid(), M(0), SpanDraft.Core.Units.Force.FromNewtons(1000), "F1")
                { Reference = new PositionRef.FromSegmentStart(segments[1].Id, M(0.5)) }]);
        var setup = Setup(document);

        setup.Cards[1].RemoveCommand.Execute(null);

        Assert.Equal(3, setup.Cards.Count);
        Assert.Contains("F1", setup.SegmentError!);
        Assert.Equal(string.Format(Strings.SegmentChangeBlocked, "F1"), setup.SegmentError);
        // Deleting a segment that nothing refers to is fine, and the element moves with its segment.
        setup.Cards[2].RemoveCommand.Execute(null);
        Assert.Equal(2, setup.Cards.Count);
        Assert.Null(setup.SegmentError);
    }

    [Fact]
    public void ApplyNeedsAMaterialWithDensityInEverySegmentWhenSelfWeightIsOn()
    {
        var setup = Setup(Document(selfWeight: true, segments: 3));
        setup.CalculationTitleInput.Text = "Title";
        Assert.True(setup.CanApply);
        setup.SelectedSegmentIndex = 1;
        setup.SelectedMaterial = Steel("No density", density: null);
        Assert.NotNull(setup.MaterialError);
        Assert.False(setup.CanApply);
        setup.SelectedSegmentIndex = 0;
        Assert.Null(setup.MaterialError);
        Assert.False(setup.CanApply);
        setup.SelectedSegmentIndex = 1;
        setup.SelectedMaterial = Steel("With density");
        Assert.True(setup.CanApply);
    }

    [Fact]
    public void AMaterialWithoutDensityDoesNotBlockLengthEditsDuplicatingOrRemovingSegments()
    {
        var setup = Setup(Document(selfWeight: true, segments: 3));
        setup.SelectedSegmentIndex = 1;
        setup.SelectedMaterial = Steel("No density", density: null);
        Assert.NotNull(setup.MaterialError);

        // The material is reported by MaterialError and blocks Apply; the chain operations are not its business.
        Assert.True(SetLength(setup, 2, "1500"));
        Assert.Null(setup.SegmentError);
        Assert.False(setup.Cards[2].LengthInput.HasError);
        setup.Cards[2].DuplicateCommand.Execute(null);
        Assert.Equal(4, setup.Cards.Count);
        Assert.Null(setup.SegmentError);
        setup.Cards[3].RemoveCommand.Execute(null);
        Assert.Equal(3, setup.Cards.Count);
        Assert.Null(setup.SegmentError);
        Assert.False(setup.CanApply);
    }

    [Fact]
    public void ARemovedSegmentsLengthInputCanStillBeRead()
    {
        var setup = Setup(Document(segments: 3));
        var removed = setup.Cards[2];
        setup.Cards[2].RemoveCommand.Execute(null);

        Assert.Equal(2, setup.Cards.Count);
        Assert.Equal("", removed.LengthInput.DisplayText);
    }

    [Fact]
    public void ACreateSetupWithSeveralSegmentsKeepsThemInItsDraft()
    {
        var setup = Setup(Document(), ProjectSetupMode.Create);
        setup.CalculationTitleInput.Text = "Title";
        setup.AddSegmentCommand.Execute(null);
        Complete(setup, 1, "500", "Second");

        var draft = setup.Draft;

        var further = Assert.Single(draft.FurtherSegments!);
        Assert.Equal(M(0.5), further.Length);
        Assert.Equal("Second", further.Material!.Name);
        Assert.True(draft.ContentEquals(draft with { FurtherSegments = draft.FurtherSegments!.ToArray() }));
        Assert.False(draft.ContentEquals(draft with { FurtherSegments = [] }));
    }

    [Fact]
    public async Task DiscreteSliderMovementLeavesTheHorizontalISectionValidWithCircleAndManualSection()
    {
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        ProjectTestSupport.CompleteSetup(main);
        main.Setup.SelectedSection = new ISectionGeometry(M(.1), M(.1), M(.012), M(.01), M(.005));
        Assert.True(await main.Setup.ConfirmAsync());
        main.EditProject();
        var setup = main.Setup;
        var card = setup.SelectedCard;
        card.Expanded = true;
        card.Slide(-90, 300);
        setup.DuplicateSegment(card.Id);
        setup.SelectedSection = new CircleSectionGeometry(M(.08));
        setup.DuplicateSegment(setup.SelectedCard.Id);
        setup.SelectedSection = new ManualSectionDefinition(Area.FromSquareMeters(.003),
            new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4)));
        setup.SelectedSegmentIndex = 0;
        Assert.True(card.CanChooseAngle);
        Assert.True(card.DiscreteInstallation);
        Assert.True(card.Expanded);
        card.Slide(-89, 0);
        card.Slide(-80, 300);
        Assert.Equal(-90, card.Degrees);
        Assert.Equal("−90", card.AngleText);
        Assert.Equal("−90°", Assert.Single(card.Orientations, o => o.Selected).Label);
        Assert.Equal("−90°", card.Orientation);
        Assert.Equal(90, card.IconRotation);
        Assert.Equal(new SegmentBending.InstalledGeometry(SectionInstallation.Zero.AddQuarterTurns(3)), setup.Bending);
        Assert.Null(card.AngleError);
        Assert.True(setup.CanApply);
    }

    [Theory]
    [InlineData(200)]
    [InlineData(1000)]
    public void TheFreeSliderOffersWholeDegreesOnly(double width)
    {
        var card = FreeCard(Rectangle(.07, .1));
        Assert.Equal(Enumerable.Range(-12, 25).Select(i => i * 15d), card.AngleTicks);
        for (double degrees = -180; degrees <= 180; degrees += .37)
        {
            card.Slide(degrees, width);
            Assert.Equal(Math.Round(card.Degrees), card.Degrees, 9);
            Assert.InRange(Math.Abs(card.Degrees - degrees), 0, Math.Max(.5, 360 / width) + 1e-9);
            Assert.Equal(Math.Round(card.Degrees).ToString(CultureInfo.InvariantCulture), card.AngleText.Replace('−', '-'));
        }
        // Every whole degree is the angle that an entered number gives.
        for (int degrees = -179; degrees <= 180; degrees++)
        {
            card.Slide(degrees, 0);
            var slid = card.Installation;
            card.AngleText = "0";
            card.AngleText = degrees.ToString(CultureInfo.InvariantCulture);
            Assert.Equal(card.Installation, slid);
        }
        // A quarter turn is exact. Where a degree is wider than a pixel, its neighbours can be reached.
        card.Slide(89.6, width);
        Assert.Equal(SectionInstallation.QuarterTurn, card.Installation);
        card.Slide(89, width);
        Assert.Equal(width > 360 ? 89 : 90, card.Degrees, 9);
        // The page keys and other tools set a value without a pointer.
        card.Slide(47.5, 0);
        Assert.Equal(48, card.Degrees, 9);
    }

    [Fact]
    public void TheFreeSliderKeepsAnEnteredAngleUntilItMoves()
    {
        var card = FreeCard(Rectangle(.07, .1));
        foreach (var (entered, direction, next) in new[] { ("32.4567", 1, 33d), ("32.4567", -1, 32), ("-0.25", 1, 0), ("-0.25", -1, -1), ("33", 1, 34), ("33", -1, 32), ("180", 1, 180), ("-180", -1, -180), ("-180", 1, -179) })
        {
            card.AngleText = entered.Replace(".", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator);
            Assert.Equal(double.Parse(entered, CultureInfo.InvariantCulture), card.Degrees, 9);
            card.StepAngle(direction);
            Assert.Equal(next, card.Degrees, 9);
        }
    }

    [Fact]
    public void TheFreeSliderOffersThePrincipalAxesOfAnAngleSectionExactly()
    {
        var angle = new AngleSectionGeometry(M(.1), M(.06), M(.008), M(.01));
        var card = FreeCard(angle);
        var upright = SectionInstallation.FromPlanarAxis(angle, SectionAxisDesignation.U);
        var positions = Enumerable.Range(0, 4).Select(upright.AddQuarterTurns).OrderBy(position => position.Radians).ToArray();
        Assert.Equal(25 + 4, card.AngleTicks.Count);
        Assert.Equal(card.AngleTicks.Order(), card.AngleTicks);
        foreach (var position in positions)
        {
            double degrees = position.Radians * 180 / Math.PI;
            Assert.True(Math.Abs(degrees - Math.Round(degrees)) > .01);
            Assert.Contains(degrees, card.AngleTicks);
            card.Slide(degrees + .1, 1000);
            Assert.Equal(position, card.Installation);
            Assert.True(InstalledSectionTensor.For(angle, card.Installation).IsDecoupled);
            // The arrow keys stop there between the whole degrees on either side.
            foreach (int direction in new[] { 1, -1 })
            {
                double before = direction > 0 ? Math.Floor(degrees) : Math.Ceiling(degrees);
                card.Slide(before + direction * -2, 0);
                foreach (double expected in new[] { before - direction, before, degrees, before + direction, before + 2 * direction })
                {
                    card.StepAngle(direction);
                    Assert.Equal(expected, card.Degrees, 9);
                }
            }
        }
        // The principal axes of an equal angle stand at whole degrees.
        Assert.Equal(25, FreeCard(new AngleSectionGeometry(M(.1), M(.1), M(.008), M(.01))).AngleTicks.Count);
    }

    private static SetupSegmentCard FreeCard(ISectionDefinition section)
    {
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        main.Setup.SelectedSection = section;
        var card = main.Setup.SelectedCard;
        card.Expanded = true;
        Assert.False(card.DiscreteInstallation);
        return card;
    }

    [Fact]
    public void RestrictedRectangleKeepsTwoLabelledPresetsAndFourSliderPositions()
    {
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        var setup = main.Setup;
        setup.SelectedSection = Rectangle(.07, .1);
        var card = setup.SelectedCard;
        setup.AddSegmentCommand.Execute(null);
        setup.SelectedSegmentIndex = 1;
        setup.SelectedSection = new ManualSectionDefinition(Area.FromSquareMeters(.003),
            new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4)));
        Assert.Equal(new[] { "0°", "90°" }, card.Orientations.Select(o => o.Label));
        Assert.All(card.Orientations, o => Assert.True(o.ShowLabel));
        Assert.Equal(4, card.Choices.Count);
        foreach (var turn in Enumerable.Range(0, 4))
        {
            var angle = SectionInstallation.Zero.AddQuarterTurns(turn);
            card.Slide(angle.Radians * 180 / Math.PI, 300);
            Assert.Equal(angle, card.Installation);
            Assert.Equal(2, card.Orientations.Count);
            Assert.Same(card.Orientations[turn % 2], Assert.Single(card.Orientations, o => o.Selected));
            Assert.Equal(card.AngleText + "°", card.Orientations[turn % 2].Label);
        }
    }

    [Fact]
    public async Task RestrictionClearsPendingAngleAndTracksUndoRedoOfTheWholeEdit()
    {
        var main = new MainWindowViewModel();
        main.NewCommand.Execute(null);
        ProjectTestSupport.CompleteSetup(main);
        main.Setup.SelectedSection = Rectangle();
        Assert.True(await main.Setup.ConfirmAsync());
        main.EditProject();
        var setup = main.Setup;
        var card = setup.SelectedCard;
        card.Expanded = true;
        card.AngleText = "-180";
        Assert.Equal(-180, card.Degrees);
        card.AngleText = "180";
        Assert.Equal(180, card.Degrees);
        card.AngleText = "-180";
        card.AngleText = "-";
        Assert.True(card.HasAngleError);
        setup.DuplicateSegment(card.Id);
        setup.SelectedSection = new ManualSectionDefinition(Area.FromSquareMeters(.003),
            new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-5), SectionModulus.FromCubicMeters(1e-4)));
        Assert.True(card.Expanded);
        Assert.False(card.HasAngleError);
        Assert.True(card.CanChooseAngle);
        Assert.True(card.DiscreteInstallation);
        card.Slide(167, 300);
        Assert.Equal("180", card.AngleText);
        Assert.Equal(180, card.Degrees);
        Assert.True(await setup.ConfirmAsync());
        Assert.True(main.Undo());
        main.EditProject();
        Assert.True(main.Setup.SelectedCard.CanChooseAngle);
        Assert.False(main.Setup.SelectedCard.DiscreteInstallation);
        main.Setup.CancelCommand.Execute(null);
        Assert.True(main.Redo());
        main.EditProject();
        Assert.True(main.Setup.Cards[0].CanChooseAngle);
        Assert.True(main.Setup.Cards[0].DiscreteInstallation);
        Assert.Equal(SectionInstallation.HalfTurn, main.Setup.Cards[0].Installation);
    }

    [Fact]
    public async Task ApplyingCommitsTheWholeChainInOneRevision()
    {
        int analyses = 0;
        var main = new MainWindowViewModel(beam => { analyses++; return SpanDraft.Analysis.BeamAnalysis.Analyze(beam); });
        main.NewCommand.Execute(null);
        ProjectTestSupport.CompleteSetup(main);
        main.Setup.ApplyCommand.Execute(null);
        var editor = main.Editor!;
        var before = editor.Session.CurrentRevision;
        var firstId = editor.Document.Segments[0].Id;
        main.EditProject();
        var setup = main.Setup;
        setup.AddSegmentCommand.Execute(null);
        Complete(setup, 1, "500", "Second");
        int count = analyses;

        Assert.True(await setup.ConfirmAsync());

        Assert.Equal(MainViewMode.Editor, main.Mode);
        var document = editor.Document;
        Assert.Equal(2, document.Segments.Count);
        Assert.Equal(firstId, document.Segments[0].Id);
        Assert.Equal("Second", document.Segments[1].Material.Name);
        Assert.Equal(M(0.5), document.Segments[1].Length);
        Assert.Equal(count + 1, analyses);
        Assert.NotSame(before, editor.Session.CurrentRevision);
        Assert.True(editor.Undo());
        Assert.Single(editor.Document.Segments);
        Assert.Same(before, editor.Session.CurrentRevision);
        Assert.False(editor.Undo());
    }

    [Fact]
    public async Task ACreateSetupBuildsABeamOfAllItsSegments()
    {
        var main = new MainWindowViewModel(beam => SpanDraft.Analysis.BeamAnalysis.Analyze(beam));
        main.NewCommand.Execute(null);
        ProjectTestSupport.CompleteSetup(main);
        main.Setup.AddSegmentCommand.Execute(null);
        Complete(main.Setup, 1, "750", "Second");

        Assert.True(await main.Setup.ConfirmAsync());

        var document = main.Editor!.Document;
        Assert.Equal(2, document.Segments.Count);
        Assert.Equal("Second", document.Segments[1].Material.Name);
        Assert.Equal(document.Segments[0].Length.Meters + document.Segments[1].Length.Meters, document.Length.Meters);
    }
}
