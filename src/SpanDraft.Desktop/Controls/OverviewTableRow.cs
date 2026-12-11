using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// The columns of one overview table. Every column has a role, and the role decides how it behaves:
/// <list type="bullet">
/// <item><b>N</b>, the name: narrow, as wide as its names or its heading, and never wider than a three-character name.
/// A longer name is shortened with an ellipsis.</item>
/// <item><b>T</b>, the text: left-aligned right after the name. It takes all the width the other columns leave, so the
/// row stays calm however long its words are, and it wraps by words only when the row is too narrow.</item>
/// <item><b>V</b>, a value: right-aligned. In a table without a text column the values share the free width equally,
/// so several value columns are equally wide.</item>
/// </list>
/// Neighbouring columns are <see cref="Gap"/> apart. The first column starts at the table's left edge and the last one
/// ends at its right edge. Tables are laid out independently.
/// </summary>
public sealed class OverviewTableScope : AvaloniaObject
{
    public const double Gap = 12;

    /// <summary>The widest name that is shown in full: three characters of the name's font.</summary>
    public const string NameProbe = "M88";

    public static readonly StyledProperty<string> RolesProperty = AvaloniaProperty.Register<OverviewTableScope, string>(nameof(Roles), "NTV");
    public static readonly StyledProperty<int> WrapColumnProperty = AvaloniaProperty.Register<OverviewTableScope, int>(nameof(WrapColumn), -1);

    private readonly HashSet<OverviewTableRow> _rows = [];
    private readonly Dictionary<OverviewTableRow, (double[] Natural, bool IsHeader, double NameCap, double Wrapped)> _data = [];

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

    /// <summary>Records a row's natural cell widths and re-lays out the other rows if the columns change.</summary>
    internal void Report(OverviewTableRow row, double[] natural, bool isHeader, double nameCap, double wrapped, double width)
    {
        _data[row] = (natural, isHeader, nameCap, wrapped);
        int n = Count;
        var natur = new double[n];
        // Columns have whole-pixel widths, so every gap stays exactly one gap wide after layout rounding; a natural
        // width rounds up, so no text is cut.
        foreach (var (cells, _, _, _) in _data.Values)
            for (int c = 0; c < n && c < cells.Length; c++) natur[c] = Math.Max(natur[c], Math.Ceiling(cells[c]));
        width = Math.Floor(width);
        var widths = new double[n];
        for (int c = 0; c < n; c++)
        {
            if (Roles[c] != 'N') continue;
            // A name column follows its names up to three characters; its heading may make it wider, never narrower.
            var data = _data.Values.Where(d => !d.IsHeader).ToArray();
            double names = data.Select(d => d.Natural.Length > c ? d.Natural[c] : 0).DefaultIfEmpty(0).Max();
            double cap = data.Select(d => d.NameCap).DefaultIfEmpty(double.PositiveInfinity).Max();
            double heading = _data.Values.Where(d => d.IsHeader).Select(d => d.Natural.Length > c ? d.Natural[c] : 0).DefaultIfEmpty(0).Max();
            widths[c] = Math.Ceiling(Math.Max(heading, Math.Min(names, cap)));
        }
        double gaps = Gap * (n - 1);
        double named = widths.Where((_, c) => Roles[c] == 'N').Sum();
        int text = Roles.IndexOf('T');
        var values = Enumerable.Range(0, n).Where(c => Roles[c] == 'V').ToArray();
        WrapLimit = double.PositiveInfinity;
        if (text >= 0)
        {
            // The values keep their natural widths; the text takes the rest of the row.
            foreach (int c in values) widths[c] = natur[c];
            double rest = Math.Max(0, width - named - values.Sum(c => widths[c]) - gaps);
            widths[text] = rest;
            if (text == WrapColumn) WrapLimit = rest;
        }
        else if (values.Length > 0)
        {
            double free = Math.Max(0, width - named - gaps);
            int wrap = Array.IndexOf(values, WrapColumn) >= 0 ? WrapColumn : -1;
            double others = values.Where(c => c != wrap).Sum(c => natur[c]);
            if (wrap >= 0 && others + natur[wrap] > free)
            {
                // Too narrow for every value in one line: the wrapping value wraps into the width the others leave.
                WrapLimit = Math.Max(0, free - others);
                foreach (int c in values) widths[c] = natur[c];
                widths[wrap] = Math.Min(WrapLimit, Math.Ceiling(Math.Max(_data.Values.Max(d => d.Wrapped), 0)));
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
                        if (natur[c] <= share) continue;
                        widths[c] = natur[c]; left -= natur[c]; open.Remove(c); settled = false;
                    }
                } while (!settled && open.Count > 0);
                // Whole pixels: the shares are equal, and the pixels left over go one each to the last columns.
                foreach (int c in open) widths[c] = Math.Max(0, Math.Floor(left / open.Count));
                int extra = (int)Math.Max(0, Math.Round(left - open.Sum(c => widths[c])));
                for (int i = 0; i < extra && i < open.Count; i++) widths[open[^(i + 1)]] += 1;
            }
        }
        var lefts = new double[n];
        for (int c = 1; c < n; c++) lefts[c] = lefts[c - 1] + widths[c - 1] + Gap;
        if (widths.SequenceEqual(Widths) && lefts.SequenceEqual(Lefts)) return;
        Widths = widths; Lefts = lefts;
        InvalidateRows(row);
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
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : scope.Widths.Sum() + OverviewTableScope.Gap * (n - 1);
        if (double.IsFinite(availableSize.Width))
        {
            var natural = new double[n];
            foreach (var cell in cells.Where(c => GetRow(c) == 0))
            {
                cell.Measure(Size.Infinity);
                int column = Column(cell, n);
                natural[column] = Math.Max(natural[column], cell.DesiredSize.Width);
            }
            double cap = IsHeader ? double.PositiveInfinity : NameCap(cells.FirstOrDefault(c => Column(c, n) == 0 && GetRow(c) == 0));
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
                scope.Report(this, natural, IsHeader, cap, wrapped, width);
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
            // Cells measure at their column width, so only the wrapping column wraps; headings keep one line.
            // A detail line starts at its column and runs to the row's right edge: it never widens a column.
            double cellWidth = IsHeader || !laidOut ? double.PositiveInfinity
                : GetRow(cell) == 0 ? scope.Widths[column] : width - scope.Lefts[column];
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

    /// <summary>The widest name shown in full: <see cref="OverviewTableScope.NameProbe"/> in the name's own font.</summary>
    private static double NameCap(Control? cell)
    {
        // A cell that has not applied its template yet has no text block: the default font then measures the cap.
        var text = cell as TextBlock ?? cell?.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault();
        var probe = text is null ? new TextBlock() : new TextBlock { FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight, FontStyle = text.FontStyle };
        probe.Text = OverviewTableScope.NameProbe;
        probe.Measure(Size.Infinity);
        return probe.DesiredSize.Width;
    }
}
