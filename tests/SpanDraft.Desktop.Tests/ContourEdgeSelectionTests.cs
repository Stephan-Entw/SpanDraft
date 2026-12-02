using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.DesktopControlEnvironment;

namespace SpanDraft.Tests;

[Collection("Avalonia")]
public sealed class ContourEdgeSelectionTests
{
    [Fact]
    public void FocusedPreviewPicksTiedEdgesAndEscapeOnlyClosesTheMode()
    {
        using var environment = new DesktopControlEnvironment();
        var outer = Loop((0, 0), (4, 0), (4, 3), (0, 3));
        double halfHeight = Math.ScaleB(1, -12);
        var hole = Loop((1, 1.5 - halfHeight), (2, 1.5 - halfHeight), (2, 1.5 + halfHeight), (1, 1.5 + halfHeight));
        var source = new ContourSectionDefinition(new SectionGeometry(outer, [hole]));
        var vm = new SectionDefinitionViewModel(initialState: new(source, SectionAxisDesignation.Y));
        var view = new SectionDefinitionView { DataContext = vm };
        var window = new Window { Content = view };
        window.Show();
        try
        {
            ArrangeSection(window);
            var preview = view.FindControl<SectionPreviewControl>("SectionPreview")!;
            var align = view.FindControl<Button>("AlignContourButton")!;
            int closes = 0;
            vm.CloseRequested += _ => closes++;
            Assert.False(preview.IsHitTestVisible);
            align.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ArrangeSection(window);
            Assert.True(preview.IsSelectingEdge);
            Assert.True(preview.IsFocused);

            var geometry = preview.Geometry!;
            var layout = SectionPreviewDrawingLayout.Create(geometry, preview.Bounds.Size, UnitCatalog.Meter, _ => new(10, 10));
            Point corner = ToWindow(layout.Project(geometry.Contours[0][0].End));
            var pointer = new Pointer(58, PointerType.Mouse, true);
            Move(corner);
            var first = preview.HighlightedContourEdge;
            Assert.Contains(first, new[] { outer.Segments[0], outer.Segments[1] });
            Press(Key.Right);
            Assert.NotSame(first, preview.HighlightedContourEdge);
            Assert.Contains(preview.HighlightedContourEdge, new[] { outer.Segments[0], outer.Segments[1] });

            Press(Key.Escape);
            Assert.False(preview.IsSelectingEdge);
            Assert.False(preview.IsHitTestVisible);
            Assert.True(align.IsFocused);
            Assert.Same(source, vm.Section);
            Assert.Equal(0, closes);

            align.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ArrangeSection(window);
            layout = SectionPreviewDrawingLayout.Create(geometry, preview.Bounds.Size, UnitCatalog.Meter, _ => new(10, 10));
            var edge = geometry.Contours[1][1];
            Point midpoint = ToWindow(layout.Project(edge.Start + (edge.End - edge.Start) * .5));
            Move(midpoint);
            Assert.Same(hole.Segments[1], preview.HighlightedContourEdge);
            var wheel = new PointerWheelEventArgs(preview, pointer, window, midpoint, 1, default, KeyModifiers.Control, new(0, 5));
            preview.RaiseEvent(wheel);
            Assert.True(wheel.Handled);
            Assert.Same(hole.Segments[1], preview.HighlightedContourEdge);
            preview.RaiseEvent(new PointerPressedEventArgs(preview, pointer, window, midpoint, 2,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
            Assert.False(preview.IsSelectingEdge);
            Assert.Same(source, vm.Section);
            Assert.False(vm.CanUndo);

            align.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ArrangeSection(window);
            Press(Key.Down);
            Assert.Same(hole.Segments[0], preview.HighlightedContourEdge);
            Press(Key.Enter);
            Assert.False(preview.IsSelectingEdge);
            Assert.True(vm.CanUndo);
            Assert.NotSame(source, vm.Section);
            Assert.Equal(SectionAxisDesignation.Y, vm.SelectedAxis);

            Point ToWindow(Point point) => preview.TranslatePoint(point, window)!.Value;
            void Move(Point point) => preview.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, preview,
                pointer, window, point, 0, default, KeyModifiers.None));
            void Press(Key key)
            {
                var e = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key };
                preview.RaiseEvent(e);
                Assert.True(e.Handled);
            }
        }
        finally { window.Close(); }
    }

    private static SectionContour Loop(params (double Y, double Z)[] input)
    {
        var points = input.Select(p => SectionPoint.FromMeters(p.Y, p.Z)).ToArray();
        return new(points.Select((point, index) => new SectionLine(point, points[(index + 1) % points.Length])));
    }
}
