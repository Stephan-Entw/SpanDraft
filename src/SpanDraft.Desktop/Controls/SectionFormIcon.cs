using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// Category icon of a section form: it identifies the form in lists, rows, menus and selection buttons. It never
/// shows proportions or an installation angle; <see cref="SectionShapeIcon"/> does that where it matters.
/// </summary>
/// <remarks>
/// The geometries come from the <c>OwnIcon.Section*</c> resources, which are drawn on a 24 x 24 artboard. The
/// fluentIcon24 template keeps that artboard, including its inner padding, when the icon is scaled to
/// <see cref="ListSize"/>. The color is the inherited <c>Foreground</c>.
/// </remarks>
public sealed class SectionFormIcon : PathIcon
{
    /// <summary>Uniform size of the category icon in form selection and group lists, in DIP.</summary>
    public const double ListSize = 20;

    public static readonly StyledProperty<SectionEditorType> TypeProperty = AvaloniaProperty.Register<SectionFormIcon, SectionEditorType>(nameof(Type));

    public SectionFormIcon()
    {
        Classes.Add("fluentIcon");
        Classes.Add("fluentIcon24");
        Width = Height = ListSize;
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        Resolve();
    }

    public SectionEditorType Type { get => GetValue(TypeProperty); set => SetValue(TypeProperty, value); }

    // Reuses the PathIcon template and its styles.
    protected override Type StyleKeyOverride => typeof(PathIcon);

    /// <summary>The one assignment of a form to its icon resource; no view repeats it.</summary>
    public static string ResourceKey(SectionEditorType type) => type switch
    {
        SectionEditorType.Rectangle => "OwnIcon.SectionRectangle",
        SectionEditorType.RectangularHollow => "OwnIcon.SectionRectangularTube",
        SectionEditorType.Circle => "OwnIcon.SectionCircle",
        SectionEditorType.CircularHollow => "OwnIcon.SectionRoundTube",
        SectionEditorType.ISection => "OwnIcon.SectionIProfile",
        SectionEditorType.USection => "OwnIcon.SectionUProfile",
        SectionEditorType.TSection => "OwnIcon.SectionTProfile",
        SectionEditorType.Angle => "OwnIcon.SectionAngleProfile",
        SectionEditorType.Contour => "OwnIcon.SectionContour",
        SectionEditorType.Manual => "OwnIcon.SectionCustom",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown section form."),
    };

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TypeProperty) Resolve();
    }

    private void Resolve()
    {
        if (Application.Current?.TryFindResource(ResourceKey(Type), out var resource) == true && resource is Geometry geometry) Data = geometry;
    }
}
