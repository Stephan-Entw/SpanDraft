using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using SpanDraft.Desktop;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Import;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>The import window with a drawing of lines, operated with the pointer, the keys and its buttons.</summary>
internal sealed class CadImportDrawing : IDisposable
{
    private readonly DesktopControlEnvironment environment = new();
    private readonly UiCultureScope culture;
    private readonly double origin;
    private readonly Pointer mouse = new(1, PointerType.Mouse, true);

    /// <param name="lines">Lines as "x1 y1 x2 y2|…" in mm.</param>
    /// <param name="raw">Further entities as DXF groups separated by "|".</param>
    /// <param name="paper">Lines in the paper space.</param>
    /// <param name="language">The language of the window and its numbers.</param>
    internal CadImportDrawing(string lines, double origin = 0, string? circle = null, string raw = "", string? paper = null, string language = "de-DE")
    {
        culture = new(language);
        this.origin = origin;
        Window = new CadImportPreviewWindow();
        Window.Show();
        Load(lines, circle, raw, paper);
    }

    internal CadImportPreviewWindow Window { get; }
    internal CadImportWorkspaceViewModel Model => Window.Model;
    internal CadPreviewCanvas Canvas => Named<CadPreviewCanvas>("DrawingCanvas");
    /// <summary>The area of the verified section in mm², or NaN without one.</summary>
    internal double Area => Model.Section?.GeometryProperties.Area.SquareMillimeters ?? double.NaN;
    internal ImportEntityId Entity(int line) => Model.Geometry!.Strokes[line].Entity;

    internal void Load(string lines, string? circle = null, string raw = "", string? paper = null)
    {
        Complete(Open(lines, circle, raw, paper));
        Relayout();
    }

    /// <summary>Starts to open another drawing.</summary>
    internal Task Open(string lines, string? circle = null, string raw = "", string? paper = null)
    {
        string At(string value) => (double.Parse(value, CultureInfo.InvariantCulture) + origin).ToString("R", CultureInfo.InvariantCulture);
        var text = new StringBuilder("0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|");
        int id = 0x100;
        if (paper is not null)
        {
            text.Append("0|SECTION|2|TABLES|0|TABLE|2|BLOCK_RECORD|5|1|100|AcDbSymbolTable|70|2");
            foreach (var (name, handle) in new[] { ("*Model_Space", "1F"), ("*Paper_Space", "1B") })
                text.Append(CultureInfo.InvariantCulture, $"|0|BLOCK_RECORD|5|{handle}|330|1|100|AcDbSymbolTableRecord|100|AcDbBlockTableRecord|2|{name}");
            text.Append("|0|ENDTAB|0|ENDSEC|0|SECTION|2|BLOCKS|0|BLOCK|5|1C|330|1B|100|AcDbEntity|67|1|8|0|100|AcDbBlockBegin|2|*Paper_Space|70|0|10|0|20|0|30|0|3|*Paper_Space|1||");
            Lines(paper);
            text.Append("0|ENDBLK|5|1D|330|1B|100|AcDbEntity|67|1|8|0|100|AcDbBlockEnd|0|ENDSEC|");
        }
        text.Append("0|SECTION|2|ENTITIES|");
        Lines(lines);
        if (circle?.Split(' ') is [var x, var y, var radius])
            text.Append(CultureInfo.InvariantCulture, $"0|CIRCLE|5|{id:X}|100|AcDbEntity|8|0|100|AcDbCircle|10|{At(x)}|20|{At(y)}|30|0|40|{radius}|");
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes((text + raw + "0|ENDSEC|0|EOF|").Replace('|', '\n')));
        return Window.LoadDrawingAsync(CadReaders.CreateDefault().Read(stream, CadFormat.Dxf, TestContext.Current.CancellationToken));

        void Lines(string all)
        {
            foreach (string line in all.Split('|'))
                if (line.Split(' ') is [var x1, var y1, var x2, var y2])
                    text.Append(CultureInfo.InvariantCulture, $"0|LINE|5|{id++:X}|100|AcDbEntity|8|0|100|AcDbLine|10|{At(x1)}|20|{At(y1)}|30|0|11|{At(x2)}|21|{At(y2)}|31|0|");
        }
    }

    internal void Tolerances(string connection, string contour)
    {
        Model.ConnectionToleranceText = connection;
        Model.ContourToleranceText = contour;
    }

    /// <summary>Selects the whole drawing and prepares it.</summary>
    internal void Prepare()
    {
        Model.SetSelection(Model.Geometry!.Strokes.Select(stroke => stroke.Entity));
        Complete(Window.PrepareAsync());
        Relayout();
    }

    internal T Named<T>(string name) where T : Control =>
        Assert.Single(Window.GetLogicalDescendants().OfType<T>(), control => control.Name == name);

    /// <summary>Presses a button, or chooses an entry of the menu by its name.</summary>
    internal void Press(string name)
    {
        var control = Window.GetLogicalDescendants().OfType<Control>().Single(control => control.Name == name);
        // An entry of a closed menu is only as enabled as its command.
        Assert.True(control is MenuItem ? control.IsEnabled : control.IsEffectivelyEnabled, name);
        var (command, parameter) = control is MenuItem item ? (item.Command, item.CommandParameter) : (((Button)control).Command, ((Button)control).CommandParameter);
        Assert.True(command!.CanExecute(parameter), name);
        command.Execute(parameter);
    }

    internal void Key(Key key, KeyModifiers modifiers) =>
        Canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });

    // Positions are given in the drawing, with a deviation in pixels. They are where the drawing is shown, however it is turned.
    private Point Screen(double x, double y, double dx, double dy) =>
        Canvas.TranslatePoint(Canvas.Screen(new(x + origin, y + origin)) + new Vector(dx, dy), Window)!.Value;

    internal void Move(double x, double y, double dx = 0, double dy = 0, KeyModifiers modifiers = KeyModifiers.None) =>
        Canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, Canvas, mouse, Window, Screen(x, y, dx, dy), 0,
            new PointerPointProperties(), modifiers));

    /// <summary>Moves to a position of the canvas itself.</summary>
    internal void MoveTo(Point at) => Canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, Canvas, mouse, Window,
        Canvas.TranslatePoint(at, Window)!.Value, 0, new PointerPointProperties(), KeyModifiers.None));

    internal void Leave() => Canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerExitedEvent, Canvas, mouse, Window, default, 0,
        new PointerPointProperties(), KeyModifiers.None));

    internal void Pointer(double x, double y, bool press, double dx = 0, double dy = 0, MouseButton button = MouseButton.Left)
    {
        bool left = button == MouseButton.Left;
        var at = Screen(x, y, dx, dy);
        if (press)
            Canvas.RaiseEvent(new PointerPressedEventArgs(Canvas, mouse, Window, at, 0,
                new PointerPointProperties(left ? RawInputModifiers.LeftMouseButton : RawInputModifiers.MiddleMouseButton,
                    left ? PointerUpdateKind.LeftButtonPressed : PointerUpdateKind.MiddleButtonPressed), KeyModifiers.None, 1));
        else
            Canvas.RaiseEvent(new PointerReleasedEventArgs(Canvas, mouse, Window, at, 0,
                new PointerPointProperties(RawInputModifiers.None, left ? PointerUpdateKind.LeftButtonReleased : PointerUpdateKind.MiddleButtonReleased),
                KeyModifiers.None, button));
    }

    internal void Click(double x, double y, double dx = 0, double dy = 0)
    {
        Pointer(x, y, press: true, dx, dy);
        Pointer(x, y, press: false, dx, dy);
    }

    /// <summary>Waits until the drawing contains the last change and the preparation that follows from it is done.</summary>
    internal void Settle()
    {
        Complete(Model.Running);
        Relayout();
    }

    internal void Complete(Task task)
    {
        var clock = Stopwatch.StartNew();
        while (!task.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(5))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Yield();
        }
        Assert.True(task.IsCompletedSuccessfully, task.Exception?.ToString() ?? "The background CAD operation did not complete.");
    }

    internal void Relayout()
    {
        DesktopControlEnvironment.ArrangeSection(Window, 1301, 801);
        DesktopControlEnvironment.ArrangeSection(Window, 1300, 800);
    }

    public void Dispose()
    {
        Window.Close();
        culture.Dispose();
        environment.Dispose();
    }
}
