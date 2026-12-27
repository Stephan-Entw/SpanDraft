using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Services;
using SpanDraft.Desktop.ViewModels;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>The folder of the libraries in the real settings window: placed on its form raster, never cut off, and bound to its actions.</summary>
[Collection("Avalonia")]
public sealed class DesktopLibraryLocationTests
{
    private static readonly string Chosen = TestPath("chosen");
    private static readonly string Long = Path.Combine(TestPath("OneDrive - Musterfirma Ingenieurgesellschaft mbH"), "Konstruktion", "Gemeinsame Daten", "SpanDraft-Bibliotheken");

    private static (SettingsWindow Window, SettingsViewModel Model, Dialogs Dialogs, LibraryFolder Folder) Open(string shared, LibraryFolderKind kind = LibraryFolderKind.Local)
    {
        var files = new Files(); files.Directories.Add(Chosen);
        files.Data[Path.Combine(shared, LibraryFolder.SectionsName)] = SectionLibraryCodec.Serialize(new([new SectionLibraryEntry("Mine", SectionTestShapes.Shape(4))]));
        var folder = new LibraryFolder(files, shared, shared, _ => kind);
        var services = SharedServices.Create(null, SettingsLoadResult.Loaded(UserSettings.Default), DesktopStateStores.Isolated(files) with { LibraryFolder = folder });
        DesktopControlEnvironment.RunOnDispatcher(() => services.InitializeAsync());
        var main = new MainWindowViewModel(files: files, services: services);
        var model = new SettingsViewModel(UserSettings.Default, _ => Task.FromResult<string?>(null), null, main.CreateLibraryLocation());
        var dialogs = new Dialogs { LibraryFolderAnswer = Chosen }; model.Library!.Attach(dialogs);
        return (new SettingsWindow(model), model, dialogs, folder);
    }

    private static void Arrange(Window window, double width, double height)
    {
        window.ApplyTemplate();
        for (int pass = 0; pass < 3; pass++)
        {
            window.Measure(new Size(width, height)); window.Arrange(new Rect(0, 0, width, height));
            var content = (Control)window.Content!;
            foreach (var child in content.GetVisualDescendants().OfType<Control>()) { child.InvalidateMeasure(); child.InvalidateArrange(); }
            content.InvalidateMeasure(); content.Measure(new Size(width, height)); content.Arrange(new Rect(0, 0, width, height));
            Dispatcher.UIThread.RunJobs();
        }
    }

    // A text that lacks height drops its last lines, so the lines have to cover all of it.
    private static void AssertComplete(TextBlock text)
    {
        var lines = text.TextLayout.TextLines;
        Assert.All(lines, line => Assert.False(line.HasCollapsed));
        Assert.True(lines[^1].FirstTextSourceIndex + lines[^1].Length >= text.Text!.Length, $"{text.Text} ends after {lines.Count} lines");
        Assert.True(text.TextLayout.Width <= text.Bounds.Width + .5 && text.TextLayout.Height <= text.Bounds.Height + .5, text.Text);
    }

    private static Rect In(Visual visual, Visual root) => new(visual.TranslatePoint(default, root)!.Value, visual.Bounds.Size);
    private static void Click(SettingsWindow window, string name)
    {
        var button = window.FindControl<Button>(name)!; Assert.True(button.IsEffectivelyEnabled);
        if (button.Command is { } command) command.Execute(button.CommandParameter); else button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    [Theory]
    [InlineData("de-DE", false, false)] [InlineData("en-US", false, false)]
    [InlineData("de-DE", true, true)] [InlineData("en-US", true, true)]
    public void TheFolderStandsCompleteOnTheFormRasterWithItsActions(string culture, bool smallest, bool isLong)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new ResultCultureScope(culture, culture);
        string path = isLong ? Long : TestPath("shared");
        var (window, model, _, _) = Open(path);
        double width = smallest ? window.MinWidth : window.Width, height = window.Height;
        // Rendered in a plain window: the settings window itself cannot be shown without a screen.
        var content = (Control)window.Content!; window.Content = null;
        var host = new Window { Content = content, DataContext = model, Background = window.Background, Width = width, Height = height };
        foreach (var resource in window.Resources) host.Resources[resource.Key] = resource.Value;
        host.Show(); Arrange(host, width, height);
        var scroll = window.FindControl<ScrollViewer>("SettingsScroll")!; scroll.ScrollToEnd(); Arrange(host, width, height);

        var view = new Rect(scroll.Viewport);
        var text = window.FindControl<SelectableTextBlock>("LibraryFolderPath")!; var hint = window.FindControl<TextBlock>("LibraryFolderHint")!;
        var change = window.FindControl<Button>("LibraryFolderChange")!; var open = window.FindControl<Button>("LibraryFolderOpen")!;
        foreach (var control in new Control[] { text, hint, change, open }) Assert.True(control.IsEffectivelyVisible && view.Contains(In(control, scroll)), control.Name);
        // The whole path can be read, on as many lines as it needs.
        Assert.Equal(path, text.Text);
        AssertComplete(text);
        if (isLong) Assert.True(text.TextLayout.TextLines.Count > 1);
        TextBlock Label(string label) => window.FindControl<StackPanel>("FormSections")!.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("propertyLabel") && t.Text == label);
        Assert.Equal(In(Label(Strings.InterfaceLanguage), scroll).Left, In(Label(Strings.LibraryLocation), scroll).Left, .5);
        // One left edge with the fields above, the path beside its buttons, the buttons in one row and of one height.
        Assert.Equal(In(window.FindControl<ComboBox>("LanguagePicker")!, scroll).Left, In(text, scroll).Left, .5);
        Assert.Equal(In(text, scroll).Left, In(hint, scroll).Left, .5);
        Assert.True(In(text, scroll).Right <= In(change, scroll).Left && In(change, scroll).Right < In(open, scroll).Left);
        Assert.Equal((In(change, scroll).Top, In(change, scroll).Height), (In(open, scroll).Top, In(open, scroll).Height));
        Assert.Equal(In(text, scroll).Center.Y, In(change, scroll).Center.Y, 1.0);
        Assert.False(window.FindControl<TextBlock>("LibraryFolderUnreachable")!.IsVisible);

        Picture(host, width, height, $"location-{culture}-{(isLong ? "long" : "short")}");
        host.Close();
    }

    [Fact]
    public void ChoosingShowsTheNewFolderAndTheConfirmationAppliesIt()
    {
        using var environment = new DesktopControlEnvironment(); string shared = TestPath("shared");
        var previous = SynchronizationContext.Current; SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        try
        {
            var (window, model, dialogs, folder) = Open(shared, LibraryFolderKind.CloudSynced); var owner = new Window(); owner.Show(); window.Show(owner);
            Assert.True(window.FindControl<Button>("OkButton")!.IsEnabled);
            Click(window, "LibraryFolderChange"); Assert.True(SpinWait.SpinUntil(() => { Dispatcher.UIThread.RunJobs(); return !model.Library!.IsChoosing; }, 10000));
            Assert.Equal((Chosen, shared), (window.FindControl<SelectableTextBlock>("LibraryFolderPath")!.Text, folder.Current));
            Assert.Equal(Strings.LibraryLocationCopy + "\n" + Strings.LibraryFolderCloud, window.FindControl<TextBlock>("LibraryFolderHint")!.Text);
            Click(window, "LibraryFolderOpen"); Assert.Equal([Chosen], dialogs.OpenedFolders);
            Click(window, "OkButton"); Assert.True(SpinWait.SpinUntil(() => { Dispatcher.UIThread.RunJobs(); return !window.IsVisible; }, 10000));
            Assert.Equal(Chosen, folder.Current); Assert.Empty(dialogs.Errors);
            owner.Close();
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [Fact]
    public void AFixedPlaceShowsNoSection()
    {
        using var environment = new DesktopControlEnvironment();
        var window = new SettingsWindow(new SettingsViewModel(UserSettings.Default, _ => Task.FromResult<string?>(null)));
        Arrange(window, window.Width, window.Height);
        Assert.False(window.FindControl<StackPanel>("LibrarySettings")!.IsVisible);
    }

    /// <summary>The questions right after the choice, in the real message dialog of the settings.</summary>
    [Theory]
    [InlineData("de-DE")] [InlineData("en-US")]
    public void TheQuestionsAboutAFolderShowTheirCompleteText(string culture)
    {
        using var environment = new DesktopControlEnvironment(); using var scope = new ResultCultureScope(culture, culture);
        var state = new LibraryFolderState(48, new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc));
        var difference = new LibraryFolderPreview(Long, LibraryFolderProblem.None, LibraryFolderKind.Local, LibraryFolderStep.UseTarget, LibraryFolderStep.UseTarget)
        { Differences = [new(true, state with { Entries = 12 }, state), new(false, new(1, null), state)] };
        var newer = new LibraryFolderPreview(Long, LibraryFolderProblem.NewerVersion, LibraryFolderKind.Local, LibraryFolderStep.Nothing, LibraryFolderStep.Nothing) { ProblemIsInSections = true };
        var (question, detail) = LibraryFolderTexts.Difference(difference, Long);
        foreach (var (name, first, second, label) in new[] { ("difference", question, detail, Strings.LibraryFolderUseThere),
            ("problem", LibraryFolderTexts.Problem(newer), Long + "\n\n" + Strings.LibraryFolderKept, Strings.LibraryFolderChooseOther) })
        {
            var owner = new Window(); owner.Show();
            _ = ((IProjectDialogs)new ProjectDialogs(owner)).ConfirmLibraryFileActionAsync(first, second, label); Dispatcher.UIThread.RunJobs();
            var dialog = Assert.Single(owner.OwnedWindows); dialog.ApplyTemplate();
            for (int i = 0; i < 3; i++) { dialog.Measure(new Size(dialog.Width, 800)); dialog.Arrange(new Rect(dialog.DesiredSize)); Dispatcher.UIThread.RunJobs(); }
            var text = dialog.GetVisualDescendants().OfType<TextBlock>().First(); Assert.Equal(first + "\n\n" + second, text.Text);
            AssertComplete(text);
            Assert.All(dialog.GetVisualDescendants().OfType<Button>(), b => Assert.True(new Rect(dialog.Bounds.Size).Contains(In(b, dialog))));
            Picture(dialog, dialog.Bounds.Width, dialog.Bounds.Height, $"folder-{name}-{culture}");
            dialog.Close(); owner.Close();
        }
    }

    private static void Picture(Window window, double width, double height, string name)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "TestResults", "library"); Directory.CreateDirectory(directory);
        using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)width * 2, (int)height * 2), new Vector(192, 192));
        bitmap.Render(window); bitmap.Save(Path.Combine(directory, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }
}
