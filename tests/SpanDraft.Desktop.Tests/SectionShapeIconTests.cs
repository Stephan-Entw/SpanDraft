using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using Xunit;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class SectionShapeIconTests
{
    [Theory]
    [InlineData(32, 32, true)]
    [InlineData(68, 68, true)]
    [InlineData(1, 1, false)]
    [InlineData(3, 40, false)]
    [InlineData(40, 4, false)]
    public void EveryFormRendersAtAnySizeAndDrawsOnlyWhereThereIsRoom(int width, int height, bool drawn)
    {
        using var environment = new DesktopControlEnvironment();
        byte[] blank = Png(new Control { Width = width, Height = height });
        foreach (var type in Enum.GetValues<SectionEditorType>())
        {
            var icon = new SectionShapeIcon { Type = type, Width = width, Height = height };
            // A manual section has no geometry and draws nothing; its form is shown by SectionFormIcon. A contour has no typical silhouette.
            if (type is SectionEditorType.Manual or SectionEditorType.Contour) { Assert.True(Png(icon).SequenceEqual(blank)); continue; }
            Assert.Equal(drawn, !Png(icon).SequenceEqual(blank));
        }
        var tube = new RectangularHollowSectionGeometry(Length.FromMillimeters(60), Length.FromMillimeters(40), Length.FromMillimeters(5), Length.FromMillimeters(8));
        SectionShapeIcon Of(SectionGeometry geometry) => new() { Type = SectionEditorType.Contour, Width = width, Height = height,
            Profile = SectionPreviewGeometryResolver.Of(new ContourSectionDefinition(geometry)) };
        byte[] hollow = Png(Of(tube.Geometry)), solid = Png(Of(new(tube.Geometry.OuterContour)));
        Assert.Equal(drawn, !hollow.SequenceEqual(blank));
        Assert.Equal(drawn, !hollow.SequenceEqual(solid));
    }

    private static byte[] Png(Control control)
    {
        control.Measure(new(100, 100)); control.Arrange(new Rect(0, 0, control.Width, control.Height));
        using var bitmap = new RenderTargetBitmap(new PixelSize(100, 100));
        bitmap.Render(control);
        using var stream = new MemoryStream();
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
        return stream.ToArray();
    }
}
