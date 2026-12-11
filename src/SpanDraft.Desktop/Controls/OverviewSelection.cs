using Avalonia;
using Avalonia.Controls;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// Marks the overview row of the entity whose editor is open: the row gets the <c>selected</c> class while
/// <see cref="EntityIdProperty"/> equals <see cref="SelectedIdProperty"/>.
/// </summary>
public static class OverviewSelection
{
    public static readonly AttachedProperty<Guid?> EntityIdProperty =
        AvaloniaProperty.RegisterAttached<Control, Guid?>("EntityId", typeof(OverviewSelection));
    public static readonly AttachedProperty<Guid?> SelectedIdProperty =
        AvaloniaProperty.RegisterAttached<Control, Guid?>("SelectedId", typeof(OverviewSelection));

    static OverviewSelection()
    {
        EntityIdProperty.Changed.AddClassHandler<Control>((control, _) => Update(control));
        SelectedIdProperty.Changed.AddClassHandler<Control>((control, _) => Update(control));
    }

    public static Guid? GetEntityId(Control control) => control.GetValue(EntityIdProperty);
    public static void SetEntityId(Control control, Guid? value) => control.SetValue(EntityIdProperty, value);
    public static Guid? GetSelectedId(Control control) => control.GetValue(SelectedIdProperty);
    public static void SetSelectedId(Control control, Guid? value) => control.SetValue(SelectedIdProperty, value);

    private static void Update(Control control) =>
        control.Classes.Set("selected", GetEntityId(control) is { } id && GetSelectedId(control) == id);
}
