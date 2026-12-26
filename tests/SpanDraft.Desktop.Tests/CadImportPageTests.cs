using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>
/// docs/DESKTOP.md#importing-a-cad-section: the import is a page of the project window. The one menu shows what this page offers, the
/// page below stays as it was, and corrections are never dropped without a question.
/// </summary>
[Collection("Avalonia")]
public sealed class CadImportPageTests : IDisposable
{
    private const string Plate = "0 0 100 0|100 0 100 60|100 60 0 60|0 60 0 0|20 20 40 20|40 20 40 40|40 40 20 40|20 40 20 20";
    private static KeyModifiers Primary => OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    private readonly DesktopControlEnvironment _environment = new();
    private readonly UiCultureScope _culture = new("de-DE");
    private readonly SynchronizationContext? _before = SynchronizationContext.Current;
    private readonly string _folder = Directory.CreateTempSubdirectory("spandraft-import-").FullName;
    private readonly DesktopApplicationHost _host;
    private readonly MainWindow _window;
    private readonly MainWindowViewModel _main;
    private readonly SectionLibraryViewModel _list;
    private Task _import = Task.CompletedTask;

    public CadImportPageTests()
    {
        var files = new Files();
        _host = TestHosts.Initialized(new DesktopApplicationHost(new(files, new(files, "settings"), UserSettings.Default)));
        _window = _host.Workspaces.CreateInitial().Window;
        DesktopControlEnvironment.ShowInitialized(_window);
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        _main = Assert.IsType<MainWindowViewModel>(_window.DataContext);
        _main.OpenLibrary(true);
        _list = Assert.IsType<SectionLibraryViewModel>(_main.CurrentViewModel);
        Layout();
    }

    public void Dispose()
    {
        SynchronizationContext.SetSynchronizationContext(_before);
        Directory.Delete(_folder, recursive: true);
        _culture.Dispose();
        _environment.Dispose();
    }

    private CadImportWorkspaceViewModel Page => _main.CadImport!;
    private Window? Question => _window.OwnedWindows.SingleOrDefault(w => w.IsVisible);
    private void Layout() => DesktopControlEnvironment.ArrangeSection(_window, 1300, 800);

    private static void Until(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.Elapsed < TimeSpan.FromSeconds(5)) { Dispatcher.UIThread.RunJobs(); Thread.Yield(); }
        Assert.True(done());
    }

    private IStorageFile Drawing(string name, byte[]? content = null)
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, content ?? CadProfileSelectionTests.Dxf(Plate));
        var file = _window.StorageProvider.TryGetFileFromPathAsync(new Uri(path));
        Until(() => file.IsCompleted);
        return file.Result!;
    }

    /// <summary>Opens a drawing; its only profile is selected by itself.</summary>
    private void Open(string name = "Platte 7.dxf", byte[]? content = null)
    {
        var file = Drawing(name, content);
        _main.DrawingPicker = () => Task.FromResult<IStorageFile?>(file);
        _import = _list.StartImportAsync();
        Until(() => _main.CadImport is { FileName: not null, IsBusy: false });
        Layout();
        if (content is null) Until(() => Page.CanApply);
    }

    private void Turn()
    {
        Page.TurnLeftCommand.Execute(null);
        Until(() => Page.CanApply);
    }

    private void Answer(string label)
    {
        Question!.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, label)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs(); Dispatcher.UIThread.RunJobs();
    }

    private void Press(string name)
    {
        var button = _window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name && b.IsEffectivelyVisible && b.FindAncestorOfType<CadImportWorkspaceView>() is not null);
        Assert.True(button.IsEffectivelyEnabled, name);
        button.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    private void Key(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        ((Control?)_window.FocusManager!.GetFocusedElement() ?? _window).RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });
        Dispatcher.UIThread.RunJobs();
    }

    private string[] Shown(string menu)
    {
        var items = NativeMenu.GetMenu(_window)!.Items.OfType<NativeMenuItem>().Single(item => item.Header == menu).Menu!.Items;
        return [.. items.Where(item => item is NativeMenuItem { IsVisible: true } or NativeMenuItemSeparator { IsVisible: true })
            .Select(item => item is NativeMenuItemSeparator ? "-" : ((NativeMenuItem)item).Header!)];
    }

    [Fact]
    public void ASegmentGetsAnImportedSectionFromItsQuickChoice()
    {
        _main.CloseLibrary();
        _main.NewCommand.Execute(null);
        Layout();
        var setup = _main.Setup;
        var file = Drawing("Platte 7.dxf");
        _main.DrawingPicker = () => Task.FromResult<IStorageFile?>(file);

        void Choose()
        {
            var card = _window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SectionCardButton" && b.IsEffectivelyVisible);
            card.Focus();
            card.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Layout();
            var picker = Assert.IsType<DefinitionPicker>(Assert.IsType<Flyout>(Avalonia.Controls.Primitives.FlyoutBase.GetAttachedFlyout(card)).Content);
            picker.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, Strings.ImportCadSection)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Until(() => _main.CadImport is { CanApply: true });
            Layout();
        }

        Choose();
        Press("CancelButton");
        Until(() => !_main.IsImportOpen);
        Layout();
        Assert.True(setup.IsOverview);
        Assert.False(setup.HasSection);
        // The keyboard is back at the field the choice was opened from.
        Until(() => (_window.FocusManager!.GetFocusedElement() as Control)?.Name == "SectionCardButton");

        Choose();
        Press("ApplyButton");
        Until(() => setup.IsSectionDefinition);
        Assert.False(setup.HasSection);
        Assert.Equal("Platte 7", setup.Definition!.DisplayName);
        setup.Definition.ConfirmCommand.Execute(null);
        Until(() => setup.IsOverview);
        Layout();
        Assert.Equal("Platte 7", setup.SelectedCard.SectionName);
        Assert.Equal(SectionEditorType.Contour, setup.SelectedCard.SectionType);
        Assert.Empty(_main.UserSections.All);
    }

    [Fact]
    public void TheImportIsAPageOfTheSameWindowAndReturnsToTheOneBelow()
    {
        var below = Assert.Single(_window.GetVisualDescendants().OfType<SectionLibraryView>());
        Open();
        Assert.Empty(_window.OwnedWindows);
        var page = Assert.Single(_window.GetVisualDescendants().OfType<CadImportWorkspaceView>());
        Assert.True(page.IsEffectivelyVisible);
        Assert.False(below.IsEffectivelyVisible);
        // F1 leads to the help of the import, wherever the focus is on its page.
        Assert.Equal("cad-import", ContextHelp.Resolve(_window, page.GetVisualDescendants().OfType<CadPreviewCanvas>().Single(), null, false));
        Assert.Equal(_window.FindControl<ContentControl>("WorkspaceContent")!.Bounds.Size, page.Bounds.Size);
        // The tests of the page lay it out in the smallest size of this window.
        Assert.Equal((1100d, 650d), (_window.MinWidth, _window.MinHeight));
        // Exactly one menu, that of the window.
        Assert.Single(_window.GetVisualDescendants().OfType<Menu>());
        Turn();
        var shown = Page.Section;
        Press("ApplyButton");
        Until(() => _import.IsCompleted);
        Layout();

        Assert.Same(below, Assert.Single(_window.GetVisualDescendants().OfType<SectionLibraryView>()));
        Assert.True(below.IsEffectivelyVisible);
        Assert.Empty(_window.GetVisualDescendants().OfType<CadImportWorkspaceView>());
        Assert.Same(shown, _list.Editor!.Section);
        Assert.Equal("Platte 7", _list.Editor.DisplayName);
        // Turned by a quarter, 100 × 60 mm stand upright.
        Assert.Equal(.06, SectionPreviewGeometryResolver.Of(shown)!.Width, 9);
    }

    [Fact]
    public void TheOneMenuFollowsThePage()
    {
        _window.AttachNativeMenu();
        string[] menus = [Strings.File, Strings.Edit, Strings.View, Strings.Help];
        Dispatcher.UIThread.RunJobs();
        var before = menus.Select(Shown).ToArray();
        Assert.DoesNotContain(Strings.OpenAnotherDrawing, before[0]);

        Open();
        // Quit, settings and about are in the application menu of macOS.
        Assert.Equal([Strings.OpenAnotherDrawing], Shown(Strings.File));
        Assert.Equal([Strings.Undo, Strings.Redo, Strings.CadImportResetEdits, Strings.CadImportClearSelection], Shown(Strings.Edit));
        Assert.Equal([Strings.CadImportPanelTitle, "-", Strings.CadImportZoomIn, Strings.CadImportZoomOut, Strings.CadImportFit, "-", Strings.CadImportShowProblem],
            Shown(Strings.View));
        Assert.Equal([Strings.UserManual, Strings.WhatsNew, Strings.Diagnostics, Strings.CadImportCopyDiagnosis], Shown(Strings.Help));

        Press("CancelButton");
        Until(() => _import.IsCompleted);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(before, menus.Select(Shown).ToArray());
    }

    [Fact]
    public void EveryEntryOfTheMenuActsOnThePageAndShowsWhatIsPossible()
    {
        _window.AttachNativeMenu();
        Open("kaputt.dxf", "no drawing"u8.ToArray());
        // Without a drawing only a file can be opened and the panel be shown.
        Assert.Equal(new KeyGesture(Avalonia.Input.Key.O, Primary), Entry(Strings.File, Strings.OpenAnotherDrawing).Gesture);
        Assert.True(Entry(Strings.File, Strings.OpenAnotherDrawing).IsEnabled);
        foreach (string name in new[] { Strings.Undo, Strings.Redo, Strings.CadImportResetEdits, Strings.CadImportClearSelection })
            Assert.False(Entry(Strings.Edit, name).IsEnabled, name);
        Assert.False(Entry(Strings.View, Strings.CadImportFit).IsEnabled);
        Assert.True(Entry(Strings.View, Strings.CadImportPanelTitle).IsChecked);
        Press("CancelButton");
        Until(() => _import.IsCompleted);

        // The entries carry the commands of the page itself. The tests of the page rely on that.
        Open();
        foreach (var (name, command) in new (string, System.Windows.Input.ICommand)[]
        {
            ("OpenDrawingMenuItem", Page.OpenCommand), ("ResetEditsMenuItem", Page.ResetEditsCommand),
            ("ClearSelectionMenuItem", Page.ClearSelectionCommand), ("DrawingPanelMenuItem", Page.ToggleDrawingPanelCommand),
            ("ZoomInMenuItem", Page.ZoomInCommand), ("ZoomOutMenuItem", Page.ZoomOutCommand), ("FitMenuItem", Page.FitCommand),
            ("ShowProblemMenuItem", Page.ShowProblemCommand), ("CopyDiagnosisMenuItem", Page.CopyDiagnosisCommand),
        })
            Assert.Same(command, _window.FindControl<MenuItem>(name)!.Command);

        // Undo and redo go to the drawing as well, but an input takes back its own entries first.
        Turn();
        var input = _window.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "ScaleInput");
        input.Focus();
        Click(Strings.Undo);
        Assert.True(Page.CanResetEdits);
        _window.GetVisualDescendants().OfType<CadPreviewCanvas>().Single().Focus();
        Click(Strings.Undo);
        Until(() => !Page.CanResetEdits);
        Click(Strings.Redo);
        Until(() => Page.CanResetEdits);

        void Click(string name)
        {
            _window.NativeMenuMirror!.Refresh();
            ((INativeMenuItemExporterEventsImplBridge)Entry(Strings.Edit, name)).RaiseClicked();
            Dispatcher.UIThread.RunJobs();
        }

        NativeMenuItem Entry(string menu, string name)
        {
            _window.NativeMenuMirror!.Refresh();
            return NativeMenu.GetMenu(_window)!.Items.OfType<NativeMenuItem>().Single(item => item.Header == menu).Menu!.Items
                .OfType<NativeMenuItem>().Single(item => item.IsVisible && item.Header == name);
        }
    }

    [Fact]
    public void TheUsualKeysActOnTheDrawing()
    {
        Open();
        Assert.False(_main.CanUndo);
        Turn();
        Assert.True(_main.CanUndo);
        Key(Avalonia.Input.Key.Z, Primary);
        Until(() => Page.CanApply);
        Assert.False(Page.CanResetEdits || _main.CanUndo);
        Assert.True(_main.CanRedo);
        Key(Avalonia.Input.Key.Z, Primary | KeyModifiers.Shift);
        Assert.True(Page.CanResetEdits);

        Assert.True(Page.IsDrawingPanelOpen);
        Key(Avalonia.Input.Key.D1, Primary);
        Assert.False(Page.IsDrawingPanelOpen);

        var canvas = _window.GetVisualDescendants().OfType<CadPreviewCanvas>().Single();
        double zoom = canvas.Zoom;
        _window.FindControl<MenuItem>("ZoomInMenuItem")!.Command!.Execute(null);
        Assert.True(canvas.Zoom > zoom);

        // Another drawing replaces this one after the question; projects are not opened from here.
        var other = Drawing("Andere.dxf");
        _main.DrawingPicker = () => Task.FromResult<IStorageFile?>(other);
        Key(Avalonia.Input.Key.O, Primary);
        Until(() => Question is not null);
        Answer(Strings.Cancel);
        Assert.Equal("Platte 7.dxf", Page.FileName);
        Key(Avalonia.Input.Key.O, Primary);
        Until(() => Question is not null);
        Answer(Strings.Discard);
        // The name appears at once. Only the finished section shows that the file has been read and is closed again.
        Until(() => Page is { FileName: "Andere.dxf", CanApply: true });
        Assert.False(_import.IsCompleted);
    }

    [Fact]
    public void CancellingAsksOnlyWhereCorrectionsWouldBeLost()
    {
        Open();
        Press("CancelButton");
        Assert.Null(Question);
        Until(() => _import.IsCompleted);
        Assert.False(_main.IsImportOpen);
        Assert.Null(_list.Editor);

        Open();
        Turn();
        Press("CancelButton");
        Assert.Contains("Platte 7.dxf", string.Concat(Question!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)));
        Answer(Strings.Cancel);
        Assert.True(_main.IsImportOpen && Page.CanApply && Page.CanResetEdits);
        Press("CancelButton");
        Answer(Strings.Discard);
        Until(() => _import.IsCompleted);
        Assert.False(_main.IsImportOpen);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClosingTheWindowAndQuittingAskTheSameQuestion(bool quit)
    {
        Open();
        Turn();
        Leave();
        Until(() => Question is not null);
        Assert.Contains("Platte 7.dxf", string.Concat(Question!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)));
        Answer(Strings.Back);
        Assert.True(_window.IsVisible && Page.CanResetEdits);
        Assert.False(_main.IsWorkspaceBusy);

        Leave();
        Until(() => Question is not null);
        Answer(Strings.Discard);
        Until(() => !_window.IsVisible && _import.IsCompleted);
        Assert.Null(_list.Editor);

        void Leave()
        {
            if (quit) Assert.True(_host.Quit.RequestQuit()); else _window.Close();
        }
    }

    [Fact]
    public void AnUnreadableFileIsReportedOnThePageWhereAnotherOneCanBeOpened()
    {
        Open("kaputt.dxf", "no drawing"u8.ToArray());
        Assert.True(Page.IsStatusError);
        Assert.False(Page.ApplyCommand.CanExecute(null));
        Assert.True(Page.OpenCommand.CanExecute(null));
        Press("CancelButton");
        Until(() => _import.IsCompleted);
        Assert.Null(_list.Editor);
    }
}
