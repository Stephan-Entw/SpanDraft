using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;
using Path = System.IO.Path;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class DesktopReportToolbarTests
{
    [Theory]
    [InlineData("de-DE", false)] [InlineData("en-US", true)]
    public void ReportButtonLivesAtTheBottomOfTheResultsPanelAndSharesTheMenuCommand(string language, bool dark)
    {
        using var environment = new DesktopControlEnvironment(); using var culture = new UiCultureScope(language);
        Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var (window, main) = OpenWindow();
        window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        window.Width = 1250; window.Height = 800;
        Layout(window, 1250, 800);
        var results = Assert.Single(window.GetVisualDescendants().OfType<ResultsPanelView>());
        var button = results.FindControl<Button>("ReportButton")!;
        var menu = window.FindControl<MenuItem>("ReportMenuItem")!;
        Assert.Same(main.ReportCommand, button.Command); Assert.Same(menu.Command, button.Command);
        Assert.True(main.CanReport, main.Editor!.Presentation.StatusText);
        Assert.True(button.IsEffectivelyEnabled);
        Assert.Equal(language == "de-DE" ? "Bericht erstellen…" : "Create report…", Assert.Single(button.GetVisualDescendants().OfType<TextBlock>()).Text);
        // The report button is fixed below the scrolling results, not inside them.
        var scroll = results.FindControl<ScrollViewer>("ResultsScroll")!;
        Assert.True(button.TranslatePoint(default, results)!.Value.Y >= scroll.Bounds.Bottom - 1);
    }

    [Fact]
    public void ProjectPropertiesAreReachableFromTheFileMenuWithTheEditorCommand()
    {
        using var environment = new DesktopControlEnvironment();
        var (window, main) = OpenWindow();
        Layout(window, 1250, 800);
        var menu = window.FindControl<MenuItem>("ProjectPropertiesMenuItem")!;
        Assert.Same(main.Editor!.ChangeProjectCommand, menu.Command);
    }

    [Theory]
    [InlineData("click")] [InlineData("releaseOutside")] [InlineData("captureLost")]
    public void ReportPointerPressProtectsDraftsAndAlwaysReleasesTemporaryProtection(string gesture)
    {
        using var environment = new DesktopControlEnvironment(); using var culture = new UiCultureScope("de-DE");
        var (window, main) = OpenWindow();
        Layout(window, 1100, 650);
        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ReportButton");
        var source = Assert.Single(button.GetVisualDescendants().OfType<TextBlock>());
        var editor = main.Editor!; var revision = main.Session!.CurrentRevision;
        editor.DimensionLength.Begin(); editor.DimensionLength.Text = "9000";
        var pointer = new Avalonia.Input.Pointer(1, PointerType.Mouse, true);
        var point = button.TranslatePoint(new(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        source.RaiseEvent(new PointerPressedEventArgs(source, pointer, window, point, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
        Assert.True(editor.IsReportOpen);
        editor.DimensionLength.LoseFocus();
        Assert.Same(revision, main.Session.CurrentRevision); Assert.True(editor.DimensionLength.IsEditing);
        if (gesture == "captureLost")
        {
            pointer.Capture(button);
            pointer.Capture(null);
        }
        else if (gesture == "releaseOutside")
        {
            window.RaiseEvent(new PointerReleasedEventArgs(window, pointer, window, new Point(20, 200), 1,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
        }
        else
        {
            source.RaiseEvent(new PointerReleasedEventArgs(source, pointer, window, point, 1,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
            pointer.Capture(null);
            // The inert window does not hit-test the native pointer; invoke the button's normal click path.
            typeof(Button).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button, null);
            Assert.Equal(MainWorkspaceKind.ReportPreview, main.Workspace); Assert.False(main.IsBusy);
        }
        Dispatcher.UIThread.RunJobs(); Assert.Equal(gesture == "click", editor.IsReportOpen);
        if (gesture == "click")
        {
            Assert.True(editor.PreserveDrafts);
            Assert.Empty(window.OwnedWindows);
            Assert.Single(window.GetVisualDescendants().OfType<ReportPreviewView>());
            Assert.True(main.CloseReport()); Dispatcher.UIThread.RunJobs(); Assert.False(main.IsBusy);
        }
        else Assert.Equal(MainWorkspaceKind.BeamEditor, main.Workspace);
        Assert.False(editor.PreserveDrafts);
        Assert.Same(revision, main.Session.CurrentRevision); Assert.False(main.Session.IsDirty);
        Assert.True(editor.DimensionLength.IsEditing); Assert.Equal("9000", editor.DimensionLength.Text);
        window.Close();
    }

    [Theory]
    [InlineData("menu", "dimension", false)] [InlineData("keyboard", "support", true)]
    [InlineData("menu", "load", true)] [InlineData("keyboard", "distributed", false)]
    public void WorkspaceNavigationRetainsEditorDraftsAndClosesByButtonOrEscape(string route, string draft, bool escape)
    {
        using var environment = new DesktopControlEnvironment(); using var culture = new UiCultureScope("de-DE");
        var (window, main) = OpenWindow(); Layout(window, 1100, 650);
        var editor = main.Editor!; var session = main.Session!; var revision = session.CurrentRevision;
        object buffer;
        if (draft == "support")
        {
            Assert.True(editor.EditSupport(editor.Document.Supports[0].Id));
            buffer = editor.SupportDraft!; editor.SupportDraft!.PositionText = "unconfirmed";
        }
        else if (draft == "load")
        {
            Assert.True(editor.EditLoad(editor.Document.Loads[0].Id));
            buffer = editor.LoadDraft!; editor.LoadDraft!.PositionText = "unconfirmed";
        }
        else if (draft == "distributed")
        {
            Assert.True(editor.EditDistributedLoad(editor.Document.DistributedLoads[0].Id));
            buffer = editor.DistributedLoadDraft!; editor.DistributedLoadDraft!.StartIntensityText = "unconfirmed";
        }
        else
        {
            editor.DimensionLength.Begin(); editor.DimensionLength.Text = "9000"; buffer = editor.DimensionLength;
        }
        if (route == "menu") window.FindControl<MenuItem>("ReportMenuItem")!.Command!.Execute(null);
        else
        {
            var primary = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
            var key = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.P, KeyModifiers = primary };
            window.RaiseEvent(key); Assert.True(key.Handled);
        }
        Dispatcher.UIThread.RunJobs(); Layout(window, 1100, 650);
        Assert.Equal(MainWorkspaceKind.ReportPreview, main.Workspace); Assert.False(main.IsWorkspaceBusy);
        Assert.Empty(window.OwnedWindows); Assert.Same(session, main.Session);
        var reportView = Assert.Single(window.GetVisualDescendants().OfType<ReportPreviewView>());
        if (escape)
        {
            var key = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape };
            Assert.True(reportView.IsFocused);
            reportView.RaiseEvent(key); Assert.True(key.Handled);
        }
        else typeof(Button).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(reportView.FindControl<Button>("CloseButton"), null);
        Dispatcher.UIThread.RunJobs(); Layout(window, 1100, 650);
        Assert.Equal(MainWorkspaceKind.BeamEditor, main.Workspace); Assert.Same(editor, main.CurrentViewModel);
        Assert.Same(revision, session.CurrentRevision); Assert.False(session.IsDirty);
        Assert.Single(window.GetVisualDescendants().OfType<EditorView>());
        if (draft == "support") { Assert.Same(buffer, editor.SupportDraft); Assert.Equal("unconfirmed", editor.SupportDraft!.PositionText); }
        else if (draft == "load") { Assert.Same(buffer, editor.LoadDraft); Assert.Equal("unconfirmed", editor.LoadDraft!.PositionText); }
        else if (draft == "distributed") { Assert.Same(buffer, editor.DistributedLoadDraft); Assert.Equal("unconfirmed", editor.DistributedLoadDraft!.StartIntensityText); }
        else { Assert.True(editor.DimensionLength.IsEditing); Assert.Equal("9000", editor.DimensionLength.Text); }
        window.Close();
    }

    [Theory]
    [InlineData("toolbar")] [InlineData("menu")] [InlineData("keyboard")]
    public void PreviewFocusAllowsImmediateEscapeAndNormalToolbarTabNavigationAfterReopening(string route)
    {
        using var environment = new DesktopControlEnvironment(); using var culture = new UiCultureScope("de-DE");
        var (window, main) = OpenWindow(); Layout(window, 1100, 650);
        try
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (route == "toolbar")
                {
                    var reportButton = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ReportButton");
                    reportButton.Focus(NavigationMethod.Tab);
                    typeof(Button).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(reportButton, null);
                }
                else if (route == "menu")
                {
                    var reportMenu = window.FindControl<MenuItem>("ReportMenuItem")!;
                    reportMenu.Focus(NavigationMethod.Tab); reportMenu.Command!.Execute(null);
                }
                else
                {
                    var primary = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
                    var key = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.P, KeyModifiers = primary };
                    window.RaiseEvent(key); Assert.True(key.Handled);
                }
                Layout(window, 1100, 650);
                var preview = Assert.Single(window.GetVisualDescendants().OfType<ReportPreviewView>());
                Assert.Same(preview, window.FocusManager!.GetFocusedElement());
                var toolbar = preview.FindControl<Border>("ReportToolbar")!;
                Assert.False(preview.FindControl<CheckBox>("IncludeObjectNotes")!.IsFocused);
                Assert.All(toolbar.GetVisualDescendants().OfType<Button>().Where(button => button is not CheckBox), button =>
                {
                    Assert.False(button.IsFocused); Assert.DoesNotContain("selected", button.Classes);
                    Assert.False(Assert.Single(button.GetVisualDescendants().OfType<Border>(), b => b.Name == "FocusRing").IsVisible);
                });
                InputElement focused = preview;
                if (attempt == 1)
                {
                    var names = new[] { "SavePdfButton", "PrintButton", "PreviousButton", "NextButton", "ZoomOutButton", "ZoomValueButton", "ZoomInButton",
                        "PageFitButton", "PageWidthButton", "CloseButton" };
                    foreach (var button in names.Select(name => preview.FindControl<Button>(name)!).Where(button => button.IsEffectivelyEnabled))
                    {
                        Assert.True(DesktopControlEnvironment.MoveFocus(window, focused, NavigationDirection.Next));
                        Assert.Same(button, window.FocusManager.GetFocusedElement());
                        Assert.True(Assert.Single(button.GetVisualDescendants().OfType<Border>(), b => b.Name == "FocusRing").IsVisible);
                        focused = button;
                    }
                }
                var escape = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape };
                focused.RaiseEvent(escape); Assert.True(escape.Handled);
                Layout(window, 1100, 650);
                Assert.Equal(MainWorkspaceKind.BeamEditor, main.Workspace);
            }
        }
        finally { window.Close(); }
    }

    private static (MainWindow Window, MainWindowViewModel Main) OpenWindow()
    {
        var files = new Files(); string path = TestPath("toolbar.spandraft");
        var state = State();
        files.Data[path] = ProjectFileCodec.Serialize(state with { Document = state.Document with { Length = M(1) } });
        var window = (TestHosts.Initialized(new DesktopApplicationHost(new DesktopStartupContext(files, new LocalSettingsStore(files, "settings"), UserSettings.Default)))).Workspaces.CreateInitial().Window;
        window.Show(); Dispatcher.UIThread.RunJobs();
        var main = new MainWindowViewModel(files: files, projectIdentities: ProjectTestSupport.Identities);
        ProjectReportTestSupport.ActivateLegacyReportFixture(main, state with { Document = state.Document with { Length = M(1) } }, path);
        typeof(MainWindow).GetField("_model", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, main);
        window.DataContext = main;
        return (window, main);
    }
    private static void Layout(Window window, int width, int height)
    {
        window.ApplyTemplate();
        window.Measure(new(width, height)); window.Arrange(new Rect(0, 0, width, height));
        var content = (Control)window.Content!;
        foreach (var child in content.GetVisualDescendants().OfType<Control>())
        { child.InvalidateMeasure(); child.InvalidateArrange(); }
        content.InvalidateMeasure(); content.Measure(new(width, height));
        content.InvalidateArrange(); content.Arrange(new Rect(0, 0, width, height));
        Dispatcher.UIThread.RunJobs();
    }
    private static string RepositoryRoot([System.Runtime.CompilerServices.CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "../.."));
}
