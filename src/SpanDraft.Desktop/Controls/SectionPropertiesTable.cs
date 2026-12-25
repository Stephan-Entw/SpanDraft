using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SpanDraft.Desktop.Sections;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// The section value table of the library detail pane (reference V1–V3): area above a line, then one table per axis block
/// with italic axis names, right-aligned numbers and one unit column. It only presents a <see cref="SectionPropertiesView"/>.
/// </summary>
public sealed class SectionPropertiesTable : ContentControl
{
    public const double ValueColumnWidth = 78, UnitColumnWidth = 48, RowHeight = 22, HeaderHeight = 26;
    public static readonly StyledProperty<SectionPropertiesView?> ViewProperty =
        AvaloniaProperty.Register<SectionPropertiesTable, SectionPropertiesView?>(nameof(View));
    public SectionPropertiesView? View { get => GetValue(ViewProperty); set => SetValue(ViewProperty, value); }

    static SectionPropertiesTable() => ViewProperty.Changed.AddClassHandler<SectionPropertiesTable>((table, _) => table.Rebuild());

    private void Rebuild()
    {
        Content = View is null ? null : Build(View);
    }

    private Control Build(SectionPropertiesView view)
    {
        var root = new StackPanel { Spacing = 4 };
        var area = new Grid { ColumnDefinitions = new("*,Auto,48"), Height = 34 };
        area.Children.Add(Label(view.AreaLabel, primary: true));
        area.Children.Add(Cell(view.Area, 1));
        area.Children.Add(Unit(view.AreaUnit, 2));
        root.Children.Add(area);
        root.Children.Add(Line(bottomMargin: 2));
        for (int index = 0; index < view.Blocks.Count; index++)
        {
            if (index > 0) root.Children.Add(Line(4));
            root.Children.Add(BlockTable(view.Blocks[index]));
        }
        return root;
    }

    private Control BlockTable(PropertyBlockView block)
    {
        var table = new SectionPropertyBlockPanel(block.Headers.Count);
        var headers = block.Headers.Select(text =>
        {
            var header = Technical(text, 14, "TextPrimary");
            header.HorizontalAlignment = HorizontalAlignment.Right; header.FontStyle = FontStyle.Italic;
            return header;
        });
        table.Add(block.Caption is { } caption ? Text(caption, 12, FontWeight.Medium, "TextSecondary") : null, headers, null, HeaderHeight);
        foreach (var data in block.Rows)
            table.Add(Technical(data.Label, double.NaN, "TextSecondary"), data.Cells.Select(Value),
                Technical(data.Unit, 13, "TextSecondary", new(5, 0, 0, 0)), RowHeight);
        return table;
    }

    private TextBlock Value(string text)
    {
        var block = Text(text, double.NaN, FontWeight.Normal, "TextPrimary");
        block.HorizontalAlignment = HorizontalAlignment.Right;
        return block;
    }

    private TextBlock Label(TechnicalText text, bool primary) =>
        Technical(text, double.NaN, primary ? "TextPrimary" : "TextSecondary");

    private TextBlock Cell(string text, int column)
    {
        var block = Value(text); Grid.SetColumn(block, column); return block;
    }

    private TextBlock Unit(string text, int column)
    {
        var block = Technical(text, 13, "TextSecondary", new(8, 0, 0, 0)); Grid.SetColumn(block, column); return block;
    }

    private TextBlock Technical(TechnicalText text, double size, string brush, Thickness? margin = null)
    {
        var block = Text("", size, FontWeight.Normal, brush);
        if (margin is { } m) block.Margin = m;
        TechnicalTextPresenter.SetContent(block, text);
        return block;
    }

    private TextBlock Text(string text, double size, FontWeight weight, string brush)
    {
        var block = new TextBlock { Text = text, FontWeight = weight, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap };
        if (!double.IsNaN(size)) block.FontSize = size;
        block.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable(brush));
        return block;
    }

    private Border Line(double bottomMargin) => new Border { Height = 1, Margin = new(0, 2, 0, bottomMargin) }.WithBackground(this, "Border");
}

/// <summary>
/// The rows of one axis block. A number is never cut and no label runs into it: the value columns are equally wide and grow
/// with the widest number. If a label needs the space beside them, they move closer together, and only a label that still
/// does not fit stands on a line of its own above its numbers.
/// </summary>
internal sealed class SectionPropertyBlockPanel(int columns) : Panel
{
    private const double Gap = 10;
    private readonly List<(TextBlock? Label, TextBlock[] Cells, TextBlock? Unit, double Height)> rows = [];

    /// <param name="cells">One for each value column, or a single one that uses all of them.</param>
    internal void Add(TextBlock? label, IEnumerable<TextBlock> cells, TextBlock? unit, double height)
    {
        TextBlock[] numbers = [.. cells];
        rows.Add((label, numbers, unit, height));
        foreach (var child in new[] { label, unit }.OfType<TextBlock>().Concat(numbers)) Children.Add(child);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children) child.Measure(Size.Infinity);
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width
            : rows.Max(row => row.Label?.DesiredSize.Width ?? 0) + columns * Math.Max(SectionPropertiesTable.ValueColumnWidth, Closest) + SectionPropertiesTable.UnitColumnWidth;
        double column = ColumnWidth(width);
        return new(width, rows.Sum(row => row.Height * (Collides(row.Label, row.Cells, width, column) ? 2 : 1)));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double unitAt = finalSize.Width - SectionPropertiesTable.UnitColumnWidth, column = ColumnWidth(finalSize.Width), y = 0;
        foreach (var (label, cells, unit, height) in rows)
        {
            label?.Arrange(new(0, y, label.DesiredSize.Width, height));
            if (Collides(label, cells, finalSize.Width, column)) y += height;
            double cellWidth = columns * column / cells.Length;
            for (int i = 0; i < cells.Length; i++)
                cells[i].Arrange(new(unitAt - (cells.Length - i) * cellWidth, y, cellWidth, height));
            unit?.Arrange(new(unitAt, y, SectionPropertiesTable.UnitColumnWidth, height));
            y += height;
        }
        return finalSize;
    }

    private double Closest => rows.Max(row => row.Cells.Max(cell => cell.DesiredSize.Width + Gap) * row.Cells.Length / columns);

    private double ColumnWidth(double width)
    {
        double usual = Math.Max(SectionPropertiesTable.ValueColumnWidth, Closest);
        return rows.Any(row => Collides(row.Label, row.Cells, width, usual)) ? Closest : usual;
    }

    // Labels may use the empty part of the first value column.
    private bool Collides(TextBlock? label, TextBlock[] cells, double width, double column) => label is not null &&
        label.DesiredSize.Width + Gap > width - SectionPropertiesTable.UnitColumnWidth - (cells.Length - 1) * column - cells[0].DesiredSize.Width;
}

internal static class SectionPropertiesTableExtensions
{
    internal static Border WithBackground(this Border border, Control owner, string brush)
    {
        border.Bind(Border.BackgroundProperty, owner.GetResourceObservable(brush));
        return border;
    }
}
