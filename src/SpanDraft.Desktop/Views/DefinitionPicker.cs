using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using SpanDraft.Core.Materials;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

internal sealed class DefinitionPicker : Grid
{
    private readonly TextBox _search = new() { PlaceholderText = Strings.PickerSearch };
    private readonly StackPanel _list = new();
    private readonly StackPanel _actions = new();
    private readonly Flyout _flyout = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
    private readonly ProjectSetupViewModel _setup;
    private readonly bool _sections;
    private readonly Button _anchor;
    private string? _group;

    internal DefinitionPicker(Button anchor, ProjectSetupViewModel setup, bool sections)
    {
        _setup = setup;
        _sections = sections;
        _anchor = anchor;
        Width = Math.Clamp(anchor.Bounds.Width, 320, 500);
        MaxHeight = 350;
        RowDefinitions = new("Auto,*,Auto");
        RowSpacing = 6;
        AutomationProperties.SetName(_search, Strings.PickerSearch);
        Children.Add(_search);
        var scroll = new ScrollViewer { Content = _list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        SetRow(scroll, 1);
        Children.Add(scroll);
        SetRow(_actions, 2);
        Children.Add(_actions);
        _search.TextChanged += (_, _) => { scroll.Offset = default; Populate(); };
        AddHandler(KeyDownEvent, Navigate, RoutingStrategies.Tunnel);
        _flyout.Content = this;
        _flyout.Opened += (_, _) =>
        {
            _setup.PropertyChanged += Changed;
            _search.Focus();
        };
        _flyout.Opened += (_, _) => _anchor.Classes.Add("pickerOpen");
        _flyout.Closed += (_, _) =>
        {
            _anchor.Classes.Remove("pickerOpen");
            _setup.PropertyChanged -= Changed;
            if (_setup.IsOverview && _anchor.IsEffectivelyVisible) _anchor.Focus();
        };
        Populate();
        ActionButton(sections ? Strings.NewSection : Strings.NewMaterial, () =>
        {
            if (sections) setup.ShowSections(true);
            else setup.EditMaterial(null);
        });
        if (!sections) ActionButton(Strings.MaterialSelection, setup.ShowMaterials);
        if (setup.Libraries is { } main)
            ActionButton(sections ? Strings.ProfilesMenu : Strings.MaterialsMenu, () =>
            {
                setup.ReturnField = anchor.Name;
                main.OpenLibrary(sections);
            });
    }

    internal void Open()
    {
        FlyoutBase.SetAttachedFlyout(_anchor, _flyout);
        _flyout.ShowAt(_anchor);
    }

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProjectSetupViewModel.StartupError) && _flyout.IsOpen)
        {
            if (_list.IsKeyboardFocusWithin) _search.Focus();
            Populate();
        }
    }

    private void Navigate(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; _flyout.Hide(); return; }
        if (e.Key == Key.Enter && _search.IsFocused && _list.Children.OfType<Button>().FirstOrDefault() is { } first)
        {
            e.Handled = true;
            first.Focus(NavigationMethod.Directional);
            first.BringIntoView();
            return;
        }
        if (e.Key is not (Key.Up or Key.Down)) return;
        var controls = new Control[] { _search }.Concat(_list.Children.OfType<Button>()).Concat(_actions.Children).ToArray();
        int index = Array.FindIndex(controls, c => c.IsKeyboardFocusWithin);
        var next = controls[Math.Clamp(index + (e.Key == Key.Down ? 1 : -1), 0, controls.Length - 1)];
        next.Focus(NavigationMethod.Directional);
        next.BringIntoView();
        e.Handled = true;
    }

    private Button MakeButton(object content, Action? action)
    {
        var button = new Button { Content = content, Classes = { "ghost" }, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 4), Height = double.NaN };
        if (action is not null) button.Click += (_, _) => { if (!_setup.IsBusy) { _flyout.Hide(); action(); } };
        return button;
    }

    private void ActionButton(string label, Action action) => _actions.Children.Add(MakeButton(label, action));

    private void Row(string group, string title, string details, Action select, string? reason = null, SectionEditorType? shape = null)
    {
        if (!$"{group} {title} {details}".Contains(_search.Text?.Trim() ?? "", StringComparison.CurrentCultureIgnoreCase)) return;
        if (_group != group)
        {
            _group = group;
            _list.Children.Add(new TextBlock { Text = group, FontWeight = FontWeight.SemiBold, Margin = new Thickness(8, 6, 8, 2) });
        }
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis });
        if (details.Length > 0) text.Children.Add(new TextBlock { Text = details, Opacity = .8, TextTrimming = TextTrimming.CharacterEllipsis });
        var content = new DockPanel { Width = Width - 50 };
        if (shape is { } type) content.Children.Add(new SectionShapeIcon { Type = type, Width = 22, Height = 22, Margin = new Thickness(0, 0, 8, 0) });
        content.Children.Add(text);
        var button = MakeButton(content, reason is null ? select : null);
        AutomationProperties.SetName(button, $"{title} {details}");
        ToolTip.SetTip(button, $"{title} {details}");
        if (reason is not null)
        {
            text.Children.Add(new TextBlock { Text = reason, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold });
            AutomationProperties.SetHelpText(button, reason);
        }
        _list.Children.Add(button);
    }

    private void SelectCurrent(Func<bool> select)
    {
        if (select()) return;
        Populate();
        _list.Children.Insert(0, new TextBlock { Text = Strings.PickerChanged, TextWrapping = TextWrapping.Wrap });
        Open();
    }

    private void Populate()
    {
        _group = null;
        _list.Children.Clear();
        var main = _setup.Libraries;
        if (_sections)
        {
            if (_setup.HasSection) Row(Strings.PickerProject, _setup.SectionName, Strings.EditEntry, _setup.ShowSections, shape: _setup.SectionType);
            if (main is not null)
                foreach (var item in SectionChoice.List(main))
                    Row(item.Group, item.Entry.Name, item.Summary, () => SelectCurrent(() =>
                        ReferenceEquals(main.UserSections.Find(item.Entry.Name), item.Entry) && _setup.PickSection(item.Entry)),
                        _setup.SectionRejection(item.Entry.Section), item.Type);
        }
        else
        {
            if (_setup.SelectedMaterial is { } local)
                Row(Strings.PickerProject, MaterialDisplay.Format(local), Strings.EditEntry, () => _setup.EditMaterial(local));
            if (main is not null)
            {
                void AddMaterials(IEnumerable<Material> entries, bool builtIn)
                {
                    foreach (var material in entries)
                    {
                        var details = ProjectSetupViewModel.MaterialSummaryTextOf(material, _setup.ResultPresentation);
                        Row(builtIn ? Strings.BuiltInMaterials : Strings.MyMaterials, MaterialDisplay.Format(material),
                            details.PlainText, () => SelectCurrent(() =>
                                (builtIn || ReferenceEquals(main.UserMaterials.Find(material.Name), material))
                                && _setup.PickMaterial(material)), _setup.ValidateProjectMaterial(material));
                    }
                }
                AddMaterials(main.BuiltInMaterials?.All ?? [], true);
                AddMaterials(main.UserMaterials.All, false);
            }
        }
        var error = main?.IsLoadingLibrary(_sections) == true ? Strings.PickerLoading : _sections ? main?.SectionLibraryError : main?.MaterialLibraryError ?? main?.BuiltInError;
        if (error is not null || _list.Children.Count == 0)
            _list.Children.Add(new TextBlock { Text = error ?? Strings.PickerEmpty, TextWrapping = TextWrapping.Wrap });
    }
}
