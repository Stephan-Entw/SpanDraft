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
    public const double ValueColumnWidth = 78, UnitColumnWidth = 48, RowHeight = 22;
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
        var area = new Grid { ColumnDefinitions = new("*,156,48"), Height = 34 };
        area.Children.Add(Label(view.AreaLabel, primary: true));
        area.Children.Add(Cell(view.Area, 1));
        area.Children.Add(Unit(view.AreaUnit, 2));
        root.Children.Add(area);
        root.Children.Add(Line(bottomMargin: 2));
        for (int index = 0; index < view.Blocks.Count; index++)
        {
            if (index > 0) root.Children.Add(Line(4));
            root.Children.Add(BlockGrid(view.Blocks[index]));
        }
        return root;
    }

    private Control BlockGrid(PropertyBlockView block)
    {
        int columns = block.Headers.Count;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new(1, GridUnitType.Star));
        for (int i = 0; i < columns; i++) grid.ColumnDefinitions.Add(new(ValueColumnWidth, GridUnitType.Pixel));
        grid.ColumnDefinitions.Add(new(UnitColumnWidth, GridUnitType.Pixel));
        int unitColumn = columns + 1, row = 0;
        void Add(Control control, int r, int c, int span = 1)
        {
            Grid.SetRow(control, r); Grid.SetColumn(control, c); Grid.SetColumnSpan(control, span);
            grid.Children.Add(control);
        }
        grid.RowDefinitions.Add(new(26, GridUnitType.Pixel));
        if (block.Caption is { } caption)
            Add(Text(caption, 12, FontWeight.Medium, "TextSecondary"), row, 0);
        for (int c = 0; c < columns; c++)
        {
            var header = Technical(block.Headers[c], 14, "TextPrimary");
            header.HorizontalAlignment = HorizontalAlignment.Right; header.FontStyle = FontStyle.Italic;
            Add(header, row, c + 1);
        }
        row++;
        foreach (var data in block.Rows)
        {
            grid.RowDefinitions.Add(new(RowHeight, GridUnitType.Pixel));
            var label = Technical(data.Label, double.NaN, "TextSecondary");
            Add(label, row, 0);
            if (data.Spans)
                Add(Value(data.Cells[0]), row, 1, columns);
            else
                for (int c = 0; c < data.Cells.Count; c++) Add(Value(data.Cells[c]), row, c + 1);
            Add(Technical(data.Unit, 13, "TextSecondary", new(5, 0, 0, 0)), row, unitColumn);
            row++;
        }
        return grid;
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

internal static class SectionPropertiesTableExtensions
{
    internal static Border WithBackground(this Border border, Control owner, string brush)
    {
        border.Bind(Border.BackgroundProperty, owner.GetResourceObservable(brush));
        return border;
    }
}
