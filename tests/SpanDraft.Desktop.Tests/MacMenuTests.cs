using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>The mirrored system menu of a real workspace window; the platform exporter itself is checked on a Mac.</summary>
[Collection("Avalonia")]
public sealed class MacMenuTests : IDisposable
{
    private readonly DesktopControlEnvironment _environment = new();
    private readonly MainWindow _window;
    private readonly MainWindowViewModel _main;
    private readonly NativeMenu _menu;

    public MacMenuTests()
    {
        var files = new Files();
        _window = TestHosts.Initialized(new DesktopApplicationHost(new(files, new(files, "settings"), UserSettings.Default)))
            .Workspaces.CreateInitial().Window;
        DesktopControlEnvironment.ShowInitialized(_window);
        _main = Assert.IsType<MainWindowViewModel>(_window.DataContext);
        _window.AttachNativeMenu();
        _menu = NativeMenu.GetMenu(_window)!;
        Settle();
    }

    public void Dispose() => _environment.Dispose();

    [Fact]
    public void MirrorsTheMenusWithoutTheApplicationEntries()
    {
        Assert.False(_window.FindControl<Menu>("MainMenu")!.IsVisible);
        Assert.Equal(new[] { Strings.File, Strings.Edit, Strings.View, Strings.MenuWindow, Strings.Help },
            _menu.Items.OfType<NativeMenuItem>().Select(item => item.Header));
        Assert.Equal(new[] { Strings.NewProject, Strings.Open, "-", Strings.Save, Strings.SaveAs,
            Strings.ReportCommand, Strings.SectionsMenu, Strings.InfoMenu, Strings.CloseProject }, Headers(Strings.File));
        Assert.Equal(new[] { Strings.Undo, Strings.Redo, "-", Strings.ProfilesMenu, Strings.MaterialsMenu }, Headers(Strings.Edit));
        Assert.Equal(new[] { Strings.UserManual, Strings.WhatsNew, Strings.Diagnostics, Strings.CadImportPreviewMenuItem },
            Headers(Strings.Help));
        Assert.Equal(new KeyGesture(Key.S, Primary), Item(Strings.File, Strings.Save).Gesture);
        Assert.Equal(_window.Title, Submenu(Strings.MenuWindow).Items.OfType<NativeMenuItem>().Last().Header);
    }

    [Fact]
    public void FollowsStatesAndRunsTheOriginalCommands()
    {
        Assert.False(Item(Strings.File, Strings.Save).IsEnabled);
        Assert.False(Item(Strings.File, Strings.RecoveryMenuItem).IsVisible);

        Click(Strings.File, Strings.NewProject);
        CompleteSetup(_main);
        _main.Setup.ApplyCommand.Execute(null);
        Settle();

        Assert.True(Item(Strings.File, Strings.Save).IsEnabled);
        var panel = Item(Strings.View, Strings.ModelPanelTitle);
        Assert.True(panel.IsChecked);
        Click(Strings.View, Strings.ModelPanelTitle);
        Assert.False(_main.Editor!.IsModelPanelOpen);
        Assert.False(panel.IsChecked);
        Assert.False(_main.Editor.IsMainMenuOpen);
    }

    [Fact]
    public void BlockedShellDisablesEveryEntryAndRunsNothing()
    {
        _window.FindControl<ContentControl>("EditorOverlay")!.IsVisible = true;
        Settle();

        var open = Item(Strings.File, Strings.NewProject);
        Assert.False(open.IsEnabled);
        Click(Strings.File, Strings.NewProject);
        Assert.Equal(MainWorkspaceKind.Start, _main.Workspace);

        _window.FindControl<ContentControl>("EditorOverlay")!.IsVisible = false;
        Settle();
        Assert.True(open.IsEnabled);
    }

    [Fact]
    public void UndoActsOnAFocusedInputInsteadOfTheModel()
    {
        _main.NewCommand.Execute(null);
        CompleteSetup(_main);
        _main.Setup.ApplyCommand.Execute(null);
        _main.Editor!.ToggleModelPanelCommand.Execute(null);
        // A model change, so that the model has something to undo as well.
        _main.Editor.DimensionLength.Begin();
        _main.Editor.DimensionLength.Text = "9000";
        Assert.True(_main.Editor.DimensionLength.Confirm());
        var input = new TextBox();
        _window.FindControl<ContentControl>("SetupHost")!.Content = input;
        _window.FindControl<ContentControl>("SetupHost")!.IsVisible = true;
        DesktopControlEnvironment.ArrangeSection(_window);
        Assert.True(input.Focus());
        input.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "12" });
        Settle();
        Assert.Equal("12", input.Text);
        bool panelBefore = _main.Editor.IsModelPanelOpen;
        var undo = Item(Strings.Edit, Strings.Undo);
        Assert.True(undo.IsEnabled);
        var revision = _main.Session!.CurrentRevision;

        Click(Strings.Edit, Strings.Undo);

        Assert.NotEqual("12", input.Text);
        Assert.Equal(revision, _main.Session.CurrentRevision);
        Assert.Equal(panelBefore, _main.Editor.IsModelPanelOpen);
    }

    private static KeyModifiers Primary => OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    private NativeMenu Submenu(string header) =>
        _menu.Items.OfType<NativeMenuItem>().Single(item => item.Header == header).Menu!;

    private string?[] Headers(string menu) =>
        [.. Submenu(menu).Items.OfType<NativeMenuItem>().Where(item => item.IsVisible).Select(item => item is NativeMenuItemSeparator ? "-" : item.Header)];

    private NativeMenuItem Item(string menu, string header) =>
        Submenu(menu).Items.OfType<NativeMenuItem>().Single(item => item.Header == header);

    // The same entry points the macOS exporter uses: the menu is updated, then the item is clicked.
    private void Click(string menu, string header)
    {
        Raise(Submenu(menu), "INativeMenuExporterEventsImplBridge", "RaiseNeedsUpdate");
        Raise(Item(menu, header), "INativeMenuItemExporterEventsImplBridge", "RaiseClicked");
        Settle();
    }

    // Avalonia hides the exporter callbacks from its public reference assemblies.
    private static void Raise(object target, string bridge, string method) =>
        target.GetType().GetInterfaces().Single(i => i.Name == bridge).GetMethod(method)!.Invoke(target, null);

    private static void Settle() => Dispatcher.UIThread.RunJobs();
}
