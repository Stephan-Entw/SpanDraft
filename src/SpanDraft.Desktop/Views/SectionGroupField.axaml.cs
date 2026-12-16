using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

/// <summary>The "Gruppe" field of the library editor: the effective group and a popup with the shape group, own groups and "Neue Gruppe …".</summary>
public partial class SectionGroupField : UserControl
{
    public SectionGroupField() => InitializeComponent();

    private void ChoicesOpening(object? sender, EventArgs e)
    {
        if (DataContext is not SectionLibraryViewModel model || Field.Flyout is not Flyout flyout) return;
        var panel = new StackPanel { Spacing = 2, MinWidth = Math.Max(240, Field.Bounds.Width) };
        panel.Children.Add(Caption(Strings.ByShapeCaption));
        panel.Children.Add(Item(shapeIcon: model.EditorGroupType, text: model.EditorShapeGroupLabel, selected: model.EditorGroupIsShape,
            () => Choose(model, SectionGroupTarget.Shape)));
        if (model.OwnGroups.Count > 0)
        {
            panel.Children.Add(Separator());
            panel.Children.Add(Caption(Strings.UserGroups));
            foreach (var group in model.OwnGroups)
            {
                var captured = group;
                panel.Children.Add(Item(shapeIcon: null, text: group.Name, selected: model.EditorGroupIsUser(group),
                    () => Choose(model, new SectionGroupTarget.Existing(captured))));
            }
        }
        panel.Children.Add(Separator());
        var create = Item(shapeIcon: null, text: Strings.NewGroupEllipsis, selected: false, async () => { flyout.Hide(); await model.ChooseNewEditorGroupAsync(); });
        create.Foreground = (Avalonia.Media.IBrush?)this.FindResource("Accent");
        panel.Children.Add(create);
        flyout.Content = panel;
        void Choose(SectionLibraryViewModel m, SectionGroupTarget target) { flyout.Hide(); m.ChooseEditorGroup(target); }
    }

    private static TextBlock Caption(string text) => new() { Text = text, Classes = { "secondary" }, Margin = new Thickness(8, 6, 8, 2) };
    private static Border Separator() => new() { Height = 1, Margin = new Thickness(0, 4), Background = Avalonia.Application.Current!.FindResource("Border") as Avalonia.Media.IBrush };

    private Button Item(SectionEditorType? shapeIcon, string text, bool selected, Action click)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("20,*,16"), ColumnSpacing = 8 };
        Control icon = shapeIcon is { } type
            ? new SectionShapeIcon { Width = 18, Height = 18, Type = type }
            : new PathIcon { Classes = { "fluentIcon" }, Data = (Avalonia.Media.Geometry)this.FindResource("OwnIcon.Folder")! };
        icon.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(icon);
        var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);
        if (selected)
        {
            var check = new PathIcon { Classes = { "fluentIcon" }, Data = (Avalonia.Media.Geometry)this.FindResource("OwnIcon.Checkmark")!, Foreground = (Avalonia.Media.IBrush?)this.FindResource("Accent") };
            Grid.SetColumn(check, 2);
            grid.Children.Add(check);
        }
        var button = new Button { Classes = { "ghost" }, Content = grid, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Height = 32, Padding = new Thickness(8, 0) };
        Avalonia.Automation.AutomationProperties.SetName(button, text);
        button.Click += (_, _) => click();
        return button;
    }
}
