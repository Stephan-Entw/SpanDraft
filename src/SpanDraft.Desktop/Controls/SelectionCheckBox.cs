using Avalonia.Controls;

namespace SpanDraft.Desktop.Controls;

/// <summary>
/// The check box of a selection that can be partial: the user reaches all or nothing with it, and everything first when only
/// a part is selected. The partial state itself is only shown.
/// </summary>
public sealed class SelectionCheckBox : CheckBox
{
    protected override Type StyleKeyOverride => typeof(CheckBox);

    protected override void Toggle() => SetCurrentValue(IsCheckedProperty, IsChecked != true);
}
