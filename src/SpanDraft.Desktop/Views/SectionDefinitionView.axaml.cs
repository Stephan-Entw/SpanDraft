using System.ComponentModel;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Controls.Primitives;
using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpanDraft.Core.Beams;
using SpanDraft.Desktop.Controls;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Views;

public partial class SectionDefinitionView : UserControl
{
    private readonly string _groupSuffix = Guid.NewGuid().ToString("N");
    private SectionDefinitionViewModel? _model;
    private SectionDefinitionLayout? _layoutState;
    private double _inputWidth = double.NaN, _valuesWidth = double.NaN;
    private bool _observedEditingName;
    private int _nameEditRevision;
    private bool _preserveLibraryInputs;
    private bool _updatingInstallationSlider;
    private bool _installationPointerActive;
    private bool _negativeHalfTurn;
    private double _labelWidth = double.NaN;
    private static readonly double[] MainAngles = [-180, -90, 0, 90, 180];
    public SectionDefinitionView()
    {
        InitializeComponent();
        DataContextChanged += (_,_) => Observe();
        AttachedToVisualTree += (_,_) => Observe();
        DetachedFromVisualTree += (_,_) =>
        {
            _installationPointerActive = false;
            _model?.EndInstallationGesture();
            if (_model is not null) _model.PropertyChanged -= ModelChanged;
            _model = null;
        };
        AddHandler(KeyDownEvent, ViewKeyDown, RoutingStrategies.Bubble);
        AddHandler(PointerPressedEvent, PresetPointerPressed, RoutingStrategies.Tunnel);
        NameEditor.AddHandler(LostFocusEvent, NameLostFocus, RoutingStrategies.Bubble);
        InstallationSlider.AddHandler(PointerPressedEvent, (_, _) => { _installationPointerActive = true; _model?.BeginInstallationGesture(); }, RoutingStrategies.Tunnel);
        // The thumb handles its release while completing the drag.
        InstallationSlider.AddHandler(PointerReleasedEvent, (_, _) => { _installationPointerActive = false; _model?.EndInstallationGesture(); },
            RoutingStrategies.Bubble, handledEventsToo: true);
        InstallationSlider.PointerCaptureLost += (_, _) => { _installationPointerActive = false; _model?.EndInstallationGesture(); };
        InstallationSlider.LayoutUpdated += (_, _) => { if (_labelWidth != InstallationSlider.Bounds.Width) UpdateInstallationLabels(); };
        InstallationSlider.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (_model?.DiscreteInstallation != true) return;
            int direction = e.Key is Key.Right or Key.Up ? 1 : e.Key is Key.Left or Key.Down ? -1 : 0;
            if (direction == 0) return;
            _model.StepInstallation(direction);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        InstallationSlider.ValueChanged += (_, e) =>
        {
            if (_updatingInstallationSlider || _model is null) return;
            double value = e.NewValue;
            _negativeHalfTurn = value < 0;
            if (_installationPointerActive && !_model.DiscreteInstallation)
            {
                double width = InstallationTrackWidth();
                var nearest = MainAngles.OrderBy(angle => Math.Abs(angle - value)).ThenBy(angle => angle).First();
                if (width > 0 && Math.Abs(nearest - value) * width / 360 * (TopLevel.GetTopLevel(this)?.RenderScaling ?? 1) <= 6) value = nearest;
            }
            _model.MoveInstallation(value);
            // MoveInstallation can be a no-op when the same choice was already selected.
            if (_model.DiscreteInstallation || value != e.NewValue) SyncInstallationSlider();
        };
    }
    private void Observe()
    {
        _installationPointerActive = false;
        _model?.EndInstallationGesture();
        if (_model is not null) _model.PropertyChanged -= ModelChanged;
        _model = DataContext as SectionDefinitionViewModel;
        _nameEditRevision++;
        _observedEditingName = false;
        if (_model is null) return;
        _model.PropertyChanged += ModelChanged;
        _layoutState = null; BuildConfigurationOptions(); Reflow(); SyncInstallationSlider();
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_model is null) return;
        if (e.PropertyName == nameof(SectionDefinitionViewModel.IsBusy) && _model.IsBusy)
        {
            _installationPointerActive = false;
            _model.EndInstallationGesture();
        }
        if (e.PropertyName is nameof(SectionDefinitionViewModel.PreviewInstallation) or nameof(SectionDefinitionViewModel.DiscreteInstallation) or nameof(SectionDefinitionViewModel.OrientationChoices)) SyncInstallationSlider();
        if (e.PropertyName == nameof(SectionDefinitionViewModel.LayoutState)) Reflow();
        if (e.PropertyName == nameof(SectionDefinitionViewModel.Configuration))
            foreach (var radio in ConfigurationOptions.Children.OfType<RadioButton>()) radio.IsChecked = Equals(radio.Tag,_model.Configuration.Value);
        if (e.PropertyName == nameof(SectionDefinitionViewModel.IsEditingName) && _observedEditingName != _model.IsEditingName)
        {
            _observedEditingName = _model.IsEditingName;
            int revision = ++_nameEditRevision;
            if (_model.IsEditingName)
                Dispatcher.UIThread.Post(() =>
                {
                    if (_model?.IsEditingName == true && revision == _nameEditRevision) { NameInput.Focus(); NameInput.SelectAll(); }
                });
        }
    }
    private void SyncInstallationSlider()
    {
        if (_model?.PreviewInstallation is not { } installation) return;
        _updatingInstallationSlider = true;
        try
        {
            InstallationSlider.Ticks = new AvaloniaList<double>(_model.DiscreteInstallation
                ? _model.OrientationChoices.Select(c => c.Installation.Radians * 180 / Math.PI) : MainAngles);
            InstallationSlider.TickPlacement = TickPlacement.None;
            InstallationSlider.Value = _negativeHalfTurn && installation == SectionInstallation.HalfTurn
                ? -180 : installation.Radians * 180 / Math.PI;
        }
        finally { _updatingInstallationSlider = false; }
        UpdateInstallationLabels();
    }
    private double InstallationTrackWidth()
    {
        var thumb = InstallationSlider.GetVisualDescendants().OfType<Thumb>().FirstOrDefault();
        return Math.Max(0, InstallationSlider.Bounds.Width - (thumb?.Bounds.Width ?? 0));
    }
    private void UpdateInstallationLabels()
    {
        if (_model is null) return;
        _labelWidth = InstallationSlider.Bounds.Width;
        InstallationTickLabels.Children.Clear();
        double width = _labelWidth, track = InstallationTrackWidth();
        if (width <= 0 || track <= 0) return;
        static string Degrees(double value) => value.ToString(System.Globalization.CultureInfo.CurrentCulture) + "°";
        var positions = _model.DiscreteInstallation
            ? _model.OrientationChoices.Select(c => (Angle: c.Installation.Radians * 180 / Math.PI,
                Label: c.Installation.OffsetRadians == 0 ? Degrees(c.Installation.QuarterTurns switch { 0 => 0, 1 => 90, 2 => 180, _ => -90 }) : c.Label))
            : MainAngles.Select(a => (Angle: a, Label: Degrees(a)));
        if (_model.DiscreteInstallation && _model.OrientationChoices.Any(c => c.Installation.OffsetRadians == 0 && c.Installation.QuarterTurns == 2))
            positions = positions.Append((-180, Degrees(-180)));
        double lastRight = -4;
        foreach (var (angle, label) in positions.OrderBy(p => p.Angle))
        {
            double center = (width - track) / 2 + (angle + 180) * track / 360;
            var tick = new Border { Width = 1, Height = 4, Background = this.TryFindResource("TextSecondary", out var brush) ? brush as Avalonia.Media.IBrush : Avalonia.Media.Brushes.Gray };
            Canvas.SetLeft(tick, center);
            InstallationTickLabels.Children.Add(tick);
            var text = new TextBlock { Text = label, Classes = { "caption" } };
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double left = Math.Clamp((width - track) / 2 + (angle + 180) * track / 360 - text.DesiredSize.Width / 2, 0, Math.Max(0, width - text.DesiredSize.Width));
            if (left < lastRight + 4) continue;
            Canvas.SetLeft(text, left);
            Canvas.SetTop(text, 5);
            InstallationTickLabels.Children.Add(text);
            lastRight = left + text.DesiredSize.Width;
        }
    }
    protected override Avalonia.Size MeasureOverride(Avalonia.Size availableSize)
    {
        Reflow(availableSize.Width);
        return base.MeasureOverride(availableSize);
    }
    private void Reflow(double? availableWidth = null)
    {
        if (_model is null) return;
        double width = availableWidth ?? Bounds.Width;
        if (!double.IsFinite(width) || width <= 0) return;
        double inputWidth = Math.Clamp(width * .2267, 310, 340);
        double valuesWidth = Math.Clamp(width * .2693, 360, 404);
        if (_layoutState == _model.LayoutState && _inputWidth == inputWidth && _valuesWidth == valuesWidth) return;
        _layoutState = _model.LayoutState; _inputWidth = inputWidth; _valuesWidth = valuesWidth;
        string input = inputWidth.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string values = valuesWidth.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string columns = _model.LayoutState switch
        {
            SectionDefinitionLayout.FormSelection => "*",
            // Keep the sketch in the same column while properties are hidden or shown.
            SectionDefinitionLayout.ParametricDraft or SectionDefinitionLayout.ParametricSection => $"{input},*,{values}",
            _ => $"{input},*"
        };
        DefinitionColumns.ColumnDefinitions = new ColumnDefinitions(columns);
        // Hidden columns belong to the sole initial cell. Moving a visible column also
        // invalidates Avalonia's cached cell assignments when the column count changes.
        Grid.SetColumn(PreviewColumn, _model.ShowPreview ? 1 : 0);
        Grid.SetColumn(ValuesColumn, _model.ShowValues ? _model.IsManual ? 1 : 2 : 0);
    }
    private void BuildConfigurationOptions()
    {
        ConfigurationOptions.Children.Clear();
        if (_model is null) return;
        foreach (var choice in _model.Configurations)
        {
            var radio = new RadioButton { Content=choice.Label, Tag=choice.Value, GroupName="ManualConfiguration"+_groupSuffix, IsChecked=choice.Value==_model.Configuration.Value };
            Avalonia.Automation.AutomationProperties.SetName(radio,choice.Label);
            radio.Click += (_,_) => { if (_model is not null) _model.Configuration=choice; };
            ConfigurationOptions.Children.Add(radio);
        }
    }
    private void AxisBlockSelected(object? sender, RoutedEventArgs e)
    {
        if (sender is SectionAxisBlock { DataContext: SectionDefinitionAxisValue block } && block.IsSelectable && _model is not null)
            _model.SelectAxis(block.Axis);
    }
    private void SelectForm(object? sender,RoutedEventArgs e) { if (sender is Button { Tag: SectionEditorType type }) _model?.SelectForm(type); }
    private void ChooseOrientation(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: InstallationChoice choice }) _model?.ChooseOrientation(choice);
    }

    private void LoadPreset(object? sender, RoutedEventArgs e)
    { if (sender is Button { DataContext: SectionDefinitionPreset preset }) _model?.LoadPreset(preset.Entry); }
    private async void DeletePreset(object? sender, RoutedEventArgs e)
    { if (sender is Button { DataContext: SectionDefinitionPreset preset } && _model is { } model) await model.DeletePresetAsync(preset.Entry); }
    private void PresetPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is not Avalonia.Visual source ||
            (source as Button ?? source.FindAncestorOfType<Button>()) is not { } button || !button.Classes.Contains("presetDelete")) return;
        // Focusing Delete must not commit a draft field before the library operation starts.
        _preserveLibraryInputs = true;
        Dispatcher.UIThread.Post(() => _preserveLibraryInputs = false);
    }
    private void SelectManual(object? sender,RoutedEventArgs e) => _model?.SelectForm(SectionEditorType.Manual);
    private void InputKeyDown(object? sender,KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && sender is TextBox { DataContext: SectionDefinitionInput input })
        { e.Handled=true; input.Commit(); }
    }
    private void InputLostFocus(object? sender,RoutedEventArgs e)
    {
        if (_model is null || _preserveLibraryInputs || _model.PreserveInputs || sender is not TextBox { DataContext: SectionDefinitionInput input }) return;
        // Untouched fields must remain neutral; a normal visit followed by blur is an interaction.
        input.Commit(); _model.HighlightedParameter=null;
    }
    private void InputGotFocus(object? sender,RoutedEventArgs e)
    { if (sender is TextBox { DataContext: SectionDefinitionInput input } && _model is not null) _model.HighlightedParameter=input.Key; }
    private void NameKeyDown(object? sender,KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled=true;
            if (_model is not null) { _model.PendingName = NameInput.Text ?? ""; _model.CommitName(); }
        }
        else if (e.Key == Key.Escape) { e.Handled=true; _model?.CancelNameEdit(); }
    }
    private void NameLostFocus(object? sender,RoutedEventArgs e)
    {
        if (_preserveLibraryInputs || _model?.PreserveInputs == true) return;
        var model = _model;
        int revision = _nameEditRevision;
        Dispatcher.UIThread.Post(() =>
        {
            if (_model == model && revision == _nameEditRevision && model?.IsEditingName == true && !model.PreserveInputs && !NameEditor.IsKeyboardFocusWithin)
                model.CommitName();
        });
    }
    private async void ViewKeyDown(object? sender,KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Escape || _model is null) return;
        e.Handled=true;
        if (_model.IsEditingName) _model.CancelNameEdit();
        else if (_model.RequestBack is { } back) await back();
        else _model.CancelCommand.Execute(null);
    }
}
