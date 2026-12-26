using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>The frame of the import window: its panel, its status bar, and its menu with undo and redo.</summary>
[Collection("Avalonia")]
public sealed class CadImportShellTests
{
    private const string Plate = "0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0|20 20 40 20|40 20 40 40|40 40 20 40|20 40 20 20";
    private const string Second = "|200 0 240 0|240 0 240 60|240 60 200 60|200 60 200 0";
    private static readonly KeyModifiers Primary = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    [Fact]
    public void ThePanelClosesAndOpensOnlyByTheUserAndLeavesTheWorkAlone()
    {
        using var drawing = new CadImportDrawing(Plate + Second);
        var (model, canvas) = (drawing.Model, drawing.Canvas);
        var host = drawing.Named<PanelHost>("DrawingPanelHost");
        Assert.Equal(EditorViewModel.OpenModelPanelWidth(1300), host.Bounds.Width);
        drawing.Click(70, 10);
        drawing.Settle();
        // Finishing a section leaves it open: its dimensions are what the user checks.
        Assert.True(model.IsDrawingPanelOpen);
        Assert.Equal("100 × 60 mm", drawing.Named<TextBlock>("ExtentValue").Text);

        canvas.ZoomBy(true);
        drawing.Press("RailLineButton");
        drawing.Click(5, 5);
        var before = (canvas.Zoom, Centre(), model.SelectedEntities.Count, drawing.Area, model.IsLineMode, model.UndoCommand.CanExecute(null));
        drawing.Press("DrawingPanelCollapseButton");
        drawing.Relayout();
        Assert.Equal(EditorViewModel.CollapsedPanelWidth, host.Bounds.Width);
        Assert.False(drawing.Named<Border>("DrawingPanel").IsVisible);
        Assert.Equal(before, (canvas.Zoom, Centre(), model.SelectedEntities.Count, drawing.Area, model.IsLineMode, model.UndoCommand.CanExecute(null)));
        // It stays closed through further work, and the same command opens it again.
        drawing.Key(Key.Escape, KeyModifiers.None);
        drawing.Press("RailContourButton");
        drawing.Click(30, 30);
        drawing.Settle();
        Assert.Equal(6000, drawing.Area, 1e-6);
        Assert.False(model.IsDrawingPanelOpen);
        drawing.Press("DrawingPanelStrip");
        drawing.Relayout();
        Assert.Equal(EditorViewModel.OpenModelPanelWidth(1300), host.Bounds.Width);

        // Another file has another unit and other dimensions.
        drawing.Press("DrawingPanelMenuItem");
        Assert.False(model.IsDrawingPanelOpen);
        drawing.Load(Plate);
        Assert.True(model.IsDrawingPanelOpen);

        Point Centre() => new(Math.Round(canvas.VisibleCentre.X, 6), Math.Round(canvas.VisibleCentre.Y, 6));
    }

    [Fact]
    public void ThePanelHintsOnlyAtWhatNeedsACheck()
    {
        using var drawing = new CadImportDrawing(Plate);
        var model = drawing.Model;
        // The file names no unit, so millimetres are a guess until the user has chosen one.
        Assert.StartsWith("Einheit in der Datei unbekannt,", model.UnitHint);
        model.UnitIndex = 1;
        Assert.Null(model.UnitHint);
        Assert.False(model.HasSizeHint);
        model.UnitIndex = 0;
        drawing.Click(70, 10);
        drawing.Settle();
        Assert.Null(model.ScaleHint);
        Assert.Equal("Tatsächliche Außenabmessungen", model.ExtentLabel);
        // The names say what the limits do, their tooltips the rest.
        foreach (var name in new[] { "ContourToleranceInput", "ConnectionToleranceInput", "PlaneToleranceInput" })
            Assert.IsType<string>(ToolTip.GetTip(drawing.Named<TextBox>(name)));
    }

    [Fact]
    public void AChangeOfUnitScaleOrLimitCalculatesAgainAlsoWithTheClosedPanel()
    {
        using var drawing = new CadImportDrawing(Plate);
        var model = drawing.Model;
        drawing.Click(70, 10);
        drawing.Settle();
        model.UnitIndex = 1;
        drawing.Settle();
        Assert.Equal(560_000, drawing.Area, 1e-3);
        model.IsDrawingPanelOpen = false;
        foreach (Action change in new Action[] { () => model.UnitIndex = 0, () => model.ScaleText = "1:2", () => model.ContourToleranceText = "0,02", () => model.ScaleText = "1:1" })
        {
            change();
            model.CommitInputs();
            drawing.Settle();
            Assert.True(model.CanApply);
        }
        Assert.Equal(5600, drawing.Area, 1e-6);
        Assert.False(model.IsDrawingPanelOpen);
    }

    [Fact]
    public void TheStatusBarSaysOneThingAndOffersTheOpenPlaces()
    {
        using var drawing = new CadImportDrawing("0 0 100 0|100 0 100 60|100 60 0 60|0 59 0 0" + Second);
        var model = drawing.Model;
        var (status, show) = (drawing.Named<TextBlock>("StatusLabel"), drawing.Named<Button>("StatusActionButton"));
        Assert.Equal("Profil in der Zeichnung anklicken sowie Einheit und Maßstab prüfen.", status.Text);

        // One line after the other is no mistake. The section follows without a request as soon as the last one is there.
        drawing.Press("RailElementButton");
        foreach (var (x, y) in new[] { (220, 0), (240, 30), (220, 60) })
        {
            drawing.Click(x, y);
            Assert.Equal("Die Auswahl umschließt noch keine Fläche. Fehlende Linien dazuklicken.", status.Text);
            Assert.True(drawing.Canvas.EndsAreExpected && !show.IsVisible && !model.IsStatusError);
        }
        drawing.Click(200, 30);
        drawing.Settle();
        Assert.Equal("Querschnitt bereit", status.Text);
        Assert.Equal(2400, drawing.Area, 1e-6);

        // Open places are explained in the drawing. Once their note is closed, the status bar leads back to them.
        drawing.Press("RailContourButton");
        drawing.Canvas.Fit();
        drawing.Click(50, 30);
        drawing.Settle();
        Assert.True(model.IsReviewOpen && !show.IsVisible);
        Assert.False(drawing.Canvas.EndsAreExpected);
        drawing.Press("ReviewCloseButton");
        drawing.Relayout();
        Assert.Equal(("1 offene Verbindung", "Anzeigen"), (status.Text, show.Content));
        Assert.True(show.IsVisible && show.Bounds.Left >= status.Bounds.Right && show.Bounds.Left - status.Bounds.Right < 20);
        drawing.Press("StatusActionButton");
        Assert.True(model.IsReviewOpen);
    }

    [Fact]
    public void ADragSelectsAndCalculatesWhatItEncloses()
    {
        using var drawing = new CadImportDrawing(Plate + Second);
        drawing.Model.SelectArea(Enumerable.Range(0, 7).Select(drawing.Entity));
        Assert.Null(drawing.Model.OutcomeTitle);
        drawing.Model.SelectArea([drawing.Entity(7)]);
        drawing.Settle();
        Assert.Equal(5600, drawing.Area, 1e-6);
    }

    [Fact]
    public void ARefusedInputOrFileIsOneClearSentence()
    {
        using var drawing = new CadImportDrawing(Plate);
        var model = drawing.Model;
        drawing.Click(70, 10);
        drawing.Settle();
        model.ScaleText = "abc";
        model.CommitInputs();
        drawing.Settle();
        Assert.Equal("Eine Zeichnungseinheit und ein gültiges positives Verhältnis eingeben.", model.StatusText);
        Assert.False(model.IsStatusError);
        drawing.Complete(model.LoadDrawingAsync(CadReaders.CreateDefault().Read(new MemoryStream("kein DXF"u8.ToArray()), CadFormat.Dxf, TestContext.Current.CancellationToken), "kaputt.dxf"));
        Assert.StartsWith("Die Datei enthält keine lesbare Zeichnung", model.StatusText);
        Assert.True(model.IsStatusError && model.HasDiagnosis);
        Assert.True(drawing.Named<Button>("OpenFileButton").IsEffectivelyVisible);
    }

    [Fact]
    public void TheMenuUndoesPointsFirstAndIsEnabledOnlyWhereItHasAnEffect()
    {
        using var drawing = new CadImportDrawing(Plate + Second);
        var model = drawing.Model;
        Assert.Equal((false, false, false), States());
        drawing.Click(70, 10);
        drawing.Settle();
        drawing.Press("RailLineButton");
        Assert.Equal((true, false, false), States());
        drawing.Press("UndoMenuItem");
        Assert.Empty(model.SelectedEntities);
        Assert.Equal((false, true, false), States());
        // A point set meanwhile goes first, and nothing can be made again before it is gone.
        drawing.Click(150, 10);
        Assert.Equal((true, false, false), States());
        drawing.Press("UndoMenuItem");
        Assert.Null(model.Sketch is { Points.Length: > 1 } ? model.Sketch : null);
        Assert.Equal((false, true, false), States());
        drawing.Press("RedoMenuItem");
        drawing.Settle();
        Assert.Equal(5600, drawing.Area, 1e-6);
        // Only corrections can be reset, the choice of areas stays.
        model.TurnLeftCommand.Execute(null);
        Assert.Equal((true, false, true), States());
        drawing.Press("ResetEditsMenuItem");
        drawing.Settle();
        Assert.True(model.Pose.IsOriginal);
        Assert.Equal(5600, drawing.Area, 1e-6);

        (bool Undo, bool Redo, bool Reset) States() => (Can("UndoMenuItem"), Can("RedoMenuItem"), Can("ResetEditsMenuItem"));
        bool Can(string name) => drawing.Named<MenuItem>(name).Command!.CanExecute(null);
    }

    [Fact]
    public void AnInputTakesBackItsOwnEntriesAndNotTheDrawing()
    {
        using var drawing = new CadImportDrawing(Plate);
        var model = drawing.Model;
        drawing.Click(70, 10);
        drawing.Settle();
        var input = drawing.Named<TextBox>("ScaleInput");
        input.Focus();
        Assert.Same(input, EditableText.FocusedIn(drawing.Window));
        input.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Z, KeyModifiers = Primary, Source = input });
        Assert.NotEmpty(model.SelectedEntities);

        // The system menu consumes the key, so it hands it to the input as well.
        drawing.Window.AttachNativeMenu();
        drawing.Window.NativeMenuMirror!.Refresh();
        ((INativeMenuItemExporterEventsImplBridge)Item(drawing.Window, Strings.Edit, Strings.Undo)).RaiseClicked();
        Assert.NotEmpty(model.SelectedEntities);
        drawing.Canvas.Focus();
        ((INativeMenuItemExporterEventsImplBridge)Item(drawing.Window, Strings.Edit, Strings.Undo)).RaiseClicked();
        Assert.Empty(model.SelectedEntities);
    }

    [Fact]
    public void TheSystemMenuMirrorsTheMenuOfTheImportWindow()
    {
        bool activated = false;
        using var environment = new DesktopControlEnvironment();
        using var culture = new UiCultureScope("de-DE");
        var window = new CadImportPreviewWindow(() => [("Projekt", false, () => activated = true)]);
        window.Show();
        window.AttachNativeMenu();
        Assert.False(window.FindControl<Menu>("ImportMenu")!.IsVisible);
        var menu = NativeMenu.GetMenu(window)!;
        Assert.Equal(new[] { "Datei", "Bearbeiten", "Ansicht", "Fenster", "Hilfe" }, menu.Items.OfType<NativeMenuItem>().Select(item => item.Header));
        Assert.Equal(new[] { "Rückgängig", "Wiederholen", "Bearbeitung zurücksetzen", "Auswahl aufheben", "Querschnitt berechnen", "Alle Endpunkte vereinen" },
            Entries(window, Strings.Edit).Select(item => item.Header));
        Assert.Equal(new KeyGesture(Key.O, Primary), Entries(window, Strings.File)[0].Gesture);
        // Without a drawing only a file can be opened and the panel be shown.
        Assert.All(Entries(window, Strings.Edit), item => Assert.False(item.IsEnabled, item.Header));
        Assert.True(Item(window, Strings.View, Strings.CadImportPanelTitle).IsChecked);
        Assert.False(Item(window, Strings.View, Strings.CadImportFit).IsEnabled);
        var windows = Entries(window, Strings.MenuWindow);
        Assert.Equal(new[] { "Projekt", window.Title }, windows.TakeLast(2).Select(item => item.Header));
        Assert.True(windows[^1].IsChecked && !windows[^2].IsChecked);
        ((INativeMenuItemExporterEventsImplBridge)windows[^2]).RaiseClicked();
        Assert.True(activated);
        window.Close();
    }

    [Fact]
    public void OnWindowsTheMenuStandsInTheTitleBar()
    {
        using var drawing = new CadImportDrawing(Plate);
        var bar = drawing.Window.AttachTitleBar();
        drawing.Relayout();
        Assert.Contains(drawing.Window.FindControl<Menu>("ImportMenu"), bar.Children.OfType<StackPanel>().SelectMany(panel => panel.Children));
        Assert.Equal(38, drawing.Named<Border>("ImportHeaderBar").TranslatePoint(default, drawing.Window)!.Value.Y, 1);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AnotherFileAsksOnlyWhereCorrectionsWouldBeLost(bool corrected, bool discard)
    {
        using var drawing = new CadImportDrawing("0 0 1 0");
        var model = drawing.Model;
        drawing.Complete(model.LoadDrawingAsync(CadReaders.CreateDefault().Read(new MemoryStream(CadProfileSelectionTests.Dxf(Plate)), CadFormat.Dxf, TestContext.Current.CancellationToken), "Platte.dxf"));
        drawing.Relayout();
        drawing.Click(70, 10);
        drawing.Settle();
        if (corrected) model.TurnLeftCommand.Execute(null);
        string? asked = null;
        model.ConfirmReplace = name => { asked = name; return Task.FromResult(discard); };
        string path = Path.Combine(Path.GetTempPath(), $"spandraft-{Guid.NewGuid():N}.dxf");
        File.WriteAllBytes(path, CadProfileSelectionTests.Dxf(Second.TrimStart('|')));
        try
        {
            model.FilePicker = async () => await drawing.Window.StorageProvider.TryGetFileFromPathAsync(new Uri(path)) ?? throw new InvalidOperationException("no storage");
            var before = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new Avalonia.Threading.AvaloniaSynchronizationContext());
            try { drawing.Complete(model.OpenFromMenuAsync()); }
            finally { SynchronizationContext.SetSynchronizationContext(before); }
            drawing.Settle();
        }
        finally { File.Delete(path); }
        Assert.Equal(corrected ? "Platte.dxf" : null, asked);
        Assert.Equal(corrected && !discard ? 5600 : 2400, drawing.Area, 1e-6);
    }

    [Fact]
    public void TheQuestionKeepsTheCorrectionsUnlessTheUserDecidesOtherwise()
    {
        var (buttons, dismissed) = DialogConvention.Arrange(DialogChoices.DiscardCorrections());
        Assert.Equal(new[] { Strings.Discard, Strings.Cancel }, buttons.Select(button => button.Label));
        Assert.False(dismissed);
        Assert.True(buttons[1] is { IsDefault: true, IsCancel: true, Result: false } && buttons[0] is { IsDefault: false, StyleClass: "destructive" });
    }

    [Fact]
    public void TheDiagnosisForTheClipboardContainsWhatTheWindowNoLongerShows()
    {
        using var drawing = new CadImportDrawing(Plate);
        var model = drawing.Model;
        drawing.Complete(model.LoadDrawingAsync(CadReaders.CreateDefault().Read(new MemoryStream(CadProfileSelectionTests.Dxf(Plate)), CadFormat.Dxf, TestContext.Current.CancellationToken), "Platte.dxf"));
        drawing.Relayout();
        drawing.Click(70, 10);
        drawing.Settle();
        string? copied = null;
        drawing.Window.CopyText = text => { copied = text; return Task.CompletedTask; };
        drawing.Press("CopyDiagnosisMenuItem");
        Assert.Contains("Querschnitt bereit", copied);
        Assert.Contains(model.DetailsText, copied);
        Assert.Contains(model.DiagnosticsText, copied);
        Assert.Equal("Importdiagnose in die Zwischenablage kopiert.", model.StatusText);
    }

    private static NativeMenuItem[] Entries(Window window, string menu) =>
        [.. NativeMenu.GetMenu(window)!.Items.OfType<NativeMenuItem>().Single(item => item.Header == menu).Menu!.Items.OfType<NativeMenuItem>().Where(item => item is not NativeMenuItemSeparator)];

    private static NativeMenuItem Item(Window window, string menu, string entry) => Entries(window, menu).Single(item => item.Header == entry);
}
