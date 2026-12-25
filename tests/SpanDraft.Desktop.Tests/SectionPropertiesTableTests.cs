using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using SpanDraft.Desktop.Controls;
using Xunit;

namespace SpanDraft.Tests;

/// <summary>The section values are readable for every size of a section: no number is cut, and no label runs into one.</summary>
[Collection("Avalonia")]
public sealed class SectionPropertiesTableTests
{
    private const string Tiny = "0 0 1 0|1 0 0.33 0.1|0.33 0.1 0 0", Flat = "0 0 50 0|50 0 100 0|100 0 50 0.1|50 0.1 0 0", Usual = "0 0 80 0|80 0 80 40|80 40 0 40|0 40 0 0",
        Oblique = "0 0 100 0|100 0 33 60|33 60 0 0", Huge = "0 0 4000000 0|4000000 0 1300000 3000000|1300000 3000000 0 0", TinySquare = "0 0 0.3 0|0.3 0 0.3 0.3|0.3 0.3 0 0.3|0 0.3 0 0";

    public static TheoryData<string, string, double, double> Cases()
    {
        var data = new TheoryData<string, string, double, double>();
        foreach (string lines in new[] { Tiny, Flat, Usual, Oblique, Huge, TinySquare })
            foreach (string language in new[] { "de-DE", "en-US" })
                foreach (var (width, height) in new[] { (1300d, 800d), (1100, 650) })
                    data.Add(lines, language, width, height);
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void NothingOverlapsOrIsCut(string lines, string language, double width, double height)
    {
        using var drawing = new CadImportDrawing(lines, language: language);
        drawing.Prepare();
        Assert.NotNull(drawing.Model.Section);
        DesktopControlEnvironment.ArrangeSection(drawing.Window, width, height);
        var table = drawing.Named<SectionPropertiesTable>("ValuesTable");
        Assert.InRange(table.Bounds.Width, 290, 319);
        var texts = table.GetVisualDescendants().OfType<TextBlock>().Where(text => text.TextLayout.Width > 0)
            .Select(text => (Text: text, Box: Box(text, table))).ToArray();
        var view = drawing.Model.SectionProperties!;
        foreach (string number in view.Blocks.SelectMany(block => block.Rows).SelectMany(row => row.Cells).Append(view.Area))
            Assert.Contains(texts, entry => entry.Text.Text == number);

        for (int i = 0; i < texts.Length; i++)
        {
            Assert.True(texts[i].Text.TextLayout.Width <= texts[i].Text.Bounds.Width + .5, $"cut: {texts[i].Text.Text}");
            Assert.True(texts[i].Box.X >= -.5 && texts[i].Box.Right <= table.Bounds.Width + .5, $"outside: {texts[i].Text.Text}");
            for (int k = 0; k < i; k++)
                Assert.False(texts[i].Box.Intersect(texts[k].Box) is { Width: > .5, Height: > .5 }, $"{texts[k].Text.Text} | {texts[i].Text.Text}");
        }
        Assert.All(texts, entry => Assert.True(entry.Text.FontSize >= 12));
    }

    [Fact]
    public void OrdinaryValuesKeepTheirPlace()
    {
        using var drawing = new CadImportDrawing(Usual);
        drawing.Prepare();
        var table = drawing.Named<SectionPropertiesTable>("ValuesTable");
        var block = Assert.Single(table.GetVisualDescendants().OfType<SectionPropertyBlockPanel>());
        var view = Assert.Single(drawing.Model.SectionProperties!.Blocks);
        // One line for every row, and the value columns as wide as always.
        Assert.Equal(SectionPropertiesTable.HeaderHeight + view.Rows.Count * SectionPropertiesTable.RowHeight, block.Bounds.Height, 1);
        var cells = view.Rows[0].Cells.Select(cell => table.GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == cell)).ToArray();
        Assert.Equal(SectionPropertiesTable.ValueColumnWidth, Box(cells[1], table).Right - Box(cells[0], table).Right, 1);
        Assert.Equal(table.Bounds.Width - SectionPropertiesTable.UnitColumnWidth, Box(cells[1], table).Right, 1);
    }

    // The line height is a little more than that of the letters, so only these count.
    private static Rect Box(TextBlock text, Visual root) => new Rect(text.TranslatePoint(default, root)!.Value, text.Bounds.Size).Deflate(new Thickness(0, 2));
}
