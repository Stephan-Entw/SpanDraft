using static SpanDraft.Tests.DesktopControlEnvironment;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Desktop.Views;
using Xunit;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>Section compatibility controls (docs/DESKTOP.md#installed-geometry).</summary>
[Collection("Avalonia")]
public sealed class AutomaticBendingCompatibilityControlTests : SectionDefinitionPrototypeTestSupport
{
    private static ManualSectionDefinition Manual => new(SpanDraft.Core.Units.Area.FromSquareMeters(.003),
        new ManualSectionAxis(SectionAxisDesignation.Y, SpanDraft.Core.Units.SecondMomentOfArea.FromMetersToTheFourth(1e-5),
            SpanDraft.Core.Units.SectionModulus.FromCubicMeters(1e-4)));
    private static RectangleSectionGeometry Rectangle => new(M(.04), M(.08));

}
