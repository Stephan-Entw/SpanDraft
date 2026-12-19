using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;

/// <summary>
/// The scenes of the manual's pictures (docs/HELP_CONCEPT.de.md, section 6). Sketches and dialogs use a mini project
/// with L = 300 mm and only the element of the page, its elements centred or evenly spread unless they technically
/// belong at an end; program windows use the bundled examples. Names follow the picture type and the page.
/// </summary>
internal static class HelpScenes
{
    // The editor size of sketches and dialogs (the accepted pattern): the sketch fills the editor column.
    private const int EditorWidth = 820, EditorHeight = 700;
    // Program windows: the default window width, tall enough for all three diagrams; one size for every window picture.
    private const int WindowWidth = 1300, WindowHeight = 940;
    // Result details show all three diagrams at once without a scrollbar or a diagram touching the window edge.
    private const int ResultHeight = 1060;

    public static IReadOnlyList<HelpScene> All { get; } =
    [
        // ---- Programmoberfläche
        new("skizze-setzen", EditorWidth, EditorHeight, async stage =>
        {
            await stage.Open(Project(Mini(supports: [Support(0, SupportType.Pinned), Support(0.3, SupportType.Roller)])), "Setzen.spandraft");
            stage.Editor.ForceToolCommand.Execute(null);
            stage.Editor.HoverLoadPlacement(Length.FromMillimeters(150));
        }, SketchCrop),
        Sketch("skizze-schematisch", Mini(supports: [Support(0, SupportType.Pinned), Support(0.3, SupportType.Roller)], loads: [Force(0.004)])),
        // ---- Projekt
        new("neues-projekt", WindowWidth, WindowHeight, stage =>
        {
            stage.Main.NewCommand.Execute(null);
            return Task.CompletedTask;
        }, new WindowCrop(), SetupAnchors),
        new("abschnitte", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Example("abgesetzte-welle"), "Abgesetzte Welle.spandraft");
            stage.Editor.ChangeProjectCommand.Execute(null);
        }, new WindowCrop(),
            [
                ("laenge", s => s.At(s.Find<Control>("SetupLengthInput"), 0.5, 1)),
                ("querschnitt", s => s.At(s.Find<Control>("SectionCardButton"), 0.3, 1)),
                ("werkstoff", s => s.At(s.Find<Control>("MaterialCardButton"), 0.21, 1)),
                ("hinzufuegen", s => s.At(s.Find<Control>("BeamGroup"), 0.95, 0)),
            ]),
        new("kopf-projekteigenschaften", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Example("abgesetzte-welle"), "Abgesetzte Welle.spandraft");
            stage.Main.InformationCommand.Execute(null);
            stage.Pump();
        }, new ControlCrop(stage => stage.Find<Border>("Frame"))),
        new("wiederherstellung", WindowWidth, WindowHeight, stage =>
        {
            stage.Main.ShowRecoveryCommand.Execute(null);
            return Task.CompletedTask;
        }, new AreaCrop(stage =>
        {
            var list = stage.BoundsOf(stage.Find<Control>("RecoveryList"));
            return new Rect(0, 0, list.Right + 24, list.Bottom + 40);
        }))
        {
            EarlierSession = UnsavedChange
        },
        new("hinweis-wiederherstellung", WindowWidth, WindowHeight, _ => Task.CompletedTask,
            new ControlCrop(stage => stage.Find<Control>("RecoveryNotice")))
        {
            EarlierSession = UnsavedChange
        },
        // The selection pages are as tall as their content needs; the width is that of every window picture.
        new("werkstoff", WindowWidth, 700, stage => OpenSetupStep(stage, card => card.ChangeMaterialCommand), new WindowCrop(),
            [
                // Points on the edges of the areas, so no leader line runs through text or a control.
                ("filter", s => s.At(s.Find<Control>("MaterialSources"), 0.83, 1)),
                ("suche", s => s.At(s.Find<Control>("MaterialSearchInput"), 0.23, 0)),
                ("neu", s => s.At(s.Find<Control>("NewMaterialButton"), 0.08, 0)),
                ("liste", s => s.At(s.Find<Control>("MaterialEntries"), 0.5, 0.8)),
                ("eigenschaften", s => s.At(s.Find<Control>("MaterialDetails"), 0.58, 1)),
                ("uebernehmen", s => s.At(s.Find<Control>("UseMaterialButton"), 0.42, 0)),
            ]),
        new("werkstoffeditor", WindowWidth, 700, async stage =>
        {
            await OpenSetupStep(stage, card => card.ChangeMaterialCommand);
            ((MaterialSelectionViewModel)stage.Main.Setup!.CurrentStep!).NewCommand.Execute(null);
            stage.Pump();
        }, new ControlCrop(stage => stage.Find<Border>("Frame"))),
        new("querschnittsbibliothek", 1000, 760, stage =>
        {
            stage.Main.ProfilesCommand.Execute(null);
            return Task.CompletedTask;
        }, new AreaCrop(stage =>
        {
            var list = stage.BoundsOf(stage.Find<Border>("ListCard"));
            return new Rect(list.X, list.Y, list.Width, 238);
        }))
        {
            Sections = new([new("Rahmenholm", new RectangleSectionGeometry(Length.FromMeters(.04), Length.FromMeters(.08)),
                "Rahmenbau", isFavorite: true)], [new("Rahmenbau")])
        },
        new("querschnitt", WindowWidth, 760, stage => OpenSetupStep(stage, card => card.ChangeSectionCommand), new WindowCrop(),
            [
                ("name", s => s.At(s.Find<Control>("DetailHeader"), 0.88, 0)),
                ("eingaben", s => s.At(s.Find<Control>("ShapeSelector"), 0.66, 1)),
                ("ansicht", s => s.At(s.Find<Control>("DrawingCanvas"), 0.5, 0)),
                ("werte", s => s.At(s.Find<Control>("DetailBody"), 0.25, 1)),
            ]),
        new("querschnitt-formen", WindowWidth, 760, async stage =>
        {
            await OpenSetupStep(stage, card => card.ChangeSectionCommand);
            stage.Main.Setup!.Definition!.ChangeFormCommand.Execute(null);
        }, WindowDownTo("ShapeSelector")),
        new("einbaulage-auswahl", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Example("kragarm"), "Kragarm.spandraft");
            stage.Editor.ChangeProjectCommand.Execute(null);
            stage.Pump();
        }, new AreaCrop(stage =>
        {
            var row = stage.BoundsOf(stage.Find<Control>("OrientationRow"));
            var last = stage.BoundsOf(stage.Find<Button>("OtherAngleButton"));
            return new Rect(row.X - 12, row.Y - 10, last.Right - row.X + 24, row.Height + 20);
        })),
        new("einbaulage-winkel", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Example("kragarm"), "Kragarm.spandraft");
            stage.Editor.ChangeProjectCommand.Execute(null);
            stage.Pump();
            stage.Find<Button>("OtherAngleButton").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            stage.Pump();
            // A free intermediate value: the draft preview and the installed-angle swatch both turn to 30°.
            stage.Main.Setup!.Cards[0].AngleText = "30";
            stage.Pump();
        }, ControlsCrop(8, "OrientationRow", "AnglePanel")),
        // Three equal segments, evenly spread.
        Sketch("skizze-abschnitte", Mini(segments: [100, 100, 100])),
        Sketch("skizze-positionsbezug-vorher", PositionExample(false)),
        Sketch("skizze-positionsbezug-nachher", PositionExample(true)),
        // ---- Lager und Gelenke
        Dialog("dialog-lager", Mini(supports: [Support(0.3, SupportType.Roller)]), EditSupport, "SupportEditor"),
        Sketch("skizze-einspannung", Mini(supports: [Support(0, SupportType.Fixed)])),
        Sketch("skizze-festlager", Mini(supports: [Support(0.15, SupportType.Pinned)])),
        Sketch("skizze-loslager", Mini(supports: [Support(0.15, SupportType.Roller)])),
        Sketch("skizze-wegfeder", Mini(supports: [Support(0.15, SupportType.Spring, TranslationalSpring)])),
        Dialog("dialog-wegfeder", Mini(supports: [Support(0.15, SupportType.Spring, TranslationalSpring)]), EditSupport, "SupportEditor"),
        Sketch("skizze-drehfeder", Mini(supports: [Support(0.15, SupportType.Spring, RotationalSpring)])),
        Dialog("dialog-drehfeder", Mini(supports: [Support(0.15, SupportType.Spring, RotationalSpring)]), EditSupport, "SupportEditor"),
        Sketch("skizze-gelenk", Mini(releases: [Release(0.15)])),
        Dialog("dialog-gelenk", Mini(releases: [Release(0.15)]),
            editor => editor.EditMomentRelease(editor.Document.MomentReleases[0].Id), "MomentReleaseEditor"),
        new("bereich-nicht-gelagert", EditorWidth, EditorHeight,
            stage => stage.Open(Project(Mini(supports: [Support(0, SupportType.Roller), Support(0.3, SupportType.Roller)])), "Lagerung.spandraft"),
            StatusCrop),
        // ---- Lasten
        Sketch("skizze-punktkraft", Mini(loads: [Force(0.15)])),
        Dialog("dialog-punktkraft", Mini(loads: [Force(0.15)]), EditLoad, "LoadEditor"),
        Sketch("skizze-moment", Mini(loads: [Moment(0.15)])),
        Dialog("dialog-moment", Mini(loads: [Moment(0.15)]), EditLoad, "LoadEditor"),
        Sketch("skizze-streckenlast", Mini(distributedLoads: [Distributed(0.1, 0.2)])),
        Dialog("dialog-streckenlast", Mini(distributedLoads: [Distributed(0.1, 0.2)]),
            editor => editor.EditDistributedLoad(editor.Document.DistributedLoads[0].Id), "DistributedLoadEditor"),
        Sketch("skizze-eigengewicht", Mini(selfWeight: true)),
        Dialog("dialog-eigengewicht", Mini(selfWeight: true), editor => editor.EditSelfWeight(editor.Document.SelfWeight!.Id), "SelfWeightEditor"),
        // ---- Berechnung und Ergebnisse
        new("bereich-keine-lager", EditorWidth, EditorHeight, stage => stage.Open(Project(Mini()), "Ohne Lager.spandraft"), StatusCrop),
        new("diagramme-kombiniert", WindowWidth, ResultHeight, async stage =>
        {
            await stage.Open(CantileverInstallation(45), "Kragarm 45 Grad.spandraft");
            stage.Editor.ResultPlane = ResultPlane.Resultant;
            stage.Pump();
        }, ResultDetailCrop(700, "ResultPlaneSelector", "ResultDiagrams")),
        new("probe", WindowWidth, ResultHeight, async stage =>
        {
            await stage.Open(Example("einfeldtraeger"), "Einfeldträger.spandraft");
            // Move the load label as in the sketch so the value box leaves it readable.
            stage.Editor.SetAnnotationOffset(stage.Editor.Document.Loads[0].Id, new(-48, 0));
            // Fixed on the point force itself: the probe shows the values immediately left and right of the jump.
            stage.Editor.ResultProbeToolCommand.Execute(null);
            stage.Editor.ToggleResultProbeFixed(Length.FromMeters(1), atStation: true);
            stage.Pump();
        }, new AreaCrop(stage =>
        {
            var surface = stage.BoundsOf(stage.Find<Control>("BeamSurface"));
            var point = stage.Center(stage.Find<Control>("ProbePoint"));
            return new Rect(point.X - 155, point.Y - 77, 310, surface.Bottom - point.Y + 77);
        })),
        new("probe-werkzeug", WindowWidth, ResultHeight, async stage =>
        {
            await stage.Open(Example("einfeldtraeger"), "Einfeldträger.spandraft");
            stage.Editor.ResultProbeToolCommand.Execute(null);
            stage.Pump();
        }, new LiveControlCrop(stage => stage.Find<Control>("ResultProbeToolButton"))),
        new("reaktionen", WindowWidth, WindowHeight, stage => stage.Open(Example("kragarm"), "Kragarm.spandraft"),
            new AreaCrop(stage =>
            {
                var forces = stage.BoundsOf(stage.Find<Control>("ReactionForcesGroup"));
                var moments = stage.BoundsOf(stage.Find<Control>("ReactionMomentsGroup"));
                return forces.Union(moments);
            })),
        new("kennwerte", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Project(StressComparison()), "Spannungsvergleich.spandraft");
            stage.Find<ModelGroup>("AdditionalSegmentsGroup").IsCollapsed = false;
            stage.Pump();
        }, ControlsCrop(8, "IndicatorsSection", "AdditionalSegmentsGroup")),
        // ---- Bericht und Einstellungen
        new("bericht", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Example("einfeldtraeger"), "Einfeldträger.spandraft");
            stage.Main.ReportCommand.Execute(null);
            stage.Pump();
            stage.Find<Button>("CreateButton").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        }, new WindowCrop(),
            [
                ("ausgabe", s => s.At(s.Find<Control>("OutputActions"), 0.88, 0)),
                ("seiten", s => s.At(s.Find<Control>("PageNavigation"), 0.08, 0)),
                ("zoom", s => s.At(s.Find<Control>("ZoomControls"), 0.88, 0)),
                ("schliessen", s => s.At(s.Find<Control>("CloseButton"), 0.38, 0)),
                ("seite", s => s.At(s.Find<Control>("Paper"), 0.5, 1)),
            ]),
        new("einstellungen", WindowWidth, WindowHeight, stage =>
        {
            // Opened through its menu item, as a click does.
            var item = stage.Window.GetVisualDescendants().OfType<MenuItem>().Concat(stage.Find<Menu>("MainMenu").Items.OfType<MenuItem>()
                .SelectMany(menu => menu.Items.OfType<MenuItem>())).First(m => Equals(m.Header, SpanDraft.Desktop.Resources.Strings.Settings));
            item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            stage.Pump();
            // Pulled open to its full height, as the window can be, so every setting is in the picture.
            stage.Window.OwnedWindows.Last().Height = 1040;
            return Task.CompletedTask;
        }, new NumericSettingsCrop()),
        // ---- Beispiele (the Einfeldträger is the window picture "fenster")
        new("beispiel-kragarm", WindowWidth, WindowHeight, stage => stage.Open(Example("kragarm"), "Kragarm.spandraft"), new WindowCrop()),
        new("beispiel-welle", WindowWidth, WindowHeight, stage => stage.Open(Example("abgesetzte-welle"), "Abgesetzte Welle.spandraft"),
            new WindowCrop()),
        // Vergleichszene zum Kragarm: nur die Einbaulage wird im Speicher geändert; die gebündelte Beispieldatei bleibt unverändert.
        new("kragarm-skizze", WindowWidth, WindowHeight, stage => stage.Open(Example("kragarm"), "Kragarm.spandraft"),
            new ContentCrop(new ControlCrop(stage => stage.Find<Control>("BeamSurface")), Margin: 16)),
        new("kragarm-seitlich", WindowWidth, ResultHeight, async stage =>
        {
            await stage.Open(CantileverInstallation(45), "Kragarm 45 Grad.spandraft");
            stage.Editor.ResultPlane = ResultPlane.Xy;
            stage.Pump();
        }, new AreaCrop(stage =>
        {
            var selector = stage.BoundsOf(stage.Find<Control>("ResultPlaneSelector"));
            var displacement = stage.BoundsOf(stage.Window.GetVisualDescendants().OfType<ResultDiagram>()
                .Single(diagram => diagram.IsEffectivelyVisible && diagram.Kind == ResultDiagramKind.TransverseDisplacement));
            var area = selector.Union(displacement).Inflate(8);
            // Inside the surrounding pane chrome: keep the selected tab and the complete displacement diagram.
            return new Rect(area.X + 8, area.Y + 8, area.Width - 16, 276);
        })),
        new("fenster", WindowWidth, WindowHeight, stage => stage.Open(Example("einfeldtraeger"), "Einfeldträger.spandraft"),
            new WindowCrop(),
            [
                ("menue", s => s.At(s.Find<Menu>("MainMenu").Items.OfType<MenuItem>().ElementAt(1), 0.9, 0)),
                ("werkzeugleiste", s => s.At(s.Named("Loslager"), 0.5, 0)),
                ("skizze", s => s.At(s.Find<Control>("BeamSurface"), 0.74, 0)),
                // Above the overview the toolbar is empty only left of its report button: the point sits there, on the column's top edge.
                ("uebersicht", s => s.At(s.Find<ScrollViewer>("ModelScroll"), 0.1, 0)),
                ("diagramme", s => s.At(s.Find<Control>("ResultDiagrams"), 0.5, 1)),
                ("kennwerte", s => s.At(s.Find<Control>("IndicatorsSection"), 0.28, 1)),
            ]),
    ];

    private static HelpScene Sketch(string name, EditorDocument document) =>
        new(name, EditorWidth, EditorHeight, stage => stage.Open(Project(document), name + ".spandraft"), SketchCrop);

    /// <summary>
    /// An earlier session for the recovery pictures: the example Kragarm was opened and changed (self-weight switched off),
    /// then the session ended without saving. Its window stays open in the background like a crashed process.
    /// </summary>
    private static IRecoveryStorage UnsavedChange(SpanDraft.Desktop.Presentation.UserSettings settings)
    {
        var storage = new SpanDraft.Desktop.Persistence.InMemoryRecoveryStorage();
        var earlier = new Stage(settings, recovery: storage);
        earlier.Show(WindowWidth, WindowHeight);
        earlier.Wait(earlier.Open(Example("kragarm"), "Kragarm.spandraft"));
        earlier.Editor.ToggleSelfWeightCommand.Execute(null);
        earlier.Pump();
        return storage;
    }

    /// <summary>Opens the example Einfeldträger, its project properties and one step of its first segment card.</summary>
    private static async Task OpenSetupStep(Stage stage, Func<SetupSegmentCard, System.Windows.Input.ICommand> step)
    {
        await stage.Open(Example("einfeldtraeger"), "Einfeldträger.spandraft");
        stage.Editor.ChangeProjectCommand.Execute(null);
        stage.Pump();
        step(stage.Main.Setup!.Cards[0]).Execute(null);
    }

    /// <summary>The whole window width down to below a control: the empty rest of the page is not part of the picture.</summary>
    private static Crop WindowDownTo(string control) =>
        new AreaCrop(stage => new Rect(0, 0, stage.Window.Bounds.Width, stage.BoundsOf(stage.Find<Control>(control)).Bottom + 40));

    private static IReadOnlyList<(string, Func<Stage, Point>)> SetupAnchors =>
    [
        ("angaben", s => s.At(s.Find<Control>("SetupTitle"), 0.21, 0)),
        ("erstellen", s => s.At(s.Find<Control>("ApplySetupButton"), 0.18, 0)),
        ("hinzufuegen", s => s.At(s.Find<Control>("AddSegmentButton"), 0.5, 1)),
        ("laenge", s => s.At(s.Find<Control>("SetupLengthInput"), 0.5, 1)),
        ("querschnitt", s => s.At(s.Find<Control>("SectionCardButton"), 0.34, 1)),
        ("werkstoff", s => s.At(s.Find<Control>("MaterialCardButton"), 0.16, 1)),
    ];

    /// <summary>
    /// The drawing in the sketch pane of the editor with the same margin on every side. The pane itself has a fixed height
    /// and draws the beam in its lower part, so cut to the pane the empty space above would change with the content.
    /// </summary>
    private static Crop SketchCrop => new ContentCrop(new ControlCrop(stage => stage.Find<ScrollViewer>("EditorScroll")), Margin: 10);

    /// <summary>A dialog opened on the element as a click does, cut to its frame.</summary>
    private static HelpScene Dialog(string name, EditorDocument document, Func<EditorViewModel, bool> open, string flyout) =>
        new(name, EditorWidth, EditorHeight, async stage =>
        {
            await stage.Open(Project(document), name + ".spandraft");
            Check(open(stage.Editor));
        }, new ControlCrop(stage => stage.Find<Control>(flyout)));

    /// <summary>
    /// The editor column from the sketch down to the status message that replaces the diagrams, cut to the drawing and the
    /// message with the same margin as the sketches.
    /// </summary>
    private static Crop StatusCrop => new ContentCrop(new AreaCrop(stage =>
    {
        var content = stage.BoundsOf(stage.Find<Control>("EditorContent"));
        var status = stage.BoundsOf(stage.Find<Control>("ResultStatus"));
        return new Rect(content.X, content.Y, content.Width, status.Bottom + 24 - content.Y);
    }), Margin: 10);

    /// <summary>The union of named controls, cut tight to the controls that explain one operation or result.</summary>
    private static Crop ControlsCrop(double margin, params string[] names) => new AreaCrop(stage =>
    {
        Rect area = stage.BoundsOf(stage.Find<Control>(names[0]));
        foreach (string name in names.Skip(1)) area = area.Union(stage.BoundsOf(stage.Find<Control>(name)));
        return area.Inflate(margin);
    });

    /// <summary>
    /// A result detail inside the editor canvas. Render it in a taller window so the complete diagram stack fits without
    /// a scrollbar, then leave the pane border outside the picture and keep an even optical margin around the content.
    /// </summary>
    private static Crop ResultDetailCrop(double height, params string[] names) => new AreaCrop(stage =>
    {
        Rect area = stage.BoundsOf(stage.Find<Control>(names[0]));
        foreach (string name in names.Skip(1)) area = area.Union(stage.BoundsOf(stage.Find<Control>(name)));
        area = area.Inflate(8);
        return new Rect(area.X + 8, area.Y + 8, area.Width - 16, height);
    });

    private static bool EditSupport(EditorViewModel editor) => editor.EditSupport(editor.Document.Supports[0].Id);
    private static bool EditLoad(EditorViewModel editor) => editor.EditLoad(editor.Document.Loads[0].Id);

    private static void Check(bool opened)
    {
        if (!opened) throw new InvalidOperationException("The editor refused to open the element.");
    }

    // ---- projects

    private static ProjectState Project(EditorDocument document) =>
        new(document, new EditorPresentationState(), new ProjectInfo("Beispiel", null, null, null));

    private static ProjectState Example(string id) =>
        HelpExamples.State(HelpExamples.All.Single(example => example.Id == id), "de");

    /// <summary>
    /// The bundled cantilever at another installation angle. Only the in-memory project state changes; the bundled file
    /// stays at 0° and is never rewritten by a scene.
    /// </summary>
    private static ProjectState CantileverInstallation(int degrees)
    {
        var original = Example("kragarm");
        var installation = degrees switch
        {
            0 => SectionInstallation.Zero,
            90 => SectionInstallation.QuarterTurn,
            _ => SectionInstallation.FromRadians(degrees * Math.PI / 180)
        };
        var segment = original.Document.Segments[0].WithBending(new SegmentBending.InstalledGeometry(installation));
        var document = new EditorDocument([segment], original.Document.Supports, original.Document.Loads,
            original.Document.NamingState, original.Document.DistributedLoads, original.Document.SelfWeight,
            original.Document.MomentReleases, BeamMechanics.GlobalBending);
        return original with { Document = document };
    }

    /// <summary>
    /// A three-segment cantilever for comparing bending stress and safety: the thinner Ø 30 mm section under the lower
    /// moment carries the highest stress, while the thicker Ø 40 mm section of mild steel governs because of its lower
    /// strength. Both steels have the same Young's modulus, so no change of stiffness disturbs the comparison.
    /// </summary>
    private static EditorDocument StressComparison()
    {
        var catalog = MaterialCatalogCodec.LoadBuiltIn();
        var mild = catalog.Find("S235JR") ?? throw new InvalidOperationException("Missing S235JR.");
        var highStrength = catalog.Find("42CrMo4 +QT") ?? throw new InvalidOperationException("Missing 42CrMo4 +QT.");
        EditorSegment Segment(Material material, double diameter) => new(material,
            new CircleSectionGeometry(Length.FromMillimeters(diameter)),
            new SegmentBending.InstalledGeometry(SectionInstallation.Zero))
            { Id = NewId(), Length = Length.FromMillimeters(100) };
        return new EditorDocument(
            [Segment(mild, 40), Segment(highStrength, 30), Segment(highStrength, 30)],
            [new EditorSupport(NewId(), Length.FromMeters(0), SupportType.Fixed, "A")],
            [new EditorPointForce(NewId(), Length.FromMeters(0.3), SpanDraft.Core.Units.Force.FromNewtons(-1000), "F1")],
            new NamingState(nextSupportOrdinal: 2, nextForceNumber: 2),
            mechanics: BeamMechanics.GlobalBending);
    }

    private static int _entity;
    private static Guid NewId() => new($"5d0a0100-0000-4000-8000-{++_entity:x12}");

    /// <summary>The mini project of sketches and dialogs: L = 300 mm, S235JR, rectangle 40 × 80 mm, names as in a new project.</summary>
    private static EditorDocument Mini(EditorSupport[]? supports = null, EditorPointLoad[]? loads = null,
        EditorDistributedLoad[]? distributedLoads = null, EditorMomentRelease[]? releases = null, bool selfWeight = false,
        double[]? segments = null)
    {
        supports ??= []; loads ??= []; distributedLoads ??= []; releases ??= [];
        var named = supports.Select((support, index) => support with { Name = ((char)('A' + index)).ToString() }).ToArray();
        var naming = new NamingState(nextSupportOrdinal: named.Length + 1,
            nextForceNumber: loads.OfType<EditorPointForce>().Count() + 1, nextMomentNumber: loads.OfType<EditorPointMoment>().Count() + 1,
            nextDistributedLoadNumber: distributedLoads.Length + 1, nextMomentReleaseNumber: releases.Length + 1);
        var material = SpanDraft.Desktop.Persistence.MaterialCatalogCodec.LoadBuiltIn().Find("S235JR")!;
        // Segment lengths in mm; one segment of 300 mm unless given.
        var chain = (segments ?? [300]).Select(length => new EditorSegment(material,
            new RectangleSectionGeometry(Length.FromMillimeters(40), Length.FromMillimeters(80)),
            new SegmentBending.InstalledGeometry(SectionInstallation.Zero))
            { Id = NewId(), Length = Length.FromMillimeters(length) }).ToArray();
        return new(chain, named, loads, naming, distributedLoads,
            selfWeight ? new EditorSelfWeight(NewId(), Enabled: true) : null, releases, mechanics: BeamMechanics.GlobalBending);
    }

    private static EditorDocument PositionExample(bool after)
    {
        var mini = Mini(segments: [100, 200]);
        var first = Force(0.15) with { Reference = new PositionRef.FromBeamStart(Length.FromMillimeters(150)) };
        var second = Force(0.2) with { Name = "F2", Reference = new PositionRef.FromSegmentStart(mini.Segments[1].Id, Length.FromMillimeters(100)) };
        var document = new EditorDocument(mini.Segments, loads: [first, second]);
        return after ? document.ResizeSegment(mini.Segments[0].Id, Length.FromMillimeters(200)).Document
            ?? throw new InvalidOperationException("Cannot resize position example.") : document;
    }

    private sealed record NumericSettingsCrop : Crop
    {
        public override Window Target(Stage stage) => stage.Window.OwnedWindows.Last();
        public override Rect Area(Stage stage)
        {
            var dialog = Target(stage);
            var grid = dialog.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "NumericSettings");
            var section = (Control)grid.GetVisualParent()!;
            var origin = section.TranslatePoint(new Point(), dialog) ?? throw new InvalidOperationException("Settings section is not in dialog.");
            return new Rect(origin, section.Bounds.Size).Inflate(8);
        }
    }

    private static EditorSupport Support(double position, SupportType type, SpringData? spring = null) =>
        new(NewId(), Length.FromMeters(position), type, "A", spring);

    // Values in the default unit profile: k = 100 N/mm, kθ = 1 000 N·m/rad; loads with the values of a new element.
    private static SpringData TranslationalSpring => new(TranslationalStiffness.FromNewtonsPerMeter(100_000), null);
    private static SpringData RotationalSpring => new(null, RotationalStiffness.FromNewtonMetersPerRadian(1_000));
    private static EditorMomentRelease Release(double position) => new(NewId(), Length.FromMeters(position), "G1");
    private static EditorPointForce Force(double position) => new(NewId(), Length.FromMeters(position), SpanDraft.Core.Units.Force.FromNewtons(-1000), "F1");
    private static EditorPointMoment Moment(double position) =>
        new(NewId(), Length.FromMeters(position), SpanDraft.Core.Units.Moment.FromNewtonMeters(100), "M1");
    private static EditorDistributedLoad Distributed(double start, double end) => new(NewId(), Length.FromMeters(start), Length.FromMeters(end),
        ForcePerLength.FromNewtonsPerMeter(-500), ForcePerLength.FromNewtonsPerMeter(-500), "q1");
}
