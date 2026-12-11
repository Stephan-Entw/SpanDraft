using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Reporting.Notation;
using Avalonia.VisualTree;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// The columns of one overview table. Every column has a role, and the role decides how it behaves:
/// <list type="bullet">
/// <item><b>N</b>, the name: as wide as its widest measured name or its heading. Only when that width does not fit
/// beside the minimum content widths of the other columns does it shrink; a name is then shortened with an ellipsis
/// and named in full by its tooltip.</item>
/// <item><b>T</b>, the text: left-aligned right after the name. It takes all the width the other columns leave, so the
/// row stays calm however long its words are, and it wraps by words only when the row is too narrow.</item>
/// <item><b>V</b>, a value: right-aligned. In a table without a text column the values share the free width equally,
/// so several value columns are equally wide.</item>
/// </list>
/// A column has a natural width, without line breaks, and a minimum content width: the wrapping column's widest
/// unbreakable fragment, every other column's natural width. See <see cref="Allocate"/> for the order of allocation.
/// Neighbouring columns are <see cref="Gap"/> apart. The first column starts at the table's left edge and the last one
/// ends at its right edge. Tables are laid out independently.
/// </summary>
public sealed class OverviewTableScope : AvaloniaObject
{
    public const double Gap = 12;

    public static readonly StyledProperty<string> RolesProperty = AvaloniaProperty.Register<OverviewTableScope, string>(nameof(Roles), "NTV");
    public static readonly StyledProperty<int> WrapColumnProperty = AvaloniaProperty.Register<OverviewTableScope, int>(nameof(WrapColumn), -1);

    private readonly HashSet<OverviewTableRow> _rows = [];
    private readonly Dictionary<OverviewTableRow, (double[] Natural, double[] Minimum, bool IsHeader, double Wrapped)> _data = [];

    /// <summary>One role per column: "N" name, "T" text, "V" value.</summary>
    public string Roles { get => GetValue(RolesProperty); set => SetValue(RolesProperty, value); }

    /// <summary>The column that may wrap when the row is too narrow; -1 for none.</summary>
    public int WrapColumn { get => GetValue(WrapColumnProperty); set => SetValue(WrapColumnProperty, value); }

    internal int Count => Roles.Length;
    internal double[] Widths { get; private set; } = [];
    internal double[] Lefts { get; private set; } = [];

    /// <summary>The widest the wrapping column may become in the current table width.</summary>
    internal double WrapLimit { get; private set; } = double.PositiveInfinity;

    internal bool IsRightAligned(int column) => Roles[column] == 'V';

    internal void Attach(OverviewTableRow row) => _rows.Add(row);

    internal void Detach(OverviewTableRow row)
    {
        _rows.Remove(row);
        if (_data.Remove(row)) InvalidateRows(null);
    }

    /// <summary>True while even the minimum content widths do not fit and cells are shortened explicitly.</summary>
    internal bool IsOverflow { get; private set; }

    /// <summary>Records a row's measured cell widths and re-lays out the other rows if the columns change.</summary>
    internal void Report(OverviewTableRow row, double[] natural, double[] minimum, bool isHeader, double wrapped, double width)
    {
        _data[row] = (natural, minimum, isHeader, wrapped);
        int n = Count;
        var natur = new double[n];
        var least = new double[n];
        // Columns have whole-pixel widths, so every gap stays exactly one gap wide after layout rounding; a measured
        // width rounds up, so no text is cut.
        foreach (var (cells, minimums, _, _) in _data.Values)
            for (int c = 0; c < n; c++)
            {
                if (c < cells.Length) natur[c] = Math.Max(natur[c], Math.Ceiling(cells[c]));
                if (c < minimums.Length) least[c] = Math.Max(least[c], Math.Ceiling(minimums[c]));
            }
        var layout = Allocate(Roles, WrapColumn, width, natur, least, _data.Values.Select(d => d.Wrapped).DefaultIfEmpty(0).Max());
        WrapLimit = layout.WrapLimit;
        IsOverflow = layout.IsOverflow;
        if (layout.Widths.SequenceEqual(Widths) && layout.Lefts.SequenceEqual(Lefts)) return;
        Widths = layout.Widths; Lefts = layout.Lefts;
        InvalidateRows(row);
    }

    /// <summary>The column widths and left edges of one table.</summary>
    internal readonly record struct ColumnLayout(double[] Widths, double[] Lefts, double WrapLimit, bool IsOverflow);

    /// <summary>
    /// Allocates the columns of a table <paramref name="width"/> wide, in this order: the gaps; the minimum content
    /// widths of the text and value columns (what they need with every permitted line break); the measured name width;
    /// the rest by the text and value rules. A wrapping column wraps before a name is shortened, and a name is
    /// shortened only when it does not fit beside those minimums. When even the minimums do not fit, the columns share
    /// the width in proportion to what they need and the cells are shortened explicitly. Every width and left edge is
    /// a whole nonnegative number, and the last column ends inside <paramref name="width"/>.
    /// </summary>
    internal static ColumnLayout Allocate(string roles, int wrapColumn, double width, double[] natural, double[] minimum, double wrapped)
    {
        int n = roles.Length;
        width = double.IsFinite(width) ? Math.Max(0, Math.Floor(width)) : 0;
        // The ordinary gap; only a row narrower than its gaps closes them, for this exceptional layout alone.
        double gap = n > 1 ? Math.Min(Gap, Math.Floor(width / (n - 1))) : 0;
        double available = Math.Max(0, width - gap * (n - 1));
        var widths = new double[n];
        var names = Enumerable.Range(0, n).Where(c => roles[c] == 'N').ToArray();
        var others = Enumerable.Range(0, n).Where(c => roles[c] != 'N').ToArray();
        // A wrapping column needs its widest unbreakable fragment, every other column its natural width.
        double Least(int c) => c == wrapColumn ? Math.Min(minimum[c], natural[c]) : natural[c];
        double required = others.Sum(Least);
        double preferred = names.Sum(c => natural[c]);
        double wrapLimit = double.PositiveInfinity;
        bool overflow = required > available;
        if (overflow)
        {
            // Nothing fits complete: every column gets its share of what all of them need, the name its preferred width.
            double total = required + preferred;
            double nameShare = total > 0 ? Math.Floor(available * preferred / total) : 0;
            Share(names, nameShare, c => natural[c]);
            Share(others, available - widths.Sum(), Least);
            if (wrapColumn >= 0 && wrapColumn < n) wrapLimit = widths[wrapColumn];
        }
        else
        {
            Share(names, Math.Min(preferred, available - required), c => natural[c]);
            double free = available - widths.Sum();
            int text = roles.IndexOf('T');
            var values = others.Where(c => roles[c] == 'V').ToArray();
            if (text >= 0)
            {
                // The values keep their natural widths; the text takes the rest of the row.
                foreach (int c in values) widths[c] = natural[c];
                widths[text] = Math.Max(0, free - values.Sum(c => widths[c]));
                if (text == wrapColumn) wrapLimit = widths[text];
            }
            else if (values.Length > 0)
            {
                int wrap = Array.IndexOf(values, wrapColumn) >= 0 ? wrapColumn : -1;
                double rest = values.Where(c => c != wrap).Sum(c => natural[c]);
                if (wrap >= 0 && rest + natural[wrap] > free)
                {
                    // Too narrow for every value in one line: the wrapping value wraps into the width the others leave.
                    wrapLimit = Math.Max(0, free - rest);
                    foreach (int c in values) widths[c] = natural[c];
                    widths[wrap] = Math.Min(wrapLimit, Math.Max(Math.Ceiling(Math.Max(wrapped, 0)), minimum[wrap]));
                    double slack = free - values.Sum(c => widths[c]);
                    if (slack > 0) widths[values[^1]] += slack;
                }
                else
                {
                    // Equal shares; a value wider than its share keeps its width and the others share what is left.
                    var open = values.ToList();
                    double left = free;
                    bool settled;
                    do
                    {
                        settled = true;
                        double share = left / open.Count;
                        foreach (int c in open.ToArray())
                        {
                            if (natural[c] <= share) continue;
                            widths[c] = natural[c]; left -= natural[c]; open.Remove(c); settled = false;
                        }
                    } while (!settled && open.Count > 0);
                    // Whole pixels: the shares are equal, and the pixels left over go one each to the last columns.
                    foreach (int c in open) widths[c] = Math.Max(0, Math.Floor(left / open.Count));
                    int extra = (int)Math.Max(0, Math.Round(left - open.Sum(c => widths[c])));
                    for (int i = 0; i < extra && i < open.Count; i++) widths[open[^(i + 1)]] += 1;
                }
            }
        }
        var lefts = new double[n];
        for (int c = 1; c < n; c++) lefts[c] = lefts[c - 1] + widths[c - 1] + gap;
        return new(widths, lefts, wrapLimit, overflow);

        // Splits whole pixels among the columns in proportion to their need; leftover pixels go one each to the last.
        void Share(int[] columns, double amount, Func<int, double> need)
        {
            amount = Math.Max(0, Math.Floor(amount));
            if (columns.Length == 0) return;
            double total = columns.Sum(need);
            foreach (int c in columns)
                widths[c] = total > 0 ? Math.Floor(amount * need(c) / total) : Math.Floor(amount / columns.Length);
            int extra = (int)(amount - columns.Sum(c => widths[c]));
            for (int i = 0; i < extra; i++) widths[columns[^(1 + i % columns.Length)]] += 1;
        }
    }

    private void InvalidateRows(OverviewTableRow? except)
    {
        foreach (var other in _rows.Where(r => r != except)) other.InvalidateMeasure();
    }
}

/// <summary>
/// One row of an overview table, laid out by its <see cref="OverviewTableScope"/>: cells on <see cref="ColumnProperty"/>
/// in the first line. Detail cells (<see cref="RowProperty"/> 1) start below the main text of their column and run to the
/// row's right edge; they never widen a column.
/// </summary>
public sealed class OverviewTableRow : Panel
{
    public static readonly AttachedProperty<OverviewTableScope?> ScopeProperty =
        AvaloniaProperty.RegisterAttached<OverviewTableRow, Control, OverviewTableScope?>("Scope", inherits: true);
    public static readonly AttachedProperty<int> ColumnProperty = AvaloniaProperty.RegisterAttached<OverviewTableRow, Control, int>("Column");
    public static readonly AttachedProperty<int> RowProperty = AvaloniaProperty.RegisterAttached<OverviewTableRow, Control, int>("Row");
    public static readonly StyledProperty<bool> IsHeaderProperty = AvaloniaProperty.Register<OverviewTableRow, bool>(nameof(IsHeader));

    public static OverviewTableScope? GetScope(Control control) => control.GetValue(ScopeProperty);
    public static void SetScope(Control control, OverviewTableScope? value) => control.SetValue(ScopeProperty, value);
    public static int GetColumn(Control control) => control.GetValue(ColumnProperty);
    public static void SetColumn(Control control, int value) => control.SetValue(ColumnProperty, value);
    public static int GetRow(Control control) => control.GetValue(RowProperty);
    public static void SetRow(Control control, int value) => control.SetValue(RowProperty, value);

    /// <summary>The heading row of a table: it names the columns and their units, and it is part of their widths.</summary>
    public bool IsHeader { get => GetValue(IsHeaderProperty); set => SetValue(IsHeaderProperty, value); }

    private OverviewTableScope? _scope;
    private double _lineHeight;
    private double _detailTop;

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _scope?.Detach(this);
        _scope = null;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var scope = GetScope(this) ?? throw new InvalidOperationException("An overview table row needs a table scope.");
        if (!ReferenceEquals(scope, _scope)) { _scope?.Detach(this); _scope = scope; scope.Attach(this); }
        int n = scope.Count;
        var cells = Children.Where(c => c.IsVisible).ToArray();
        // An unconstrained measure (never the case inside the overview) keeps the last columns.
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width
            : scope.Widths.Length == n && n > 0 ? scope.Lefts[^1] + scope.Widths[^1] : 0;
        if (double.IsFinite(availableSize.Width))
        {
            var natural = new double[n];
            var minimum = new double[n];
            foreach (var cell in cells.Where(c => GetRow(c) == 0))
            {
                cell.Measure(Size.Infinity);
                int column = Column(cell, n);
                natural[column] = Math.Max(natural[column], cell.DesiredSize.Width);
                // Only the wrapping column of a data row may use its line breaks; a heading keeps one line.
                double least = !IsHeader && column == scope.WrapColumn && cell is TextBlock text
                    ? Math.Min(cell.DesiredSize.Width, MinimumContentWidth(text)) : cell.DesiredSize.Width;
                minimum[column] = Math.Max(minimum[column], least);
            }
            // The wrapped width depends on the limit, which depends on the other columns; two rounds settle it.
            for (int round = 0; round < 2; round++)
            {
                double limit = scope.WrapLimit, wrapped = 0;
                if (!IsHeader)
                    foreach (var cell in cells.Where(c => Column(c, n) == scope.WrapColumn && GetRow(c) == 0))
                    {
                        cell.Measure(new Size(limit, double.PositiveInfinity));
                        wrapped = Math.Max(wrapped, cell.DesiredSize.Width);
                    }
                scope.Report(this, natural, minimum, IsHeader, wrapped, width);
                if (scope.WrapLimit.Equals(limit)) break;
            }
        }
        // The detail lines hang below the main text of the column they sit in.
        int detailColumn = cells.Where(c => GetRow(c) != 0).Select(c => Column(c, n)).DefaultIfEmpty(1).First();
        double first = 0, main = 0, details = 0;
        bool laidOut = scope.Widths.Length == n && scope.Lefts.Length == n;
        foreach (var cell in cells)
        {
            int column = Column(cell, n);
            bool shorten = false;
            if (laidOut && GetRow(cell) == 0 && cell is TextBlock block && cell is not OverviewEntityName)
            {
                shorten = (scope.Roles[column] == 'N' || scope.IsOverflow)
                    && Math.Ceiling(NaturalWidth(block)) > scope.Widths[column];
                Shorten(block, shorten);
            }
            // Cells measure at their column width, so only the wrapping column wraps; headings keep one line unless
            // the table is too narrow even for them. A detail line starts at its column and runs to the row's right
            // edge: it never widens a column and never gets a negative width.
            double cellWidth = !laidOut || IsHeader && !scope.IsOverflow && !shorten ? double.PositiveInfinity
                : GetRow(cell) == 0 ? scope.Widths[column] : Math.Max(0, width - scope.Lefts[column]);
            cell.Measure(new Size(cellWidth, double.PositiveInfinity));
            if (GetRow(cell) == 0)
            {
                first = Math.Max(first, cell.DesiredSize.Height);
                // The main text of the detail column is centred in the first line.
                if (column == detailColumn) main = Math.Max(main, cell.DesiredSize.Height);
            }
            else details = Math.Max(details, cell.DesiredSize.Height);
        }
        _lineHeight = Math.Max(first, MinHeight);
        // Detail lines start where the main text ends: below the centred text of the first line, or below all of its lines.
        _detailTop = details > 0 ? (_lineHeight + main) / 2 : _lineHeight;
        return new Size(width, details > 0 ? _detailTop + details : _lineHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_scope is not { } scope || scope.Widths.Length != scope.Count) return finalSize;
        foreach (var cell in Children.Where(c => c.IsVisible))
        {
            int column = Column(cell, scope.Count);
            double columnWidth = scope.Widths[column];
            if (GetRow(cell) != 0)
            {
                // A detail line starts below the main text, at its column's left edge, and runs to the row's right edge.
                double left = scope.Lefts[column];
                cell.Arrange(new Rect(left, _detailTop, Math.Max(0, finalSize.Width - left), cell.DesiredSize.Height));
                continue;
            }
            cell.Arrange(new Rect(scope.Lefts[column], 0, columnWidth, _lineHeight));
        }
        return finalSize;
    }

    private static int Column(Control cell, int count) => Math.Clamp(GetColumn(cell), 0, count - 1);

    /// <summary>The overrides of a cell this row shortened; disposing them returns the cell to its own style.</summary>
    private sealed class Shortening(IDisposable wrapping, IDisposable trimming, IDisposable tooltip, string? text)
    {
        public IDisposable Wrapping { get; } = wrapping;
        public IDisposable Trimming { get; } = trimming;
        public IDisposable Tooltip { get; set; } = tooltip;
        public string? Text { get; set; } = text;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock, Shortening> Shortened = new();

    private static double NaturalWidth(TextBlock block)
    {
        block.Measure(Size.Infinity);
        return block.DesiredSize.Width;
    }

    /// <summary>
    /// A value that cannot be shown complete in an overflowing table ends in an explicit ellipsis and names itself
    /// in full in its tooltip. The overrides sit above the cell's own values and styles, so once the table is wide
    /// enough again removing them restores exactly what the cell had before.
    /// </summary>
    private static void Shorten(TextBlock block, bool shorten)
    {
        bool shortened = Shortened.TryGetValue(block, out var state);
        if (shorten)
        {
            string? full = Plain(block.Text ?? block.Inlines?.Text);
            if (shortened)
            {
                if (state!.Text == full) return;
                state.Tooltip.Dispose();
                state.Tooltip = block.SetValue(ToolTip.TipProperty, (object?)full, BindingPriority.Animation)!;
                state.Text = full;
                return;
            }
            Shortened.Add(block, new Shortening(
                block.SetValue(TextBlock.TextWrappingProperty, TextWrapping.NoWrap, BindingPriority.Animation)!,
                block.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis, BindingPriority.Animation)!,
                block.SetValue(ToolTip.TipProperty, (object?)full, BindingPriority.Animation)!, full));
        }
        else if (shortened)
        {
            Shortened.Remove(block);
            state!.Wrapping.Dispose();
            state.Trimming.Dispose();
            state.Tooltip.Dispose();
        }
    }

    private static string? Plain(string? text) => text?.Replace(TechnicalLineBreaks.WordJoiner.ToString(), "")
        .Replace(TechnicalLineBreaks.NoBreakSpace, ' ');

    /// <summary>
    /// The width a cell needs with every line break its text permits: its widest unbreakable fragment, shaped with
    /// the cell's own font and technical exponents. The no-break spaces and word joiners of
    /// <see cref="TechnicalLineBreaks"/> keep numbers, units and exponents together.
    /// </summary>
    internal static double MinimumContentWidth(TextBlock block)
    {
        string? text = block.Text ?? block.Inlines?.Text;
        if (string.IsNullOrEmpty(text)) return 0;
        var typeface = new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch);
        const double narrowest = 1;
        using var layout = block is TechnicalTextBlock && TechnicalText.HasExponents(text)
            ? SchematicText.Format((TechnicalText)text, typeface, block.FontSize, null, narrowest, TextAlignment.Left,
                TextWrapping.WrapWithOverflow)
            : new TextLayout(text, typeface, block.FontSize, null, TextAlignment.Left, TextWrapping.WrapWithOverflow,
                maxWidth: narrowest);
        return layout.TextLines.Select(line => line.Width).DefaultIfEmpty(0).Max();
    }
}
