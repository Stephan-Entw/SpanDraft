using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SkiaSharp;
using SpanDraft.Desktop;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;

/// <summary>
/// Pictures of the real program for the user manual (docs/HELP_CONCEPT.de.md, section 6). Every picture comes from a
/// scene in <see cref="HelpScenes"/>: the real main window, rendered without a screen (Avalonia Headless with Skia) in
/// the light theme and the manual's language, opened and operated as a user would. Selected views also reproduce the missing native window edge.
/// Program windows also get a JSON file with the anchor points of their labelled areas, in percent of the picture; the
/// help build places the labels from it, so they move with the program instead of being maintained by hand.
/// Each scene runs on its own host over an in-memory store; the tool never touches the user's data.
/// </summary>
internal static class HelpScreenshots
{
    public const string Folder = "screenshots";

    public static int Run(string assetRoot, IReadOnlyCollection<string> only, bool english)
    {
        var settings = UserSettings.Default with
        {
            UiLanguage = english ? UiLanguagePreference.English : UiLanguagePreference.German,
            RegionalFormat = english ? RegionalFormatPreference.EnglishUnitedStates : RegionalFormatPreference.GermanGermany
        };
        CultureConfigurator.Apply(CultureConfigurator.Resolve(settings, CultureInfo.InvariantCulture, CultureInfo.InvariantCulture));
        // The application object never starts a lifetime here; it still gets an isolated host instead of the user's data.
        // On Windows the real workspace title bar is requested explicitly because the headless tool has no desktop lifetime.
        AppBuilder.Configure(() => new App(new DesktopApplicationHost(Stage.Startup(settings)), renderWindowsTitleBar: true)).UseSkia().UseHarfBuzz()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
        string output = Path.Combine(assetRoot, english ? "en" : "de", Folder);
        Directory.CreateDirectory(output);
        var scenes = HelpScenes.All.Where(scene => only.Count == 0 || only.Contains(scene.Name)).ToArray();
        if (only.Except(HelpScenes.All.Select(scene => scene.Name)).FirstOrDefault() is { } unknown)
            throw new ArgumentException($"Unknown help scene: {unknown}");
        if (only.Count == 0)
            foreach (string stale in Directory.EnumerateFiles(output).Where(file => !HelpScenes.All.Any(scene =>
                         Path.GetFileNameWithoutExtension(file) == scene.Name)))
                File.Delete(stale);
        foreach (var scene in scenes)
        {
            var stage = new Stage(settings, scene.Recents, scene.EarlierSession?.Invoke(settings), scene.Sections);
            stage.Show(scene.Width, scene.Height);
            stage.Wait(scene.Prepare(stage));
            stage.Pump();
            Capture(stage, scene, output);
            stage.Close();
            Console.WriteLine($"Rendered {scene.Name}");
        }
        Console.WriteLine($"Rendered {scenes.Length} help screenshots in {output}");
        return 0;
    }

    private static void Capture(Stage stage, HelpScene scene, string output)
    {
        var window = scene.Crop.Target(stage);
        int scale = scene.Crop.Scale;
        using var bitmap = new RenderTargetBitmap(
            new PixelSize((int)(window.Bounds.Width * scale), (int)(window.Bounds.Height * scale)), new Vector(96 * scale, 96 * scale));
        bitmap.Render(window);
        using var stream = new MemoryStream();
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
        using var full = SKBitmap.Decode(stream.ToArray());
        // The headless window renders the rail background but omits its scroll content.
        // Render the live stack in the same position and at the same scale.
        if (scene.Crop is WindowCrop && (stage.Main.IsImportOpen || stage.Main.CurrentViewModel is EditorViewModel))
        {
            var rail = stage.Main.IsImportOpen ? stage.Find<StackPanel>("ImportRailTools")
                : (StackPanel)stage.Find<ScrollViewer>("ToolRailScroll").Content!;
            var bounds = stage.BoundsOf(rail);
            using var tools = new RenderTargetBitmap(new PixelSize((int)bounds.Width * scale, (int)bounds.Height * scale),
                new Vector(96 * scale, 96 * scale));
            tools.Render(rail);
            using var buffer = new MemoryStream();
            tools.Save(buffer, PngBitmapEncoderOptions.Default);
            using var layer = SKBitmap.Decode(buffer.ToArray());
            using var canvas = new SKCanvas(full);
            canvas.DrawBitmap(layer, (float)bounds.X * scale, (float)bounds.Y * scale);
        }
        if (scene.IncludeWindowFrame)
        {
            // Headless rendering omits the native window frame. Stroke the full window before cropping
            // so interior cuts stay open. Only the inner half of the stroke (one DIP) is visible.
            if (!stage.Window.TryFindResource("Border", out var resource) || resource is not Avalonia.Media.ISolidColorBrush brush)
                throw new InvalidOperationException("Missing UI border brush.");
            var color = brush.Color;
            using var paint = new SKPaint
            {
                Color = new SKColor(color.R, color.G, color.B, color.A),
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 2 * scale
            };
            using var canvas = new SKCanvas(full);
            canvas.DrawRect(0, 0, full.Width, full.Height, paint);
        }
        Rect area = scene.Crop.Area(stage);
        var pixels = new SKRectI((int)Math.Floor(area.X * scale), (int)Math.Floor(area.Y * scale),
            (int)Math.Ceiling(area.Right * scale), (int)Math.Ceiling(area.Bottom * scale));
        pixels.Intersect(new SKRectI(0, 0, full.Width, full.Height));
        if (scene.Crop is ContentCrop content)
        {
            var drawn = ContentBounds(full, pixels, scene.Name);
            int margin = (int)Math.Round(content.Margin * scale);
            // Even pixel edges keep the shown size, half the pixel size, a whole number.
            var trimmed = new SKRectI(Even(drawn.Left - margin, -1), Even(drawn.Top - margin, -1),
                Even(drawn.Right + margin, 1), Even(drawn.Bottom + margin, 1));
            trimmed.Intersect(pixels);
            pixels = trimmed;
            area = new Rect((double)pixels.Left / scale, (double)pixels.Top / scale, (double)pixels.Width / scale, (double)pixels.Height / scale);
        }
        using var cropped = new SKBitmap(pixels.Width, pixels.Height);
        if (!full.ExtractSubset(cropped, pixels)) throw new InvalidOperationException($"Cannot crop {scene.Name}.");
        if (scene.Crop is PickerCrop picker)
        {
            // Keep only the open list below the card, without the adjacent workspace.
            var card = picker.Card(stage);
            var list = picker.List(stage);
            using var canvas = new SKCanvas(cropped);
            canvas.Scale(scale);
            canvas.Translate(-(float)area.X, -(float)area.Y);
            canvas.ClipRect(new SKRect((float)area.Left, (float)card.Bottom, (float)area.Right, (float)area.Bottom));
            canvas.ClipRect(new SKRect((float)list.Left, (float)list.Top, (float)list.Right, (float)list.Bottom), SKClipOperation.Difference);
            canvas.Clear(SKColors.Transparent);
        }
        using var image = SKImage.FromBitmap(cropped);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(output, scene.Name + ".png"), data.ToArray());
        string anchors = Path.Combine(output, scene.Name + ".json");
        if (scene.Anchors.Count == 0) { File.Delete(anchors); return; }
        var points = new SortedDictionary<string, double[]>(StringComparer.Ordinal);
        foreach (var (id, anchor) in scene.Anchors)
        {
            var point = anchor(stage);
            if (scene.Crop is LiveControlCrop) point -= (Vector)stage.BoundsOf(window).Position;
            if (!area.Contains(point)) throw new InvalidOperationException($"Anchor {scene.Name}#{id} lies outside the picture.");
            points[id] = [Math.Round((point.X - area.X) / area.Width * 100, 2), Math.Round((point.Y - area.Y) / area.Height * 100, 2)];
        }
        File.WriteAllText(anchors, JsonSerializer.Serialize(points) + "\n");
    }

    /// <summary>The smallest rectangle inside <paramref name="area"/> whose pixels differ from the background at its top left corner.</summary>
    private static SKRectI ContentBounds(SKBitmap bitmap, SKRectI area, string scene)
    {
        const int Tolerance = 8;
        var background = bitmap.GetPixel(area.Left, area.Top);
        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        for (int y = area.Top; y < area.Bottom; y++)
            for (int x = area.Left; x < area.Right; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (Math.Abs(pixel.Red - background.Red) <= Tolerance && Math.Abs(pixel.Green - background.Green) <= Tolerance
                    && Math.Abs(pixel.Blue - background.Blue) <= Tolerance && Math.Abs(pixel.Alpha - background.Alpha) <= Tolerance)
                    continue;
                left = Math.Min(left, x); top = Math.Min(top, y); right = Math.Max(right, x + 1); bottom = Math.Max(bottom, y + 1);
            }
        if (left > right) throw new InvalidOperationException($"{scene} shows nothing to cut to.");
        return new SKRectI(left, top, right, bottom);
    }

    private static int Even(int value, int direction) => value % 2 == 0 ? value : value + direction;
}

/// <summary>One picture: the window size, what the user does before it is taken, what is cut out and which areas are labelled.</summary>
internal sealed record HelpScene(string Name, int Width, int Height, Func<Stage, Task> Prepare, Crop Crop,
    IReadOnlyList<(string Id, Func<Stage, Point> Anchor)> Anchors)
{
    /// <summary>Entries of the start page's recent list, with fixed dates so the picture does not change from day to day.</summary>
    public IReadOnlyList<(string File, DateTimeOffset LastUsed)>? Recents { get; init; }

    /// <summary>A session before the picture that ends without saving; its recovery data is what the scene shows.</summary>
    public Func<UserSettings, IRecoveryStorage>? EarlierSession { get; init; }

    public bool IncludeWindowFrame { get; init; }

    public UserSectionLibrary? Sections { get; init; }

    public HelpScene(string name, int width, int height, Func<Stage, Task> prepare, Crop crop)
        : this(name, width, height, prepare, crop, []) { }
}

/// <summary>What a picture shows. Every picture is rendered at twice the program size and shown at half its pixel size, so the
/// help shows sketches, dialogs and windows as large as the program does.</summary>
internal abstract record Crop
{
    public abstract Rect Area(Stage stage);
    public int Scale => 2;
    /// <summary>The visual the picture is rendered from: the main window, a dialog, or one control drawn by the running app.</summary>
    public virtual Visual Target(Stage stage) => stage.Window;
}

/// <summary>A dialog window owned by the main window, such as the material editor.</summary>
internal sealed record DialogWindowCrop : Crop
{
    public override Window Target(Stage stage) => stage.Window.OwnedWindows.LastOrDefault()
        ?? throw new InvalidOperationException("No dialog window is open.");
    public override Rect Area(Stage stage) => new(Target(stage).Bounds.Size);
}

/// <summary>The whole client area of the window.</summary>
internal sealed record WindowCrop : Crop
{
    public override Rect Area(Stage stage) => new(stage.Window.Bounds.Size);
}

/// <summary>The bounds of one control; for dialogs, menus and parts of the window.</summary>
internal sealed record ControlCrop(Func<Stage, Control> Control, double Margin = 0) : Crop
{
    public override Rect Area(Stage stage) => stage.BoundsOf(Control(stage)).Inflate(Margin);
}

/// <summary>
/// What another crop shows, cut down to its drawn content with the same margin on every side. Only the empty background
/// around the content is left out; the margin is in program units.
/// </summary>
internal sealed record ContentCrop(Crop Inner, double Margin) : Crop
{
    public override Visual Target(Stage stage) => Inner.Target(stage);
    public override Rect Area(Stage stage) => Inner.Area(stage);
}

/// <summary>
/// One live UI control rendered directly. Needed for a tool in the vertical rail: the window compositor in the headless
/// renderer leaves the children of that rail out of the captured frame, while the control itself renders completely.
/// </summary>
internal sealed record LiveControlCrop(Func<Stage, Control> Select) : Crop
{
    public override Visual Target(Stage stage) => Select(stage);
    public override Rect Area(Stage stage) => new(Target(stage).Bounds.Size);
}

/// <summary>The toolbar and model panel own the one-DIP dividers above and to the left of the docked card.</summary>
internal sealed record PickerCrop : Crop
{
    public Rect Card(Stage stage) => stage.BoundsOf(stage.Find<Control>("SetupDialog")).Inflate(new Thickness(1, 1, 0, 0));
    public Rect List(Stage stage) => stage.BoundsOf(stage.Window.GetVisualDescendants().OfType<Control>()
        .Single(c => c.Classes.Contains("definitionPicker")));
    public override Rect Area(Stage stage) => Card(stage).Union(List(stage));
}

/// <summary>An area of the window.</summary>
internal sealed record AreaCrop(Func<Stage, Rect> Select) : Crop
{
    public override Rect Area(Stage stage) => Select(stage);
}

/// <summary>A main window of the real application on its own host and in-memory store.</summary>
internal sealed class Stage
{
    private sealed class MemoryStore : IProjectFileStore
    {
        public ConcurrentDictionary<string, byte[]> Data { get; } = new();
        public Task<byte[]?> ReadAsync(string path) => Task.FromResult(Data.TryGetValue(path, out var bytes) ? bytes.ToArray() : null);
        public Task WriteAtomicAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
        { Data[path] = bytes.ToArray(); return Task.CompletedTask; }
        public Task DeleteAsync(string path) { Data.TryRemove(path, out _); return Task.CompletedTask; }
    }

    private sealed class Identities : IProjectIdentityResolver
    {
        public ProjectIdentity Resolve(string path) => new(path, caseSensitive: true);
    }

    // Paths only address the in-memory store; nothing is created on disk.
    public static string Folder => (OperatingSystem.IsWindows() ? @"C:\" : "/") + HelpScenes.Local("Projekte", "Projects");
    private readonly MemoryStore _files = new();
    public IProjectFileStore Files => _files;
    public UserSettings Settings { get; }
    public LibraryFolder ExampleFolder() => new(_files,
        OperatingSystem.IsWindows() ? @"C:\Users\User\SpanDraft\Libraries" : "/Users/User/SpanDraft/Libraries", Folder);

    public Stage(UserSettings settings, IReadOnlyList<(string File, DateTimeOffset LastUsed)>? recents = null,
        IRecoveryStorage? recovery = null, UserSectionLibrary? sections = null)
    {
        if (sections is not null)
            _files.Data[System.IO.Path.Combine(Folder, ".spandraft", "sections.json")] = SectionLibraryCodec.Serialize(sections);
        if (recents is not null)
            _files.Data[RecentsPath] = RecentProjectsCodec.Serialize(recents.Select(r => new RecentProjectEntry(Path(r.File), r.LastUsed)).ToArray());
        Settings = settings;
        Host = new DesktopApplicationHost(Startup(settings, _files, recovery));
        // Recovery data is written at once instead of after the usual pause, so a scene can show it.
        Host.RecoveryDelay = static (_, _) => Task.CompletedTask;
        Wait(Host.InitializeServicesAsync());
    }

    private static string RecentsPath { get; } = System.IO.Path.Combine(Folder, ".spandraft", "recents.json");

    public static DesktopStartupContext Startup(UserSettings settings, IProjectFileStore? store = null, IRecoveryStorage? recovery = null)
    {
        var files = store ?? new MemoryStore();
        string At(string name) => System.IO.Path.Combine(Folder, ".spandraft", name);
        return new DesktopStartupContext(files, new LocalSettingsStore(files, At("settings.json")), settings)
        {
            ProjectIdentities = new Identities(),
            UserNameProvider = static () => null,
            StateStores = new(recovery ?? new InMemoryRecoveryStorage(), new(files, At("materials.json")), new(files, At("sections.json")),
                new(files, At("recents.json")))
        };
    }

    public DesktopApplicationHost Host { get; }
    public MainWindow Window { get; private set; } = null!;
    public MainWindowViewModel Main => (MainWindowViewModel)Window.DataContext!;
    public EditorViewModel Editor => Main.Editor ?? throw new InvalidOperationException("No project is open.");

    public void Show(int width, int height)
    {
        Window = (MainWindow)Host.Workspaces.CreateInitial().Window;
        // Sketches and dialogs use a narrower editor than the window's minimum; the editor draws the same at any width.
        Window.MinWidth = Math.Min(Window.MinWidth, width);
        Window.MinHeight = Math.Min(Window.MinHeight, height);
        Window.Width = width;
        Window.Height = height;
        Window.Show();
        Wait(Window.Initialization);
        Pump();
    }

    public void Close() => Window.Close();

    public string Path(string name) => System.IO.Path.Combine(Folder, name);

    public async Task Open(ProjectState state, string fileName)
    {
        string path = Path(fileName);
        await _files.WriteAtomicAsync(path, ProjectFileCodec.Serialize(state));
        if (!await Main.OpenAsync(path)) throw new InvalidOperationException($"Cannot open {fileName}.");
        Pump();
    }

    /// <summary>The control a screen reader announces with this name, as the toolbar buttons are identified.</summary>
    public Control Named(string automationName) =>
        Window.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.IsEffectivelyVisible
            && Avalonia.Automation.AutomationProperties.GetName(c) == automationName)
        ?? throw new InvalidOperationException($"Control {automationName} not found.");

    public T Find<T>(string name) where T : Control =>
        Window.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name && c.IsEffectivelyVisible)
        ?? throw new InvalidOperationException($"Control {name} not found.");

    public Rect BoundsOf(Visual visual)
    {
        var origin = visual.TranslatePoint(new Point(0, 0), Window) ?? throw new InvalidOperationException("Control is not in the window.");
        return new Rect(origin, visual.Bounds.Size);
    }

    public Point Center(Visual visual) => BoundsOf(visual).Center;

    /// <summary>A point inside a control, as fractions of its width and height.</summary>
    public Point At(Visual visual, double x, double y)
    {
        var bounds = BoundsOf(visual);
        return new Point(bounds.X + bounds.Width * x, bounds.Y + bounds.Height * y);
    }

    public void Pump()
    {
        for (int i = 0; i < 30; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    public void Wait(Task task)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!task.IsCompleted)
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("A help scene did not finish.");
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Thread.Sleep(1);
        }
        task.GetAwaiter().GetResult();
    }
}
