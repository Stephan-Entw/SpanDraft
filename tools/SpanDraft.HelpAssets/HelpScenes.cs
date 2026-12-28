using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Resources;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Libraries;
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

    private static bool English => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
    internal static string Local(string german, string english) => English ? english : german;

    public static IReadOnlyList<HelpScene> All { get; } =
    [
        // ---- Programmoberfläche
        new("skizze-setzen", EditorWidth, EditorHeight, async stage =>
        {
            await stage.Open(Project(Mini(supports: [Support(0, SupportType.Pinned), Support(0.3, SupportType.Roller)])), Local("Setzen.spandraft", "Placement.spandraft"));
            stage.Editor.ForceToolCommand.Execute(null);
            stage.Editor.HoverLoadPlacement(Length.FromMillimeters(150));
        }, SketchCrop),
        Sketch("skizze-schematisch", Mini(supports: [Support(0, SupportType.Pinned), Support(0.3, SupportType.Roller)], loads: [Force(0.004)])),
        // ---- Projekt
        new("neues-projekt", WindowWidth, WindowHeight, stage =>
        {
            stage.Main.NewCommand.Execute(null);
            ClipSetupSurfaces(stage);
            return Task.CompletedTask;
        }, new LiveControlCrop(stage => stage.Find<Control>("SetupDialog")), SetupAnchors),
        new("abschnitte", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Example("abgesetzte-welle"), Local("Abgesetzte Welle.spandraft", "Stepped shaft.spandraft"));
            stage.Editor.ChangeProjectCommand.Execute(null);
            ClipSetupSurfaces(stage);
        }, new AreaCrop(stage =>
        {
            var editor = stage.BoundsOf(stage.Find<Control>("SetupDialog"));
            // The toolbar owns the shared top divider.
            return new Rect(0, editor.Y, editor.Right, editor.Height).Inflate(new Thickness(0, 1, 0, 0));
        }),
            [
                ("laenge", s => s.At(s.Find<Control>("SetupLengthInput"), 0.5, 0)),
                ("querschnitt", s => s.At(s.Find<Control>("SectionCardButton"), 0.25, 1)),
                ("werkstoff", s => s.At(s.Find<Control>("MaterialCardButton"), 0.82, 1))
            ]) { IncludeWindowFrame = true },
        new("einfeld-skizze", WindowWidth, WindowHeight, stage => stage.Open(Example("einfeldtraeger"), Local("Einfeldträger.spandraft", "Simply supported beam.spandraft")),
            new ContentCrop(new ControlCrop(stage => stage.Find<Control>("BeamSurface")), Margin: 12)),
        new("kopf-projekteigenschaften", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Example("abgesetzte-welle"), Local("Abgesetzte Welle.spandraft", "Stepped shaft.spandraft"));
            stage.Main.InformationCommand.Execute(null);
            stage.Pump();
        }, new LiveControlCrop(stage => stage.Find<Border>("Frame"))),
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
            IncludeWindowFrame = true,
            EarlierSession = UnsavedChange
        },
        new("hinweis-wiederherstellung", WindowWidth, WindowHeight, _ => Task.CompletedTask,
            new LiveControlCrop(stage => stage.Find<Control>("RecoveryNotice")))
        {
            EarlierSession = UnsavedChange
        },
        // The selection pages are as tall as their content needs; the width is that of every window picture.
        new("werkstoff", 1180, 700, stage =>
        {
            stage.Main.MaterialsCommand.Execute(null);
            var list = (MaterialSelectionViewModel)stage.Main.CurrentViewModel;
            list.SelectedEntry = list.BuiltInEntries.First(item => item.Material.Name == "S235JR");
            return Task.CompletedTask;
        }, new WindowCrop(),
            [
                ("suche", s => s.At(s.Find<Control>("MaterialSearchInput"), 0.75, 0)),
                ("filter", s => s.At(s.Find<Control>("MaterialSources"), 0.25, 0)),
                ("neu", s => s.At(s.Find<Control>("NewMaterialButton"), 0.87, 0)),
                ("eigenschaften", s => s.At(s.Find<Control>("MaterialDetails"), 0.5, 1))
            ]) { IncludeWindowFrame = true },
        new("werkstoffeditor", WindowWidth, 700, async stage =>
        {
            await OpenSetupStep(stage, card => card.ChangeMaterialCommand);
            ((MaterialSelectionViewModel)stage.Main.Setup!.CurrentStep!).NewCommand.Execute(null);
            stage.Pump();
        }, new LiveControlCrop(stage => stage.Find<Border>("Frame"))),
        Picker("auswahl-querschnitt", "SectionCardButton"),
        Picker("auswahl-werkstoff", "MaterialCardButton"),
        new("querschnittsbibliothek", 1100, 680, async stage =>
        {
            await OpenFrame(stage);
            stage.Main.OpenLibrary(sections: true, forSelection: true);
            var library = (SectionLibraryViewModel)stage.Main.CurrentViewModel;
            library.ToggleBlock("user:" + Local("Rahmenbau", "Frame construction"));
            library.SelectedRow = library.Rows.First(row => row.Differs);
            stage.Pump();
        }, new WindowCrop(),
            [
                ("suche", s => s.At(s.Find<Control>("GroupFilter"), 1, 0)),
                ("neu", s => s.At(s.Find<Control>("NewMenuButton"), 0.5, 0)),
                ("profil", s => s.At(s.Find<Control>("DetailHeader"), 0.525, 0)),
                ("gruppen", s => s.At(s.Find<Control>("SectionEntries"), 0.23, 0.92)),
                ("werte", s => s.At(s.Find<Control>("DetailBody"), 0.4, 1))
            ])
        {
            Sections = Profiles()
        },
        new("profilbestand", 1100, 700, stage => ShowProfile(stage, Local("Rahmenholm", "Frame rail")), new WindowCrop(),
            [
                ("filter", s => s.At(s.Find<Control>("GroupFilter"), 1, 0)),
                ("neu", s => s.At(s.Find<Control>("NewMenuButton"), 0.5, 0)),
                ("profil", s => s.At(s.Find<Control>("DetailHeader"), 0.45, 0)),
                ("gruppen", s => s.At(s.Find<Control>("SectionEntries"), 0.23, 0.96)),
                ("aktionen", s => s.At(s.Find<Control>("DuplicateAction"), 0.5, 1))
            ]) { IncludeWindowFrame = true, Sections = Profiles() },
        new("profilachsen", 1100, 850, stage => ShowProfile(stage, Local("Winkel 60 × 100 × 8", "Angle 60 × 100 × 8")),
            ControlsCrop(0, "DetailBody")) { Sections = Profiles() },
        new("profilmasse", 1200, 800, stage => ShowProfile(stage, Local("Winkel 60 × 100 × 8", "Angle 60 × 100 × 8"), edit: true),
            ControlsCrop(6, "ShapeSelector", "DrawingCanvas", "Field")) { Sections = Profiles() },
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
        new("cad-import", WindowWidth, 760, stage => OpenDrawing(stage, gap: 0), new WindowCrop(),
            [
                ("werkzeuge", s => s.At(s.Find<Control>("ImportToolRail"), 0.5, 1)),
                ("zeichnung", s => s.At(s.Find<Control>("DrawingCanvas"), 0.5, 0)),
                ("uebernehmen", s => s.At(s.Find<Control>("ApplyButton"), 0.5, 0)),
                ("groesse", s =>
                {
                    var header = s.Find<ModelGroup>("SizeGroup").GetVisualDescendants()
                        .OfType<Button>().Single(button => button.Name == "PART_Header");
                    return s.At(header, 0.5, 0.5);
                }),
                ("werte", s => s.At(s.Find<Control>("ResultColumn"), 0.5, 1)),
            ]) { IncludeWindowFrame = true },
        new("cad-luecke", WindowWidth, 760, stage => OpenDrawing(stage, gap: 0.4), new AreaCrop(stage =>
        {
            var note = stage.BoundsOf(stage.Find<Control>("ReviewFlyout"));
            var area = note.Inflate(new Thickness(110, 70, 110, 70));
            return area.Intersect(stage.BoundsOf(stage.Find<Control>("DrawingCanvas")));
        })),
        new("cad-messen", WindowWidth, 760, async stage =>
        {
            await OpenDrawing(stage, gap: 0);
            var page = stage.Main.CadImport!;
            // The width of the left opening, from a point on its left side to the web.
            page.MeasureLineCommand.Execute(null);
            page.Measure(new(-27, 4), 0.1);
            page.Measure(new(-1.5, -6), 0.1);
            stage.Pump();
        }, new AreaCrop(stage =>
        {
            var canvas = stage.Find<SpanDraft.Desktop.CadPreviewCanvas>("DrawingCanvas");
            var drawing = stage.BoundsOf(canvas);
            var (from, to) = (canvas.Screen(new(-30, 20)) + drawing.Position, canvas.Screen(new(30, -20)) + drawing.Position);
            return new Rect(from, to).Inflate(24).Intersect(drawing);
        })),
        new("einbaulage-auswahl", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Example("kragarm"), Local("Kragarm.spandraft", "Cantilever.spandraft"));
            stage.Editor.ChangeProjectCommand.Execute(null);
            stage.Pump();
        }, new AreaCrop(stage =>
        {
            var row = stage.BoundsOf(stage.Find<Control>("OrientationRow"));
            var last = stage.BoundsOf(stage.Find<Button>("OtherAngleButton"));
            return new Rect(row.X - 12, row.Y - 8, last.Right - row.X + 24, row.Height + 16);
        })),
        new("einbaulage-winkel", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Example("kragarm"), Local("Kragarm.spandraft", "Cantilever.spandraft"));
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
            stage => stage.Open(Project(Mini(supports: [Support(0, SupportType.Roller), Support(0.3, SupportType.Roller)])), Local("Lagerung.spandraft", "Supports.spandraft")),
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
        Dialog("dialog-eigengewicht", new EditorDocument(Example("abgesetzte-welle").Document.Segments.Take(2),
            selfWeight: new EditorSelfWeight(NewId(), Enabled: true), mechanics: BeamMechanics.GlobalBending),
            editor => editor.EditSelfWeight(editor.Document.SelfWeight!.Id), "SelfWeightEditor"),
        // ---- Berechnung und Ergebnisse
        new("bereich-keine-lager", EditorWidth, EditorHeight, stage => stage.Open(Project(Mini()), Local("Ohne Lager.spandraft", "No supports.spandraft")), StatusCrop),
        new("diagramme-kombiniert", WindowWidth, ResultHeight, async stage =>
        {
            await stage.Open(CantileverInstallation(45), Local("Kragarm 45 Grad.spandraft", "Cantilever 45 degrees.spandraft"));
            stage.Editor.ResultPlane = ResultPlane.Resultant;
            stage.Pump();
        }, ResultDetailCrop(276, "ResultPlaneSelector", "ResultDiagrams")),
        new("probe", WindowWidth, ResultHeight, async stage =>
        {
            await stage.Open(Example("einfeldtraeger"), Local("Einfeldträger.spandraft", "Simply supported beam.spandraft"));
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
            await stage.Open(Example("einfeldtraeger"), Local("Einfeldträger.spandraft", "Simply supported beam.spandraft"));
            stage.Pump();
        }, new LiveControlCrop(stage => stage.Find<Control>("ResultProbeToolButton"))),
        new("reaktionen", WindowWidth, WindowHeight, stage => stage.Open(Example("kragarm"), Local("Kragarm.spandraft", "Cantilever.spandraft")),
            new AreaCrop(stage =>
            {
                // The groups carry their own padding; crop to the visible text and icons so that the margin is equal on all sides.
                var content = new[] { "ReactionForcesGroup", "ReactionMomentsGroup" }
                    .SelectMany(name => stage.Find<Control>(name).GetVisualDescendants().OfType<Control>())
                    .Where(control => control is TextBlock or PathIcon && control.IsEffectivelyVisible)
                    .Select(stage.BoundsOf).ToArray();
                return content.Aggregate((a, b) => a.Union(b)).Inflate(8);
            })),
        new("kennwerte", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Project(StressComparison()), Local("Spannungsvergleich.spandraft", "Stress comparison.spandraft"));
            stage.Find<ModelGroup>("AdditionalSegmentsGroup").IsCollapsed = false;
            stage.Pump();
        }, ControlsCrop(8, "IndicatorsSection", "AdditionalSegmentsGroup")),
        // ---- Bericht und Einstellungen
        new("bericht", WindowWidth, WindowHeight, async stage =>
        {
            await stage.Open(Example("einfeldtraeger"), Local("Einfeldträger.spandraft", "Simply supported beam.spandraft"));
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
            ]) { IncludeWindowFrame = true },
        new("bibliotheksmenue", WindowWidth, WindowHeight, stage =>
        {
            stage.Main.OpenLibrary(sections: true);
            stage.Pump();
            var button = stage.Find<Button>("LibraryFileMenuButton");
            button.Flyout!.ShowAt(button);
            return Task.CompletedTask;
        }, new AreaCrop(stage =>
        {
            var button = stage.BoundsOf(stage.Find<Button>("LibraryFileMenuButton"));
            var menu = stage.BoundsOf(stage.Find<MenuItem>("MenuImport").GetVisualAncestors()
                .OfType<MenuFlyoutPresenter>().First());
            return button.Union(menu);
        })) { Sections = Profiles() },
        new("versionsverlauf", WindowWidth, WindowHeight, stage =>
        {
            LibraryVersionHistoryModel.Item Row(int sequence, DateTime date, int count, bool current = false)
            {
                var version = new LibraryVersion("sections.json", sequence, date.ToUniversalTime(), LibraryVersionReason.Saved,
                    false, LibraryVersionStatus.Intact, count);
                return new(version, date.ToString("g", System.Globalization.CultureInfo.CurrentCulture), Strings.LibraryVersionSaved,
                    LibraryFolderTexts.Entries(count, true), current ? Strings.LibraryVersionCurrent : null, !current);
            }
            var history = new LibraryVersionHistoryModel(string.Format(System.Globalization.CultureInfo.CurrentCulture,
                Strings.LibraryHistoryTitle, LibraryFolderTexts.Noun(true)), null,
                [Row(4, new(2026, 3, 18, 14, 20, 0), 8, true), Row(3, new(2026, 3, 18, 9, 15, 0), 9),
                 Row(2, new(2026, 3, 17, 16, 40, 0), 7), Row(1, new(2026, 3, 16, 8, 30, 0), 6)], true, null);
            _ = new ProjectDialogs(stage.Window).ShowLibraryHistoryAsync(history);
            return Task.CompletedTask;
        }, new DialogWindowCrop()) { IncludeWindowFrame = true },
        new("bibliotheksordner", WindowWidth, WindowHeight, stage =>
        {
            var settings = new SettingsViewModel(stage.Settings, _ => Task.FromResult<string?>(null), null,
                new LibraryLocationViewModel(stage.Main, stage.ExampleFolder()));
            new SettingsWindow(settings).Show(stage.Window);
            return Task.CompletedTask;
        }, new LiveControlCrop(stage => stage.Window.OwnedWindows.Last().GetVisualDescendants()
            .OfType<Control>().Single(c => c.Name == "LibrarySettings"))),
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
        // ---- Beispiele
        new("beispiel-kragarm", WindowWidth, WindowHeight, stage => stage.Open(Example("kragarm"), Local("Kragarm.spandraft", "Cantilever.spandraft")), new WindowCrop()),
        new("beispiel-welle", WindowWidth, WindowHeight, stage => stage.Open(Example("abgesetzte-welle"), Local("Abgesetzte Welle.spandraft", "Stepped shaft.spandraft")),
            new ContentCrop(new ControlCrop(stage => stage.Find<Control>("BeamSurface")), Margin: 16)),
        // Vergleichszene zum Kragarm: nur die Einbaulage wird im Speicher geändert; die gebündelte Beispieldatei bleibt unverändert.
        new("kragarm-skizze", WindowWidth, WindowHeight, stage => stage.Open(Example("kragarm"), Local("Kragarm.spandraft", "Cantilever.spandraft")),
            new ContentCrop(new ControlCrop(stage => stage.Find<Control>("BeamSurface")), Margin: 16)),
        new("kragarm-seitlich", WindowWidth, ResultHeight, async stage =>
        {
            await stage.Open(CantileverInstallation(45), Local("Kragarm 45 Grad.spandraft", "Cantilever 45 degrees.spandraft"));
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
        new("fenster", WindowWidth, WindowHeight, stage => stage.Open(Example("einfeldtraeger"), Local("Einfeldträger.spandraft", "Simply supported beam.spandraft")),
            new WindowCrop(),
            [
                ("menue", s => s.At(s.Find<Menu>("MainMenu").Items.OfType<MenuItem>().ElementAt(1), 0.9, 0)),
                ("werkzeugleiste", s => s.At(s.Find<Control>("ToolRail"), 0.5, 0)),
                ("skizze", s => s.At(s.Find<Control>("BeamSurface"), 0.57, 0)),
                ("uebersicht", s => s.At(s.Find<Control>("ModelPanel"), 0.6, 1)),
                ("diagramme", s => s.At(s.Find<Control>("ResultDiagrams"), 0.5, 1)),
                ("kennwerte", s => s.At(s.Find<Control>("IndicatorsSection"), 0.38, 0)),
            ]) { IncludeWindowFrame = true },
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
        earlier.Wait(earlier.Open(Example("kragarm"), Local("Kragarm.spandraft", "Cantilever.spandraft")));
        earlier.Editor.ToggleSelfWeightCommand.Execute(null);
        earlier.Pump();
        return storage;
    }

    /// <summary>Opens the example Einfeldträger, its project properties and one step of its first segment card.</summary>
    private static async Task OpenSetupStep(Stage stage, Func<SetupSegmentCard, System.Windows.Input.ICommand> step)
    {
        await stage.Open(Example("einfeldtraeger"), Local("Einfeldträger.spandraft", "Simply supported beam.spandraft"));
        stage.Editor.ChangeProjectCommand.Execute(null);
        stage.Pump();
        step(stage.Main.Setup!.Cards[0]).Execute(null);
    }

    /// <summary>
    /// Imports a drawing for the library: a hollow profile of 60 × 40 mm with a web, beside
    /// its dimension line. A gap shortens one side of the outer contour.
    /// </summary>
    private static async Task OpenDrawing(Stage stage, double gap)
    {
        int handle = 0x100;
        var text = new System.Text.StringBuilder("0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|9|$INSUNITS|70|4|0|ENDSEC|0|SECTION|2|ENTITIES|");
        Rounded(-30, -20, 30, 20, 4, gap);
        Rounded(-27, -17, -1.5, 17, 1);
        Rounded(1.5, -17, 27, 17, 1);
        foreach (var (x1, y1, x2, y2) in new[]
        {
            (-30.0, 24.0, -30.0, 32.0), (30, 24, 30, 32), (-30, 30, 30, 30),
        })
            Line(x1, y1, x2, y2);
        string path = System.IO.Path.Combine(Directory.CreateTempSubdirectory("spandraft-help-").FullName,
            Local("Hohlprofil 60 × 40.dxf", "Hollow profile 60 × 40.dxf"));
        File.WriteAllText(path, (text + "0|ENDSEC|0|EOF|").Replace('|', '\n'), System.Text.Encoding.ASCII);
        try
        {
            stage.Main.OpenLibrary(sections: true);
            stage.Pump();
            stage.Main.DrawingPicker = () => stage.Window.StorageProvider.TryGetFileFromPathAsync(new Uri(path));
            _ = ((SectionLibraryViewModel)stage.Main.CurrentViewModel).StartImportAsync();
            while (stage.Main.CadImport is not { HasDrawing: true, IsBusy: false }) await Task.Delay(10);
        }
        finally { Directory.Delete(System.IO.Path.GetDirectoryName(path)!, recursive: true); }
        stage.Pump();
        // The only profile of a drawing is selected by itself, but not an open one: a drag encloses its elements.
        var page = stage.Main.CadImport!;
        if (gap > 0) page.SelectArea(page.Geometry!.Strokes.Take(24).Select(stroke => stroke.Entity));
        for (int i = 0; i < 1000 && (page.IsBusy || !(page.CanApply || page.HasProblems)); i++) await Task.Delay(10);
        if (!page.CanApply && !page.HasProblems) throw new InvalidOperationException($"The drawing gives no section: {page.StatusText}");
        stage.Pump();

        // Lines and arcs as separate elements, as in most drawings. The gap shortens the upper side at its left end.
        void Rounded(double left, double bottom, double right, double top, double radius, double open = 0)
        {
            Line(left + radius + open, top, right - radius, top);
            Line(right, top - radius, right, bottom + radius);
            Line(right - radius, bottom, left + radius, bottom);
            Line(left, bottom + radius, left, top - radius);
            Arc(right - radius, top - radius, radius, 0);
            Arc(left + radius, top - radius, radius, 90);
            Arc(left + radius, bottom + radius, radius, 180);
            Arc(right - radius, bottom + radius, radius, 270);
        }

        void Line(double x1, double y1, double x2, double y2) =>
            Entity("LINE", "AcDbLine", $"10|{Number(x1)}|20|{Number(y1)}|30|0|11|{Number(x2)}|21|{Number(y2)}|31|0|");

        void Arc(double x, double y, double radius, int from) =>
            Entity("ARC", "AcDbCircle", $"10|{Number(x)}|20|{Number(y)}|30|0|40|{Number(radius)}|100|AcDbArc|50|{from}|51|{(from + 90) % 360}|");

        void Entity(string type, string subclass, string groups) =>
            text.Append(System.Globalization.CultureInfo.InvariantCulture, $"0|{type}|5|{handle++:X}|100|AcDbEntity|8|0|100|{subclass}|{groups}");

        static string Number(double value) => value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The whole window width down to below a control: the empty rest of the page is not part of the picture.</summary>
    private static Crop WindowDownTo(string control) =>
        new AreaCrop(stage => new Rect(0, 0, stage.Window.Bounds.Width, stage.BoundsOf(stage.Find<Control>(control)).Bottom + 40));

    private static IReadOnlyList<(string, Func<Stage, Point>)> SetupAnchors =>
    [
        ("erstellen", s => s.At(s.Find<Control>("ApplySetupButton"), 0.18, 0)),
        ("hinzufuegen", s => s.At(s.Find<Control>("AddSegmentButton"), 0.5, 1)),
        ("laenge", s => s.At(s.Find<Control>("SetupLengthInput"), 0.55, 0)),
        ("querschnitt", s => s.At(s.Find<Control>("SectionCardButton"), 0.58, 0)),
        ("werkstoff", s => s.At(s.Find<Control>("MaterialCardButton"), 0.05, 1)),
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
        }, new LiveControlCrop(stage => stage.Find<Control>(flyout)));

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

    private static async Task OpenFrame(Stage stage)
    {
        // The project still uses the original 40 × 80 profile under the same name.
        var beam = Mini(segments: [2000]).Segments[0];
        var segment = new EditorSegment(beam.Material, beam.Section, beam.Bending, Local("Rahmenholm", "Frame rail"))
            { Id = beam.Id, Length = beam.Length };
        await stage.Open(Project(new EditorDocument([segment], mechanics: BeamMechanics.GlobalBending)), Local("Rahmen.spandraft", "Frame.spandraft"));
        stage.Editor.ChangeProjectCommand.Execute(null);
        stage.Pump();
    }

    // Headless rendering clips the header and footer backgrounds to a rectangle. Keep them
    // inside the original dialog border, including the single rounded corner in docked mode.
    private static void ClipSetupSurfaces(Stage stage)
    {
        stage.Pump();
        var dialog = stage.Find<Border>("SetupDialog");
        var radius = dialog.CornerRadius;
        double Inner(double outer) => Math.Max(0, outer - dialog.BorderThickness.Right);
        if (radius.TopLeft > 0)
            stage.Find<Border>("SetupHeader").CornerRadius = new(Inner(radius.TopLeft), Inner(radius.TopRight), 0, 0);
        stage.Find<Border>("SetupFooter").CornerRadius = new(0, 0, Inner(radius.BottomRight), Inner(radius.BottomLeft));
    }

    private static HelpScene Picker(string name, string field) =>
        new(name, WindowWidth, WindowHeight, async stage =>
        {
            await OpenFrame(stage);
            ClipSetupSurfaces(stage);
            stage.Find<Button>(field).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            stage.Pump();
        }, new PickerCrop()) { Sections = Profiles() };

    private static UserSectionLibrary Profiles() =>
        new([
            new(Local("Rahmenholm", "Frame rail"), Rectangle(40, 100), Local("Rahmenbau", "Frame construction"), isFavorite: true),
            new(Local("Winkel 60 × 100 × 8", "Angle 60 × 100 × 8"), new AngleSectionGeometry(Length.FromMillimeters(60), Length.FromMillimeters(100),
                Length.FromMillimeters(8), Length.FromMillimeters(0)), Local("Rahmenbau", "Frame construction")),
            new(Local("Querträger", "Cross member"), Rectangle(40, 60), Local("Rahmenbau", "Frame construction")),
            new(Local("Stütze", "Post"), Rectangle(80, 80), Local("Rahmenbau", "Frame construction")),
            new(Local("Verstärkungsleiste", "Reinforcing strip"), Rectangle(20, 40), Local("Rahmenbau", "Frame construction")),
            new(Local("Führungsstange", "Guide rod"), new CircleSectionGeometry(Length.FromMillimeters(30)), isFavorite: true),
            new(Local("Lagerbolzen", "Pivot pin"), new CircleSectionGeometry(Length.FromMillimeters(20))),
            new(Local("Flachstahl 50 × 10", "Flat bar 50 × 10"), Rectangle(50, 10)),
            new(Local("Rohr 48 × 4", "Tube 48 × 4"), new CircularHollowSectionGeometry(Length.FromMillimeters(48), Length.FromMillimeters(4)))
        ], [new(Local("Rahmenbau", "Frame construction"))]);

    private static Task ShowProfile(Stage stage, string name, bool edit = false)
    {
        stage.Main.ProfilesCommand.Execute(null);
        var library = (SectionLibraryViewModel)stage.Main.CurrentViewModel;
        if (!library.IsExpanded("user:" + Local("Rahmenbau", "Frame construction"))) library.ToggleBlock("user:" + Local("Rahmenbau", "Frame construction"));
        library.SelectedRow = library.Rows.First(row => row.Choice?.Entry.Name == name);
        if (edit) library.EditCommand.Execute(null);
        stage.Pump();
        return Task.CompletedTask;
    }

    private static RectangleSectionGeometry Rectangle(double width, double height) =>
        new(Length.FromMillimeters(width), Length.FromMillimeters(height));

    private static ProjectState Project(EditorDocument document) =>
        new(document, new EditorPresentationState(), new ProjectInfo(Local("Beispiel", "Example"), null, null, null));

    private static ProjectState Example(string id) =>
        HelpExamples.State(HelpExamples.All.Single(example => example.Id == id), English ? "en" : "de");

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
