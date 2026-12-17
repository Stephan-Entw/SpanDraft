using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.DesktopControlEnvironment;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>The table design tokens shared by the section and the material library.</summary>
[Collection("Avalonia")]
public sealed class TableTokenTests
{
    internal static object Resource(string key) => Application.Current!.FindResource(key)!;
    internal static Color ColorOf(string key) => Assert.IsAssignableFrom<ISolidColorBrush>(Resource(key)).Color;

    [Fact]
    public void TheTableTokensHaveTheApprovedValuesAndAliasTheExistingBrushes()
    {
        using var environment = new DesktopControlEnvironment();
        Assert.Equal(34d, Resource("TableHeaderHeight"));
        Assert.Equal(34d, Resource("TableRowHeight"));
        Assert.Equal(42d, Resource("TableRowHeightRich"));
        Assert.Equal(new CornerRadius(0), Resource("TableRowCornerRadius"));
        Assert.Equal(ColorOf("SurfaceSubtle"), ColorOf("TableHeaderBackground"));
        Assert.Equal(ColorOf("TextSecondary"), ColorOf("TableHeaderForeground"));
        Assert.Equal(ColorOf("TextPrimary"), ColorOf("TableGroupForeground"));
    }
}
