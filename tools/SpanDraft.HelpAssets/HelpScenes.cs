using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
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

    public static IReadOnlyList<HelpScene> All { get; } =
    [
        // ---- Programmoberfläche
        new("startseite", WindowWidth, WindowHeight, _ => Task.CompletedTask,
            // The full window width, down to below the list: the empty rest of the page is not part of the picture.
            WindowDownTo("RecentProjectsList"),
            [
                // Points on the edges of the buttons, so the leader lines cross no text and no other button.
                ("neu", s => s.At(s.Find<Control>("NewProjectButton"), 0.2, 0)),
                ("oeffnen", s => s.At(s.Find<Control>("OpenProjectButton"), 0.8, 1)),
                ("handbuch", s => s.At(s.Find<Control>("UserManualButton"), 0.2, 1)),
                ("zuletzt", s => s.At(s.Find<Control>("RecentProjectsList"), 0.3, 0)),
            ]) { Recents = Recents },
        new("werkzeugleiste", WindowWidth, WindowHeight, stage => stage.Open(Example("einfeldtraeger"), "Einfeldträger.spandraft"),
            new AreaCrop(stage =>
            {
                // The tools end with the result probe; the toolbar's right part (report, project properties) is shown in the window picture.
                var last = stage.BoundsOf(stage.Find<Control>("ResultProbeToolButton"));
                var toolbar = stage.BoundsOf(stage.Find<Control>("EditorToolbar"));
                return new Rect(toolbar.X, toolbar.Y, last.Right + 8 - toolbar.X, toolbar.Height);
            }),
            // The point sits on the edge of the tool's icon that faces its label, above or below the toolbar.
            [.. new[] { ("punktkraft", "Punktkraft", 0), ("moment", "Moment", 0), ("streckenlast", "Streckenlast", 1),
                ("eigengewicht", "Eigengewicht", 1), ("einspannung", "Einspannung", 0), ("festlager", "Festlager", 0),
                ("loslager", "Loslager", 1), ("wegfeder", "Wegfeder", 1), ("drehfeder", "Drehfeder", 0), ("gelenk", "Gelenk", 0),
                ("probe", "Probe", 1) }
                .Select(tool => (tool.Item1, (Func<Stage, Point>)(s =>
                    s.At(s.Named(tool.Item2).GetVisualDescendants().OfType<Image>().First(), 0.5, tool.Item3))))]),
        new("skizze-setzen", EditorWidth, EditorHeight, async stage =>
        {
            await stage.Open(Project(Mini(supports: [Support(0, SupportType.Pinned), Support(0.3, SupportType.Roller)])), "Setzen.spandraft");
            stage.Editor.ForceToolCommand.Execute(null);
            stage.Editor.HoverLoadPlacement(Length.FromMillimeters(150));
        }, SketchCrop),
        new("projektuebersicht", WindowWidth, WindowHeight, stage => stage.Open(Example("einfeldtraeger"), "Einfeldträger.spandraft"),
            new AreaCrop(stage =>
            {
                // The panel down to its last entry; the empty rest of the column is not part of the picture.
                var panel = stage.Find<ScrollViewer>("OverviewScroll");
                var bounds = stage.BoundsOf(panel);
                double bottom = ((Panel)panel.Content!).Children.Where(c => c.IsVisible).Max(c => stage.BoundsOf(c).Bottom);
                return new Rect(bounds.X, bounds.Y, bounds.Width, bottom + 24 - bounds.Y);
            })),
        Sketch("skizze-schematisch", Mini(supports: [Support(0, SupportType.Pinned), Support(0.3, SupportType.Roller)], loads: [Force(0.004)])),
        // ---- Projekt
        new("neues-projekt", WindowWidth, WindowHeight, stage =>
        {
            stage.Main.NewCommand.Execute(null);
            return Task.CompletedTask;
        }, WindowDownTo("SegmentCardList"), SetupAnchors),
        new("abschnitte", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Example("abgesetzte-welle"), "Abgesetzte Welle.spandraft");
            stage.Editor.ChangeProjectCommand.Execute(null);
        }, WindowDownTo("SegmentCardList"),
            [
                // Use the last card for the fields and the gap beside the material actions for the add button's line.
                ("laenge", s => s.At(LastSegmentControl(s, "SetupLengthInput"), 0.5, 1)),
                ("querschnitt", s => s.At(LastSegmentControl(s, "SectionCardButton"), 0.3, 1)),
                ("werkstoff", s => s.At(LastSegmentControl(s, "MaterialCardButton"), 0.21, 1)),
                ("hinzufuegen", s => s.At(s.Find<Control>("AddSegmentButton"), 0.5, 1)),
            ]),
        new("kopf-projekteigenschaften", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Example("abgesetzte-welle"), "Abgesetzte Welle.spandraft");
            stage.Editor.ChangeProjectCommand.Execute(null);
        }, new ControlCrop(stage => stage.Find<Control>("SetupHeader"))),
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
        }, new DialogWindowCrop()),
        new("querschnitt", WindowWidth, 760, stage => OpenSetupStep(stage, card => card.ChangeSectionCommand), new WindowCrop(),
            [
                ("name", s => s.At(s.Find<Control>("TitleButton"), 0.88, 0)),
                ("eingaben", s => s.At(s.Find<Control>("LibraryQuickSelection"), 0.66, 1)),
                ("ansicht", s => s.At(s.Find<Control>("PreviewColumn"), 0.5, 0)),
                ("werte", s => new Point(s.At(s.Find<Control>("ValuesColumn"), 0.25, 0).X,
                    s.BoundsOf(s.Find<Control>("PreviewColumn")).Top)),
            ]),
        new("querschnitt-formen", WindowWidth, 760, async stage =>
        {
            await OpenSetupStep(stage, card => card.ChangeSectionCommand);
            stage.Main.Setup!.Definition!.ChangeFormCommand.Execute(null);
        }, WindowDownTo("FormChooser")),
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
        new("diagramme", WindowWidth, WindowHeight, stage => stage.Open(Example("abgesetzte-welle"), "Abgesetzte Welle.spandraft"),
            new AreaCrop(stage => stage.BoundsOf(stage.Find<Control>("EditorContent")))),
        new("probe", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Example("einfeldtraeger"), "Einfeldträger.spandraft");
            // Fixed at a quarter of the span, clear of the point force and its label.
            stage.Editor.ResultProbeToolCommand.Execute(null);
            stage.Editor.ToggleResultProbeFixed(Length.FromMeters(0.5));
        }, new AreaCrop(stage => stage.BoundsOf(stage.Find<Control>("EditorContent")))),
        new("reaktionen", WindowWidth, WindowHeight, stage => stage.Open(Example("kragarm"), "Kragarm.spandraft"),
            new ControlCrop(stage => stage.Find<Control>("ReactionsSection"), Margin: 8)),
        new("kennwerte", WindowWidth, WindowHeight, stage => stage.Open(Example("abgesetzte-welle"), "Abgesetzte Welle.spandraft"),
            new ControlCrop(stage => stage.Find<Control>("IndicatorsSection"), Margin: 8)),
        // ---- Bericht und Einstellungen
        new("bericht", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Example("einfeldtraeger"), "Einfeldträger.spandraft");
            stage.Main.ReportCommand.Execute(null);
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
        new("fenster", WindowWidth, WindowHeight, stage => stage.Open(Example("einfeldtraeger"), "Einfeldträger.spandraft"),
            new WindowCrop(),
            [
                ("menue", s => s.At(s.Find<Menu>("MainMenu").Items.OfType<MenuItem>().ElementAt(1), 0.9, 0)),
                ("werkzeugleiste", s => s.At(s.Named("Loslager"), 0.5, 0)),
                ("skizze", s => s.At(s.Find<Control>("BeamSurface"), 0.74, 0)),
                // Above the overview the toolbar is empty only left of its report button: the point sits there, on the column's top edge.
                ("uebersicht", s => s.At(s.Find<ScrollViewer>("OverviewScroll"), 0.1, 0)),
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

    private static Control LastSegmentControl(Stage stage, string name) =>
        stage.Find<ItemsControl>("SegmentCardList").GetVisualDescendants().OfType<Control>()
            .Last(control => control.Name == name && control.IsEffectivelyVisible);

    /// <summary>The areas of the project setup: project information, the first segment card and the commands.</summary>
    private static IReadOnlyList<(string, Func<Stage, Point>)> SetupAnchors =>
    [
        ("angaben", s => s.At(s.Find<Control>("ProjectInfoSurface"), 0.21, 0)),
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

    /// <summary>Projects of the start page's list; fixed past dates show as dates, which stay the same in every rendering.</summary>
    private static IReadOnlyList<(string File, DateTimeOffset LastUsed)> Recents =>
    [
        ("Einfeldträger.spandraft", new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero)),
        ("Kragarm.spandraft", new DateTimeOffset(2026, 11, 18, 9, 0, 0, TimeSpan.Zero)),
        ("Abgesetzte Welle.spandraft", new DateTimeOffset(2026, 11, 4, 9, 0, 0, TimeSpan.Zero)),
    ];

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
            new RectangleSectionGeometry(Length.FromMillimeters(40), Length.FromMillimeters(80)), SectionAxisDesignation.Y)
            { Id = NewId(), Length = Length.FromMillimeters(length) }).ToArray();
        return new(chain, named, loads, naming, distributedLoads,
            selfWeight ? new EditorSelfWeight(NewId(), Enabled: true) : null, releases);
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
