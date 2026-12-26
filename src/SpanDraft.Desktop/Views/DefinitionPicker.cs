using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Controls.Templates;
using Avalonia.VisualTree;
using SpanDraft.Core.Sections;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.Libraries;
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
    private readonly TextBox _search = new();
    private readonly StackPanel _list = new();
    private readonly UniformGrid _actions;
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
        // Three actions do not fit beside each other.
        _actions = sections ? new() { Columns = 1 } : new() { Rows = 1 };
        double limit = sections ? 414 : 350;
        _flyout.FlyoutPresenterClasses.Add("definitionPicker");
        Width = Math.Clamp(anchor.Bounds.Width - 26, 320, 474);
        MaxHeight = limit;
        if (TopLevel.GetTopLevel(anchor) is { } owner && anchor.TranslatePoint(default, owner) is { } point)
        {
            double below = owner.ClientSize.Height - point.Y - anchor.Bounds.Height;
            if (below < limit + 50 && point.Y > below) _flyout.Placement = PlacementMode.TopEdgeAlignedLeft;
            MaxHeight = Math.Clamp(Math.Max(point.Y, below) - 48, 180, limit);
        }
        RowDefinitions = new("Auto,*,Auto");
        RowSpacing = 6;
        _search.PlaceholderText = sections ? Strings.SectionSearch : Strings.MaterialSearch;
        AutomationProperties.SetName(_search, _search.PlaceholderText);
        Children.Add(_search);
        var scroll = new ScrollViewer { Content = _list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        SetRow(scroll, 1);
        Children.Add(scroll);
        var footer = new Border { Child = _actions, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 6, 0, 0) };
        footer.Bind(Border.BorderBrushProperty, this.GetResourceObservable("Border"));
        SetRow(footer, 2);
        Children.Add(footer);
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
        ActionButton(sections ? Strings.NewSection : Strings.CreateLocalMaterial, "FluentIcon.Add", () =>
        {
            if (sections) setup.ShowSections(true);
            else setup.EditMaterial(null);
        });
        if (!sections) ActionButton(Strings.MaterialsMenu, "OwnIcon.HatchedBlock", setup.ShowMaterials);
        else if (setup.Libraries is { } main)
        {
            ActionButton(Strings.ImportCadSection, "OwnIcon.Import", () => _ = setup.ImportSectionAsync(), artboard24: true);
            ActionButton(Strings.ProfilesMenu, SectionFormIcon.ResourceKey(SectionEditorType.ISection), () =>
            {
                setup.ReturnField = anchor.Name;
                main.OpenLibrary(sections, forSelection: true);
            }, artboard24: true);
        }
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
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(8, 4), Height = double.NaN };
        if (action is not null) button.Click += (_, _) => { if (!_setup.IsBusy) { _flyout.Hide(); action(); } };
        return button;
    }

    private void ActionButton(string label, string icon, Action action, bool artboard24 = false)
    {
        var button = MakeButton(label, action);
        button.ContentTemplate = new FuncDataTemplate<string>((title, _) =>
        {
            var glyph = new PathIcon { Width = 16, Height = 16, Margin = new Thickness(0, 0, 6, 0) };
            // The section form icons are drawn on a 24 x 24 artboard that must survive scaling to 16.
            if (artboard24) { glyph.Classes.Add("fluentIcon"); glyph.Classes.Add("fluentIcon24"); }
            glyph.Bind(PathIcon.DataProperty, this.GetResourceObservable(icon));
            return new DockPanel { Children = { glyph, new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap } } };
        });
        button.Bind(Button.ForegroundProperty, this.GetResourceObservable("Accent"));
        _actions.Children.Add(button);
    }

    private void Row(string group, string title, string details, string metrics, Action select, string? reason,
        bool selected, string? note = null, ISectionDefinition? section = null, Material? material = null)
    {
        string standards = material is null ? "" : string.Join(" · ", material.OtherStandards);
        string full = $"{title} {details} {metrics} {standards}".Trim();
        if (!$"{group} {full}".Contains(_search.Text?.Trim() ?? "", StringComparison.CurrentCultureIgnoreCase)) return;
        if (_group != group)
        {
            _group = group;
            _list.Children.Add(new TextBlock { Text = group, FontSize = 11, Opacity = .75, Margin = new Thickness(8, 8, 8, 2) });
        }
        var content = new Grid { ColumnDefinitions = new("14,24,*,Auto"), ColumnSpacing = 6 };
        var check = new TextBlock { Text = selected ? "✓" : "", VerticalAlignment = VerticalAlignment.Center };
        check.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("Accent"));
        content.Children.Add(check);
        Control symbol;
        if (section is not null)
        {
            var type = SectionForms.Of(section);
            symbol = new SectionFormIcon { Type = type, HorizontalAlignment = HorizontalAlignment.Center };
        }
        else
        {
            var badge = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = MaterialDisplay.CategoryCode(material!.Category), FontSize = 10, FontWeight = FontWeight.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            badge.Bind(Border.BackgroundProperty, this.GetResourceObservable("SurfacePressed"));
            badge.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BorderStrong"));
            symbol = badge;
        }
        SetColumn(symbol, 1);
        content.Children.Add(symbol);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (details.Length > 0) text.Children.Add(new TextBlock { Text = details, FontSize = 12, Opacity = .8, TextTrimming = TextTrimming.CharacterEllipsis });
        SetColumn(text, 2);
        content.Children.Add(text);
        var values = new TextBlock { FontSize = 12, Opacity = .85, TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center, MaxWidth = Width * .48, TextWrapping = TextWrapping.Wrap };
        if (material is null) AddValueLines(values, metrics);
        if (material is not null) TechnicalTextPresenter.SetContent(values,
            ProjectSetupViewModel.MaterialSummaryTextOf(material, _setup.ResultPresentation));
        SetColumn(values, 3);
        content.Children.Add(values);
        var button = MakeButton(content, reason is null ? select : null);
        button.Bind(Button.ForegroundProperty, this.GetResourceObservable("TextPrimary"));
        if (selected) button.Bind(Button.BackgroundProperty, this.GetResourceObservable("AccentSubtle"));
        AutomationProperties.SetName(button, full);
        ToolTip.SetTip(button, full);
        if ((reason ?? note) is { } remark)
        {
            content.RowDefinitions = new("Auto,Auto");
            var warning = new TextBlock { Text = remark, TextWrapping = TextWrapping.Wrap, FontSize = 12 };
            SetRow(warning, 1);
            SetColumn(warning, 2);
            SetColumnSpan(warning, 2);
            content.Children.Add(warning);
            AutomationProperties.SetHelpText(button, remark);
        }
        _list.Children.Add(button);
    }



    /// <summary>
    /// The two value lines "Iy …" / "Wy …" with the symbol in italics and the axis letter as subscript, as in the technical text
    /// of the detail table. The plain text stays the same string (accessibility, search).
    /// </summary>
    internal static void AddValueLines(TextBlock block, string metrics)
    {
        var lines = metrics.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (i > 0) block.Inlines!.Add(new LineBreak());
            if (line.Length < 3 || !char.IsLower(line[1])) { block.Inlines!.Add(new Run(line)); continue; }
            block.Inlines!.Add(new Run(line[..1]) { FontStyle = FontStyle.Italic });
            block.Inlines.Add(new Run(line[1..2]) { BaselineAlignment = BaselineAlignment.Subscript, FontSize = 9 });
            block.Inlines.Add(new Run(line[2..]));
        }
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
        var definitions = _setup.Definitions;
        var target = _setup.Cards[_setup.SelectedSegmentIndex].Id;
        if (_sections)
        {
            var ordered = main is null ? [] : SectionChoice.List(main).Select(c => c.Entry).ToList();
            foreach (var item in DefinitionPickerModel.Build(definitions.SectionSnapshots(), ordered, target, definitions.Usage,
                section => SectionDisplay.Name(section, _setup.ResultPresentation)))
            {
                string values = SectionDisplay.PickerValues(item.Section, _setup.ResultPresentation);
                var placement = _setup.SectionPlacement(item.Section);
                string? note = placement.Adjustment?.Text(Strings.OrientationWillAdjust, _setup.ResultPresentation);
                if (item.Snapshot is { } snapshot)
                    Row(item.Group, item.Title, item.Details, values, () => SelectCurrent(() => _setup.PickSection(snapshot.Value, snapshot.Name)),
                        placement.Rejection, item.IsSelected, note, snapshot.Value);
                else if (item.Entry is { } entry && main is not null)
                {
                    string summary = SectionDisplay.Name(entry.Section, _setup.ResultPresentation);
                    Row(item.Group, entry.Name, item.Details.Length > 0 ? item.Details : entry.Name == summary ? "" : summary, values, () => SelectCurrent(() =>
                            ReferenceEquals(main.UserSections.Find(entry.Name), entry) && _setup.PickSection(entry.Section, entry.Name)),
                        placement.Rejection, item.IsSelected, note, entry.Section);
                }
            }
        }
        else
        {
            void AddMaterial(Material value, string group, string? usage, bool selected, bool user)
            {
                string details = string.Join(" · ", new[] { value.MaterialNumber, usage }.Where(t => !string.IsNullOrEmpty(t)));
                Row(group, value.Name, details, ProjectSetupViewModel.MaterialSummaryTextOf(value, _setup.ResultPresentation).PlainText,
                    () => SelectCurrent(() => (!user || ReferenceEquals(main!.UserMaterials.Find(value.Name), value))
                        && _setup.PickMaterial(value)), _setup.ValidateProjectMaterial(value), selected, material: value);
            }
            foreach (var entry in definitions.MaterialSnapshots())
                AddMaterial(entry.Value, Strings.PickerProject, definitions.Usage(entry.Segments), entry.Segments.Contains(target), false);
            if (main is not null)
            {
                foreach (var material in main.UserMaterials.All) AddMaterial(material, Strings.MyMaterials, null, false, true);
                foreach (var material in main.BuiltInMaterials?.All ?? []) AddMaterial(material, Strings.BuiltInMaterials, null, false, false);
            }
        }
        var error = main?.IsLoadingLibrary(_sections) == true ? Strings.PickerLoading : _sections ? main?.SectionLibraryError : main?.MaterialLibraryError ?? main?.BuiltInError;
        if (error is not null || _list.Children.Count == 0)
            _list.Children.Add(new TextBlock { Text = error ?? Strings.PickerEmpty, TextWrapping = TextWrapping.Wrap });
    }
}
