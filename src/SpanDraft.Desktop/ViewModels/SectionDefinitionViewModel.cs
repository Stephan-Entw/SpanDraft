using System.Globalization;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.State;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Desktop.ViewModels;

public sealed record SectionDefinitionForm(SectionEditorType Value, string Label);

public sealed record InstallationChoice(SectionInstallation Installation, string Label);

public sealed record SectionDefinitionPreset(SectionLibraryEntry Entry, string Summary)
{
    public string Name => Entry.Name;
}

public enum SectionDefinitionLayout { FormSelection, ParametricDraft, ParametricSection, Manual }

public sealed partial class SectionDefinitionViewModel : ObservableObject
{
    private sealed class FormDraft
    {
        public SectionInstallation? Installation { get; set; }
        public string? CustomName { get; set; }
        public string AutomaticName { get; set; } = "";
        public Dictionary<string, SectionDefinitionInput> Inputs { get; } = [];
        public Dictionary<ManualAxisConfiguration, SectionAxisDesignation?> ManualAxisSelections { get; } = [];
        public ManualAxisConfiguration Configuration { get; set; } = ManualAxisConfiguration.Y;
        public SectionAxisDesignation? Axis { get; set; }
        public Dictionary<string, SectionDefinitionAxisValue> Blocks { get; } = [];
        public SectionPreviewGeometry? Preview { get; set; }
        public SectionPreviewGeometry? PendingPreview { get; set; }
    }
    private readonly Dictionary<SectionEditorType, FormDraft> _drafts = [];
    private readonly ISectionDefinitionLibrary? _library;
    private readonly Func<bool>? _isWorkspaceBusy;
    private ResultPresentationOptions _presentation;
    private SectionEditorType? _type;
    private bool _choosing = true, _busy, _editingName;
    private string _pendingName = "";
    private string? _nameError, _saveError, _highlight;
    private ISectionDefinition? _section;
    private ISectionDefinition? _draftSection;
    private string? _draftName;
    private int _pendingCount;
    private bool _draftValueChanged, _previewIsStale;
    private IReadOnlyList<SectionDefinitionAxisValue> _axisValues = [];
    private IReadOnlyList<SectionDefinitionPreset> _libraryEntries = [];
    public SectionDefinitionInput? InstallationInput { get; }
    private SectionInstallation? _confirmedInstallation;
    // Global bending: the confirmed sections of the other segments. Null for the single representation of a legacy
    // project or of a session without a project.
    private readonly IReadOnlyList<SectionDescription>? _otherSections;
    private readonly bool _othersManual, _othersCoupled;
    public bool CanChooseManual => _otherSections is null ? InstallationInput is null : !_othersCoupled;
    public bool IsManualBlocked => _otherSections is not null && _othersCoupled;
    public bool ShowManualIdealization => _otherSections is not null && IsManual;

    public SectionDefinitionViewModel(ResultPresentationOptions? presentation = null, ISectionDefinitionLibrary? library = null,
        bool showLibraryOption = true, SectionDefinitionInitialState? initialState = null, Func<bool>? preserveInputs = null,
        Func<bool>? isWorkspaceBusy = null, SectionInstallation? installation = null,
        IReadOnlyList<SectionDescription>? otherSections = null,
        Func<SectionLibraryEntry, Task<string?>>? saveTemplate = null)
    {
        if (otherSections is not null)
        {
            _otherSections = otherSections;
            var others = BendingCompatibility.Evaluate(BeamMechanics.GlobalBending, otherSections);
            if (!others.IsValid) throw new ArgumentException("The other sections do not form a compatible beam.", nameof(otherSections));
            (_othersManual, _othersCoupled) = (others.HasManual, others.HasCoupled);
            // One session offers manual values and installed geometry; a new geometric section is installed at zero.
            installation ??= SectionInstallation.Zero;
        }
        _presentation = presentation ?? ResultPresentationOptions.Default; _library = library;
        _preserveInputs = preserveInputs;
        _isWorkspaceBusy = isWorkspaceBusy;
        _saveTemplate = saveTemplate;
        ShowLibraryOption = showLibraryOption;
        Forms = AvailableForms();
        Configurations = new[]
        {
            new SetupChoice<ManualAxisConfiguration>(ManualAxisConfiguration.Y, "y-y"), new(ManualAxisConfiguration.Z, "z-z"),
            new(ManualAxisConfiguration.U, "u-u"), new(ManualAxisConfiguration.V, "v-v"),
            new(ManualAxisConfiguration.YZ, "y-y / z-z"), new(ManualAxisConfiguration.UV, "u-u / v-v")
        };
        ChangeFormCommand = new(() => { EndInstallationGesture(); if (CommitName()) { _choosing = true; Refresh(); } }, () => !IsBusy);
        EditNameCommand = new(BeginNameEdit, () => HasDefinition && !IsBusy);
        ResetNameCommand = new(ResetName, () => HasDefinition && !IsBusy);
        SaveLibraryCommand = new(SaveLibraryAsync, () => CanSaveLibrary);
        ConfirmCommand = new(ConfirmAsync, CanApply);
        CancelCommand = new(() => { EndInstallationGesture(); CloseRequested?.Invoke(null); }, () => !IsBusy);
        installation = (initialState?.Bending as SegmentBending.InstalledGeometry)?.Installation ?? installation;
        if (installation is { } installed)
        {
            InstallationInput = new("installation", UnitCatalog.Degree, InstallationChanged,
                displayLabel: Strings.InstallationAngle, isBusy: () => IsBusy)
            { Normalize = radians => SectionInstallation.FromRadians(radians).Radians,
              FormatValue = radians => FormatInstallationAngle(radians) };
            _confirmedInstallation = installed;
            InstallationInput.CommittingValidEdit += radians =>
            {
                _beforeInputChange = CaptureHistory();
                _confirmedInstallation = SectionInstallation.FromRadians(radians);
                if (_type is not null) Current.Installation = _confirmedInstallation;
            };
            InstallationInput.Load(installed.Radians);
        }
        if (initialState is not null) Initialize(initialState);
        _baseline = CaptureHistory();
    }

    private string FormatInstallationAngle(double radians)
    {
        string number = QuantityFormatter.Input(radians, UnitCatalog.Degree, Presentation).Number;
        return InputQuantityFormatter.TryParse(number, UnitCatalog.Degree, out _) ? number
            : InputQuantityFormatter.FormatAngle(radians);
    }

    private void Initialize(SectionDefinitionInitialState initial)
    {
        ArgumentNullException.ThrowIfNull(initial.Section);
        var section = SectionDefinitionCompatibility.Normalize(initial.Section);
        if (initial.Bending is SegmentBending.PlanarAxis initialPlanar)
            section.GetAxis(initialPlanar.Axis);
        if (initial.DisplayName is { } name && (string.IsNullOrWhiteSpace(name) || name != name.Trim()))
            throw new ArgumentException("Section display names must be nonempty and trimmed.", nameof(initial));
        _type = FormOf(section); _choosing = false;
        _drafts[_type.Value] = new() { Configuration = section is ManualSectionDefinition
            ? ManualConfiguration(section) : ManualAxisConfiguration.Y, Axis = (initial.Bending as SegmentBending.PlanarAxis)?.Axis };
        Current.Installation = _confirmedInstallation;
        Current.CustomName = initial.DisplayName;
        EnsureInputs();
        foreach (var value in PresetValues(section)) Current.Inputs[value.Key].Load(value.Value);
        if (IsManual && initial.Bending is SegmentBending.PlanarAxis manualPlanar)
            Current.ManualAxisSelections[Current.Configuration] = manualPlanar.Axis;
        RefreshInputs(); Recalculate(null);
    }

    public bool CanApplyInputUnits(UnitProfile profile) => _drafts.Values.SelectMany(d => d.Inputs.Values)
        .All(input => input.Unit.Id == profile[QuantityOf(input.Key)].Id);

    private static QuantityKind QuantityOf(string key) => key == "A" ? QuantityKind.Area
        : key.StartsWith('I') ? QuantityKind.SecondMomentOfArea
        : key.StartsWith('W') ? QuantityKind.SectionModulus : QuantityKind.SectionDimension;

    internal void ApplyResultPresentation(ResultPresentationOptions options)
    {
        _presentation = options;
        InstallationInput?.RefreshFormattedValue();
        if (_type is not null)
            UpdateAutomaticName(Parameters.Where(p => p.ConfirmedValue is not null).ToDictionary(p => p.Key, p => p.ConfirmedValue!.Value));
        UpdateDraft(); Notify(nameof(Presentation)); Refresh();
    }

    internal void RefreshLibraryState() => Refresh();
    public event Action<SectionDefinitionResult?>? CloseRequested;
    public ResultPresentationOptions Presentation => _presentation;
    internal static SectionDefinitionForm[] AvailableForms() => new[]
        {
            new SectionDefinitionForm(SectionEditorType.Rectangle, Strings.ShapeRectangle),
            new(SectionEditorType.RectangularHollow, Strings.ShapeRectangularHollow), new(SectionEditorType.Circle, Strings.ShapeCircle),
            new(SectionEditorType.CircularHollow, Strings.ShapeCircularHollow), new(SectionEditorType.ISection, Strings.SectionDefinitionShapeI),
            new(SectionEditorType.USection, Strings.ShapeU), new(SectionEditorType.TSection, Strings.ShapeT), new(SectionEditorType.Angle, Strings.ShapeAngle)
        };
    public IReadOnlyList<SectionDefinitionForm> Forms { get; }
    public IReadOnlyList<SetupChoice<ManualAxisConfiguration>> Configurations { get; }
    public SectionEditorType? Type => _type;
    public SectionEditorType SelectedFormType => _type ?? SectionEditorType.Rectangle;
    public bool IsChoosingForm => _choosing;
    public bool HasDefinition => _type is not null && !_choosing;
    public bool IsManual => _type == SectionEditorType.Manual;
    public bool HasRadius => !IsManual && Parameters.Any(p => p.Key == "r");
    public SectionDefinitionLayout LayoutState => !HasDefinition ? SectionDefinitionLayout.FormSelection
        : IsManual ? SectionDefinitionLayout.Manual
        : _draftSection is not null || _section is not null ? SectionDefinitionLayout.ParametricSection : SectionDefinitionLayout.ParametricDraft;
    public bool ShowPreview => LayoutState is SectionDefinitionLayout.ParametricDraft or SectionDefinitionLayout.ParametricSection;
    public bool ShowValues => LayoutState is SectionDefinitionLayout.ParametricSection or SectionDefinitionLayout.Manual;
    public bool ShowConfirm => HasDefinition;
    public bool ShowLibraryAction => ShowLibraryOption && HasDefinition;
    public bool HasPreview => ShowPreview && Preview is not null;
    public string ValuesTitle => IsManual ? Strings.SectionDefinitionManualProperties : Strings.SectionDefinitionProperties;
    public string SelectedFormName => IsManual ? Strings.SectionDefinitionManualChoice : Forms.FirstOrDefault(f => f.Value == _type)?.Label ?? "";
    public bool IsBusy => _busy || _isWorkspaceBusy?.Invoke() == true;
    public bool IsEditingName => _editingName;
    public string DisplayName => _type is null ? Strings.SectionDefinitionTitle : Current.CustomName ?? _draftName ?? Current.AutomaticName;
    public string PendingName
    {
        get => _pendingName;
        set
        {
            if (IsBusy || !Set(ref _pendingName, value)) return;
            _nameError = null; Notify(nameof(NameError)); Notify(nameof(HasNameError));
            _saveError = null; Notify(nameof(LibraryError)); Notify(nameof(HasLibraryError));
            RefreshLibraryAction();
        }
    }
    public string? NameError => _nameError;
    public bool HasNameError => NameError is not null;
    public bool ShowLibraryOption { get; }
    public bool HasCustomName => _type is not null && Current.CustomName is not null;
    public bool ShowResetName => HasDefinition && IsEditingName;
    public string HeaderTitle => IsChoosingForm ? Strings.SectionDefinitionChooseTitle : DisplayName;
    public string? LibraryError => _saveError;
    public bool HasLibraryError => LibraryError is not null;
    private string LibraryName => IsEditingName ? PendingName.Trim() : DisplayName;
    private SectionLibraryEntry? ExistingLibraryEntry => string.IsNullOrWhiteSpace(LibraryName) ? null
        : _library?.Entries.FirstOrDefault(e => StringComparer.OrdinalIgnoreCase.Equals(e.Name, LibraryName));
    public bool IsInLibrary => HasValidLibraryDraft && ExistingLibraryEntry is { } entry
        && ProjectState.SectionContentEquals(entry.Section, _draftSection!);
    public bool HasLibraryNameConflict => HasValidLibraryDraft && ExistingLibraryEntry is not null && !IsInLibrary;
    public string LibraryActionLabel => IsInLibrary ? Strings.InLibrary : Strings.SaveToLibrary;
    public string? LibraryMessage => HasLibraryNameConflict ? Strings.LibraryNameTaken
        : LibraryError == Strings.LibrarySaveFailed ? Strings.LibrarySaveFailedShort : LibraryError;
    public bool HasLibraryMessage => !string.IsNullOrEmpty(LibraryMessage);
    public IReadOnlyList<SectionDefinitionPreset> LibraryEntries => _libraryEntries;
    public bool IsLibraryEmpty => _libraryEntries.Count == 0 && _library?.Error is null && _library is not null;
    private bool HasCommittedInputs => HasDefinition && _section is not null
        && Parameters.All(p => !p.IsPending && !p.HasError);
    private bool HasValidLibraryDraft => HasDefinition && _draftSection is not null
        && (_pendingCount > 0 || HasCommittedInputs);
    public bool CanSaveLibrary => ShowLibraryAction && HasValidLibraryDraft && !IsBusy
        && !string.IsNullOrWhiteSpace(LibraryName) && ExistingLibraryEntry is null;
    private FormDraft Current => _drafts[_type!.Value];
    public SetupChoice<ManualAxisConfiguration> Configuration
    {
        get => Configurations.Single(c => c.Value == (_type is null ? ManualAxisConfiguration.Y : Current.Configuration));
        set
        {
            if (!IsManual || value is null || !Configurations.Contains(value) || Current.Configuration == value.Value || IsBusy) return;
            var before = CaptureHistory();
            Current.ManualAxisSelections[Current.Configuration] = Current.Axis;
            Current.Configuration = value.Value;
            Current.Axis = Current.ManualAxisSelections.GetValueOrDefault(value.Value);
            EnsureInputs(); NormalizeAxis(); RefreshInputs(); Recalculate(null);
            RecordHistory(before);
        }
    }
    public IReadOnlyList<AxisChoice> AvailableAxes => _type is null ? [] : AxesForCurrent().Select(a => new AxisChoice(a)).ToArray();
    public SectionAxisDesignation? SelectedAxis
    {
        get => _type is null || _draftSection is null || _draftValueChanged ? null : Current.Axis;
        set { if (value is { } axis) SelectAxis(axis); }
    }
    public bool SelectAxis(SectionAxisDesignation axis)
    {
        if (!HasDefinition || IsBusy || !RequiresAxisSelection || !AxesForCurrent().Contains(axis)
            || !CommitPendingInput() || !HasCommittedInputs || !NeedsAxisSelection(_section!)) return false;
        if (Current.Axis == axis) return true;
        var before = CaptureHistory();
        Current.Axis = axis;
        if (IsManual) Current.ManualAxisSelections[Current.Configuration] = axis;
        Refresh(); RecordHistory(before);
        return true;
    }
    public SectionAxisDesignation ResultAxis => SelectedAxis is { } selected && AxesForCurrent().Contains(selected)
        ? selected : AxesForCurrent()[0];
    private void InstallationChanged(SectionDefinitionInput input, bool committed)
    {
        var before = committed ? _beforeInputChange : null;
        if (committed) _beforeInputChange = null;
        Refresh(refreshLibraryEntries: false);
        if (before is not null) RecordHistory(before);
    }
    public bool IsInstalled => InstallationInput is not null && !IsManual;
    public bool ShowLegacyAxisValues => !IsManual && !IsInstalled;
    public bool ShowInstallationControls => IsInstalled && _type is not (SectionEditorType.Circle or SectionEditorType.CircularHollow);
    public bool DiscreteInstallation { get; private set; }
    // The angle input while it describes the current form.
    private SectionDefinitionInput? ActiveInstallation => IsInstalled ? InstallationInput : null;
    public SectionInstallation? PreviewInstallation => ActiveInstallation is { } input
        ? ShowInstallationControls && input.IsPending && input.TryParsePendingValue(out var pending)
            ? SectionInstallation.FromRadians(pending) : _confirmedInstallation
        : null;

    // Whether the section and its description may join the other segments; the single rule is Core's.
    private bool Fits(ISectionDefinition section, SegmentBending bending) => _otherSections is null
        || BendingCompatibility.Evaluate(BeamMechanics.GlobalBending, _otherSections.Append(new(section, bending))).IsValid;
    private SegmentBending PendingBending => PreviewInstallation is { } angle
        ? new SegmentBending.InstalledGeometry(angle) : new SegmentBending.PlanarAxis(ResultAxis);
    private bool IsPendingCompatible => _draftSection is null || Fits(_draftSection, PendingBending);

    /// <summary>
    /// The validated orientations offered while a manual section elsewhere requires a decoupled one. Principal and
    /// quarter-turn candidates are re-evaluated by their actual tensor; none is applied without being chosen.
    /// </summary>
    public IReadOnlyList<InstallationChoice> OrientationChoices { get; private set; } = [];
    public string? CompatibilityMessage { get; private set; }
    public bool HasCompatibilityMessage => CompatibilityMessage is not null;
    public bool NeedsOrientationChoice => HasCompatibilityMessage && OrientationChoices.Count > 0;

    private void RefreshCompatibility()
    {
        DiscreteInstallation = ShowInstallationControls && InstallationSelection.RequiresDiscrete(_othersManual, _draftSection);
        IReadOnlyList<InstallationChoice> choices = [];
        string? message = null;
        if (HasDefinition && DiscreteInstallation && _draftSection is IGeometricSectionDefinition geometric)
            choices = InstallationSelection.Choices(geometric, PreviewInstallation, Presentation);
        if (HasDefinition && !IsPendingCompatible)
            message = IsManual ? Strings.ManualBlockedByCoupled
                : choices.Count > 0 ? Strings.OrientationCoupled : Strings.NoCompatibleOrientation;
        if (!OrientationChoices.SequenceEqual(choices)) { OrientationChoices = choices; Notify(nameof(OrientationChoices)); }
        CompatibilityMessage = message;
        foreach (var name in new[] { nameof(CompatibilityMessage), nameof(HasCompatibilityMessage), nameof(NeedsOrientationChoice) }) Notify(name);
    }

    private void LoadInstallation(SectionInstallation angle)
    {
        Current.Installation = _confirmedInstallation = angle;
        InstallationInput!.Load(angle.Radians);
    }

    public void ChooseOrientation(InstallationChoice choice)
    {
        if (IsBusy || !IsInstalled || !OrientationChoices.Contains(choice)) return;
        EndInstallationGesture();
        var before = CaptureHistory();
        LoadInstallation(choice.Installation);
        Refresh(refreshLibraryEntries: false);
        RecordHistory(before);
    }
    public InstalledSectionProjection? InstalledProjection { get; private set; }
    public TechnicalText InstalledIyLabel => Strings.SectionDefinitionInertia + " " + TechnicalSymbols.Inertia("y");
    public TechnicalText InstalledIzLabel => Strings.SectionDefinitionInertia + " " + TechnicalSymbols.Inertia("z");
    public TechnicalText InstalledIyzLabel => Strings.SectionDefinitionProductInertia + " " + TechnicalSymbols.Inertia()
        + new TechnicalText(new TechnicalRun("yz", TechnicalPosition.Subscript, TechnicalRole.Variable));
    public string InstalledIy => InstalledProjection is { } p ? Format(p.Iy.MetersToTheFourth, QuantityKind.SecondMomentOfArea) : "—";
    public string InstalledIz => InstalledProjection is { } p ? Format(p.Iz.MetersToTheFourth, QuantityKind.SecondMomentOfArea) : "—";
    public string InstalledIyz => InstalledProjection is { } p ? Format(p.Iyz.MetersToTheFourth, QuantityKind.SecondMomentOfArea) : "—";
    public bool AxesEquivalent => HasDefinition && _draftSection is not null && HaveEquivalentAxes(_draftSection);
    private static bool HaveEquivalentAxes(ISectionDefinition section) => section.Axes.Count == 2
        && HaveEquivalentProperties(section.Axes[0], section.Axes[1]);
    private static bool NeedsAxisSelection(ISectionDefinition section) => section.Axes.Count > 1 && !HaveEquivalentAxes(section);
    public bool RequiresAxisSelection => !IsManagement && !IsInstalled && HasDefinition && _draftSection is not null && NeedsAxisSelection(_draftSection);
    public static bool NearlyEqual(double first, double second) => first == second || Math.Abs(first - second) / Math.Max(Math.Abs(first), Math.Abs(second)) <= 1e-9;
    public static bool HaveEquivalentProperties(SectionAxisProperties first, SectionAxisProperties second) =>
        NearlyEqual(first.SecondMomentOfArea.MetersToTheFourth, second.SecondMomentOfArea.MetersToTheFourth)
        && NearlyEqual(first.PositiveSectionModulus.CubicMeters, second.PositiveSectionModulus.CubicMeters)
        && NearlyEqual(first.NegativeSectionModulus.CubicMeters, second.NegativeSectionModulus.CubicMeters);
    public string? HighlightedParameter { get => _highlight; set => Set(ref _highlight, value); }
    public IReadOnlyList<SectionDefinitionInput> Parameters => _type is null ? [] : Keys().Select(k => Current.Inputs[k]).ToArray();
    public IReadOnlyList<SectionDefinitionInput> GeometryInputs => IsManual ? [] : Parameters.OrderBy(p =>
        _type is SectionEditorType.Rectangle or SectionEditorType.RectangularHollow ? p.Key == "h" ? 0 : p.Key == "b" ? 1 : 2 : 0).ToArray();
    public IReadOnlyList<SectionDefinitionInput> ManualAreaInputs => IsManual ? [Current.Inputs["A"]] : [];
    public IReadOnlyList<SectionDefinitionInput> ManualInputs => IsManual ? Parameters : [];
    public SectionPreviewGeometry? Preview => _type is null ? null : Current.PendingPreview ?? Current.Preview;
    public bool PreviewIsStale => ShowPreview && Preview is not null && (_previewIsStale
        || ActiveInstallation is { } input && (input.IsPending ? !input.TryParsePendingValue(out _) : input.HasError));
    public ISectionDefinition? Section => _section;
    public bool HasValidSection => HasDefinition && _section is not null;
    public TechnicalText AreaLabel => Strings.SectionDefinitionArea + " " + TechnicalSymbols.Area;
    public string Area => _draftSection is null ? "—" : Format(_draftSection.Area.SquareMeters, QuantityKind.Area);
    public IReadOnlyList<SectionDefinitionAxisValue> AxisValues => _axisValues;
    private void RefreshAxisValues()
    {
        var blocks = new List<SectionDefinitionAxisValue>();
        if (ShowValues && !IsInstalled)
        {
            bool combined = !IsManual && (_draftSection is not null ? AxesEquivalent : _axisValues.Count == 1);
            foreach (var axis in combined ? AxesForCurrent().Take(1) : AxesForCurrent())
            {
                string key = (IsManual ? "manual-" : "calculated-") + axis + (combined ? "-combined" : "");
                if (!Current.Blocks.TryGetValue(key, out var block))
                {
                    block = new(axis, IsManual ? [Current.Inputs["I" + axis], Current.Inputs["W" + axis]] : []);
                    Current.Blocks[key] = block;
                }
                var properties = _draftSection?.GetAxis(axis);
                string letter = combined ? "" : axis.ToString().ToLowerInvariant();
                string heading = new AxisChoice(axis).Label;
                if (combined) heading = string.Join(" / ", AvailableAxes.Select(a => a.Label))
                    + (AxesEquivalent ? " · " + Strings.SectionDefinitionEquivalent : "");
                else if (AxesEquivalent) heading += " · " + Strings.SectionDefinitionEquivalent;
                else if (_draftSection?.Axes.Count == 2)
                {
                    var other = _draftSection.Axes.Single(a => a.AxisDesignation != axis);
                    double inertia = properties!.SecondMomentOfArea.MetersToTheFourth, otherInertia = other.SecondMomentOfArea.MetersToTheFourth;
                    if (!NearlyEqual(inertia, otherInertia)) heading += " · " + (inertia > otherInertia ? Strings.SectionDefinitionStrongAxis : Strings.SectionDefinitionWeakAxis);
                }
                block.Update(heading, Strings.SectionDefinitionInertia + " " + TechnicalSymbols.Inertia(letter),
                    Strings.SectionDefinitionModulus + " " + TechnicalSymbols.Modulus(letter, 1), Strings.SectionDefinitionModulus + " " + TechnicalSymbols.Modulus(letter, -1),
                    properties is null ? "—" : Format(properties.SecondMomentOfArea.MetersToTheFourth, QuantityKind.SecondMomentOfArea),
                    properties is null ? "—" : Format(properties.PositiveSectionModulus.CubicMeters, QuantityKind.SectionModulus),
                    properties is null ? "—" : Format(properties.NegativeSectionModulus.CubicMeters, QuantityKind.SectionModulus),
                    RequiresAxisSelection && SelectedAxis == axis, RequiresAxisSelection);
                blocks.Add(block);
            }
        }
        if (!_axisValues.SequenceEqual(blocks)) { _axisValues = blocks; Notify(nameof(AxisValues)); }
    }
    public bool CanConfirm => HasCommittedInputs && !IsBusy && !_editingName && !string.IsNullOrWhiteSpace(DisplayName)
        && (ActiveInstallation is not { } angle || !angle.IsPending && !angle.HasError)
        && (IsManagement || IsInstalled || !NeedsAxisSelection(_section!) || Current.Axis is not null) && IsPendingCompatible;
    private bool CanApply()
    {
        if (ActiveInstallation is { } angle && (angle.IsPending ? !angle.TryParsePendingValue(out _) : angle.HasError))
            return false;
        if (_pendingCount == 0 && ActiveInstallation?.IsPending != true) return CanConfirm;
        return HasDefinition && !IsBusy && !_editingName && !string.IsNullOrWhiteSpace(DisplayName)
            && _pendingCount <= 1 && _draftSection is not null && (!RequiresAxisSelection || SelectedAxis is not null)
            && IsPendingCompatible;
    }
    private bool CommitPendingInput()
    {
        var pending = Parameters.Where(p => p.IsPending).ToArray();
        return pending.Length == 0 || pending.Length == 1 && pending[0].Commit();
    }
    public ActionCommand ChangeFormCommand { get; }
    public ActionCommand EditNameCommand { get; }
    public ActionCommand ResetNameCommand { get; }
    public AsyncActionCommand SaveLibraryCommand { get; }
    public AsyncActionCommand ConfirmCommand { get; }
    public ActionCommand CancelCommand { get; }

    public void SelectForm(SectionEditorType type)
    {
        if (IsBusy || !Enum.IsDefined(type) || type == SectionEditorType.Manual && !CanChooseManual || !CommitName()) return;
        EndInstallationGesture();
        if (type is SectionEditorType.Circle or SectionEditorType.CircularHollow && InstallationInput is { } hidden && _confirmedInstallation is { } last)
            hidden.Load(last.Radians);
        // A typed angle is settled before its field disappears with the geometric form.
        if (type == SectionEditorType.Manual && ActiveInstallation?.IsPending == true) InstallationInput!.Commit();
        var before = CaptureHistory();
        bool switching = _type != type;
        _type = type; _choosing = false; _highlight = null; _saveError = null;
        if (!_drafts.ContainsKey(type)) _drafts[type] = new();
        if (switching && ShowInstallationControls)
        {
            _confirmedInstallation = Current.Installation ?? SectionInstallation.Zero;
            InstallationInput!.Load(_confirmedInstallation.Value.Radians);
        }
        EnsureInputs(); NormalizeAxis(); RefreshInputs(); Recalculate(null);
        RecordHistory(before);
    }
    private void NormalizeAxis() { if (Current.Axis is { } axis && !AxesForCurrent().Contains(axis)) Current.Axis = null; }
    private IReadOnlyList<SectionAxisDesignation> AxesForCurrent() => IsManual ? Current.Configuration switch
    {
        ManualAxisConfiguration.Y => [SectionAxisDesignation.Y], ManualAxisConfiguration.Z => [SectionAxisDesignation.Z],
        ManualAxisConfiguration.U => [SectionAxisDesignation.U], ManualAxisConfiguration.V => [SectionAxisDesignation.V],
        ManualAxisConfiguration.YZ => [SectionAxisDesignation.Y, SectionAxisDesignation.Z], _ => [SectionAxisDesignation.U, SectionAxisDesignation.V]
    } : _type == SectionEditorType.Angle ? [SectionAxisDesignation.U, SectionAxisDesignation.V] : [SectionAxisDesignation.Y, SectionAxisDesignation.Z];
    private string[] Keys() => IsManual ? new[] { "A" }.Concat(AxesForCurrent().SelectMany(a => new[] { "I"+a, "W"+a })).ToArray()
        : SectionPreviewGeometryResolver.ParameterKeys(_type!.Value);
    private void EnsureInputs()
    {
        foreach (var key in Keys())
        {
            if (Current.Inputs.ContainsKey(key)) continue;
            var quantity = !IsManual ? QuantityKind.SectionDimension : key == "A" ? QuantityKind.Area
                : key.StartsWith('I') ? QuantityKind.SecondMomentOfArea : QuantityKind.SectionModulus;
            Current.Inputs[key] = new(key, Presentation.Profile[quantity], InputChanged, key == "r", InputLabel(key), () => IsBusy);
            Current.Inputs[key].BeforeCommittedValueChange += () => _beforeInputChange = CaptureHistory();
        }
    }
    private TechnicalText InputLabel(string key)
    {
        var symbol = TechnicalSymbols.SectionInput(key);
        string description = key switch
        {
            "A" => Strings.SectionDefinitionArea, _ when key.StartsWith('I') => Strings.SectionDefinitionInertia,
            _ when key.StartsWith('W') => Strings.SectionDefinitionModulus,
            "h" => Strings.SectionDefinitionHeight,
            "b" => _type == SectionEditorType.TSection ? Strings.SectionDefinitionFlangeWidth : Strings.SectionDefinitionWidth,
            "d" => Strings.SectionDefinitionDiameter, "D" => Strings.SectionDefinitionOuterDiameter,
            "t" => _type == SectionEditorType.Angle ? Strings.SectionDefinitionThickness : Strings.SectionDefinitionWallThickness,
            "tw" => Strings.SectionDefinitionWebThickness, "tf" => Strings.SectionDefinitionFlangeThickness,
            "r" => _type == SectionEditorType.RectangularHollow ? Strings.SectionDefinitionOuterRadius : Strings.SectionDefinitionInnerRadius,
            _ => symbol.PlainText
        };
        return description + " " + symbol;
    }
    private void InputChanged(SectionDefinitionInput input, bool committed)
    {
        if (committed)
        {
            var before = _beforeInputChange; _beforeInputChange = null;
            _saveError = null;
            if (input.LastCommitChangedValue)
            {
                Current.Axis = null;
                // A is shared by all configurations; axis inputs affect every configuration containing that axis.
                foreach (var configuration in Current.ManualAxisSelections.Keys.ToArray())
                    if (input.Key == "A" || configuration.ToString().Contains(input.Key[^1])) Current.ManualAxisSelections[configuration] = null;
            }
            Recalculate(input);
            // A confirmed SI-value change is undoable even when its geometry is invalid.
            if (before is not null) RecordHistory(before);
        }
        else
        {
            UpdateDraft(); Refresh(refreshLibraryEntries: false);
        }
    }
    private void Recalculate(SectionDefinitionInput? source)
    {
        _section = null;
        Current.Preview = Current.PendingPreview ?? Current.Preview;
        Current.PendingPreview = null;
        foreach (var input in Parameters) input.SetGeometryError(null);
        var values = Parameters.Where(p => p.ConfirmedValue is not null).ToDictionary(p => p.Key, p => p.ConfirmedValue!.Value);
        if (Parameters.Any(p => p.HasParseError)) { UpdateDraft(); Refresh(); return; }
        try
        {
            var result = EvaluateValues(values);
            _section = result.Section; Current.Preview = result.Preview;
            UpdateAutomaticName(values);
        }
        catch (PreviewGeometryException error) { MarkGeometryError(error.Key, source); }
        catch (ArgumentException error) { MarkGeometryError(error.ParamName, source); }
        UpdateDraft(); Refresh();
    }
    private (ISectionDefinition? Section, SectionPreviewGeometry? Preview) EvaluateValues(Dictionary<string, double> values)
    {
        if (values.Count != Parameters.Count)
            return (null, IsManual ? null : SectionPreviewGeometryResolver.Resolve(_type!.Value, values));
        var section = ConstructSection(values);
        return (section, section is IParametricSectionDefinition parametric
            ? SectionPreviewGeometryResolver.FromSection(_type!.Value, values, parametric) : null);
    }
    private void UpdateDraft()
    {
        _draftSection = _section; _draftName = null; _draftValueChanged = false;
        var parameters = Parameters;
        var pending = parameters.Where(p => p.IsPending).ToArray();
        _pendingCount = pending.Length;
        _previewIsStale = parameters.Any(p => p.HasError);
        if (pending.Length == 0) { if (_type is not null) Current.PendingPreview = null; return; }
        _draftSection = null; _previewIsStale = true;
        if (pending.Length != 1 || !pending[0].TryParsePendingValue(out var value)
            || parameters.Any(p => !p.IsPending && p.HasParseError)) return;
        var values = parameters.Where(p => !p.IsPending && p.ConfirmedValue is not null)
            .ToDictionary(p => p.Key, p => p.ConfirmedValue!.Value);
        values[pending[0].Key] = value;
        try
        {
            var result = EvaluateValues(values);
            _draftSection = result.Section;
            _draftValueChanged = pending[0].ConfirmedValue != value;
            _draftName = AutomaticName(values, _draftSection);
            if (result.Preview is { } preview)
                Current.PendingPreview = preview with { Dimensions = preview.Dimensions.ToDictionary(p => p.Key,
                    p => p.Key == pending[0].Key ? p.Value with { IsConfirmed = false, IsPending = true } : p.Value) };
            _previewIsStale = false;
        }
        catch (PreviewGeometryException) { }
        catch (ArgumentException) { }
    }
    private void MarkGeometryError(string? parameter, SectionDefinitionInput? source)
    {
        string? key = parameter switch
        {
            "width" => "b", "height" => "h", "diameter" => "d", "outerDiameter" => "D", "wallThickness" or "thickness" => "t",
            "webThickness" => "tw", "flangeThickness" => "tf", "radius" or "outerRadius" or "innerRadius" => "r", _ => parameter
        };
        var input = source ?? Parameters.FirstOrDefault(p => p.Key == key) ?? Parameters.FirstOrDefault(p => p.HasInteracted);
        if (input is null) return;
        var message = key switch
        {
            "t" => Strings.SectionDefinitionThicknessError, "tw" => Strings.SectionDefinitionWebError,
            "tf" => Strings.SectionDefinitionFlangeError, "r" => Strings.SectionDefinitionRadiusError,
            _ => Strings.InvalidSectionGeometry
        };
        input.SetGeometryError(message);
    }
    private ISectionDefinition ConstructSection(Dictionary<string, double> v)
    {
        Length L(string key) => Length.FromMeters(v[key]);
        ManualSectionAxis Axis(SectionAxisDesignation axis) => new(axis,
            SecondMomentOfArea.FromMetersToTheFourth(v["I"+axis]), SectionModulus.FromCubicMeters(v["W"+axis]));
        return _type switch
        {
            SectionEditorType.Rectangle => new RectangleSectionGeometry(L("b"),L("h")),
            SectionEditorType.RectangularHollow => new RectangularHollowSectionGeometry(L("b"),L("h"),L("t"),L("r")),
            SectionEditorType.Circle => new CircleSectionGeometry(L("d")),
            SectionEditorType.CircularHollow => new CircularHollowSectionGeometry(L("D"),L("t")),
            SectionEditorType.ISection => new ISectionGeometry(L("h"),L("b"),L("tw"),L("tf"),L("r")),
            SectionEditorType.USection => new USectionGeometry(L("h"),L("b"),L("tw"),L("tf"),L("r")),
            SectionEditorType.TSection => new TSectionGeometry(L("h"),L("b"),L("tw"),L("tf"),L("r")),
            SectionEditorType.Angle => new AngleSectionGeometry(L("b"),L("h"),L("t"),L("r")),
            SectionEditorType.Manual => new ManualSectionDefinition(SpanDraft.Core.Units.Area.FromSquareMeters(v["A"]),
                Axis(AxesForCurrent()[0]), AxesForCurrent().Count == 2 ? Axis(AxesForCurrent()[1]) : null),
            _ => throw new InvalidOperationException()
        };
    }
    private void UpdateAutomaticName(Dictionary<string, double> values) => Current.AutomaticName = AutomaticName(values, _section);
    private string AutomaticName(Dictionary<string, double> values, ISectionDefinition? section)
    {
        if (section is not null) return SectionDisplay.Name(section, Presentation);
        if (IsManual) return Strings.SectionDefinitionCustomName;
        string[] main = SectionPreviewGeometryResolver.ParameterKeys(_type!.Value).Where(k => k != "r").ToArray();
        var name = SelectedFormName;
        if (main.All(values.ContainsKey))
        {
            var unit = Presentation.Profile[QuantityKind.SectionDimension];
            name += " " + (_type is SectionEditorType.Circle or SectionEditorType.CircularHollow ? "Ø" : "")
                + SectionDisplay.Dimensions(main.Select(k => values[k]), unit, Presentation);
            if (values.TryGetValue("r", out double radius) && radius > 0) name += SectionDisplay.RadiusSuffix(radius, unit, Presentation);
        }
        return name;
    }
    public void BeginNameEdit() { if (!HasDefinition || IsBusy) return; _pendingName = DisplayName; _editingName = true; _nameError = null; Refresh(); }
    public bool CommitName()
    {
        if (IsBusy) return false;
        if (!IsEditingName) return true;
        string name = PendingName.Trim();
        if (string.IsNullOrWhiteSpace(name)) { _nameError = Strings.SectionDefinitionNameRequired; Refresh(); return false; }
        var before = CaptureHistory();
        if (!string.Equals(name, DisplayName, StringComparison.Ordinal)) Current.CustomName = name;
        _editingName = false; _nameError = null; _saveError = null; Refresh(); RecordHistory(before); return true;
    }
    public void CancelNameEdit() { if (IsBusy) return; _editingName = false; _nameError = null; Refresh(); }
    public void ResetName()
    {
        if (!HasDefinition || IsBusy) return;
        var before = CaptureHistory();
        Current.CustomName = null; _editingName = false; _nameError = null; _saveError = null;
        UpdateAutomaticName(Parameters.Where(p => p.ConfirmedValue is not null).ToDictionary(p => p.Key, p => p.ConfirmedValue!.Value));
        Refresh(); RecordHistory(before);
    }
    private readonly Func<SectionLibraryEntry, Task<string?>>? _saveTemplate;
    internal Func<Task>? RequestBack { get; set; }
    internal bool IsWriting => _busy;
    public bool IsManagement => _saveTemplate is not null;
    internal string? TargetTitle { get; init; }
    public string ConfirmLabel => IsManagement ? Strings.Save : Strings.UseFor(TargetTitle);
    public string Scope => Strings.ScopeFor(TargetTitle);

    public async Task<bool> ConfirmAsync()
    {
        EndInstallationGesture();
        if (!CanApply() || !CommitPendingInput() || ActiveInstallation?.Commit() == false) return false;
        if (!CanConfirm || _section is not { } section) return false;
        SegmentBending bending = ActiveInstallation is not null && _confirmedInstallation is { } angle
            ? new SegmentBending.InstalledGeometry(angle)
            : new SegmentBending.PlanarAxis(ResultAxis);
        if (!Fits(section, bending)) return false;
        if (_saveTemplate is not null)
        {
            _busy = true;
            Refresh();
            try { _saveError = await _saveTemplate(new SectionLibraryEntry(DisplayName, section)); }
            finally { _busy = false; Refresh(); }
            if (_saveError is not null) return false;
        }
        CloseRequested?.Invoke(new SectionDefinitionResult(section, bending, DisplayName, !HasCustomName));
        return true;
    }
    public async Task<bool> SaveLibraryAsync()
    {
        if (!CanSaveLibrary || !CommitPendingInput() || !HasCommittedInputs
            || !CommitName() || _section is not { } section) return false;
        string name = DisplayName;
        _saveError = _library?.CanSave != true ? _library?.Error ?? Strings.SectionLibraryUnavailable
            : _library.ContainsName(name) ? Strings.LibraryNameConflict : null;
        if (_saveError is not null) { Refresh(); return false; }
        _busy = true; Refresh();
        try
        {
            _saveError = await _library!.SaveAsync(new SectionLibraryEntry(name, section));
            return _saveError is null;
        }
        finally { _busy = false; Refresh(); }
    }
    public async Task DeletePresetAsync(SectionLibraryEntry entry)
    {
        if (IsBusy || _library?.Entries.Contains(entry) != true) return;
        _saveError = _library.CanSave ? null : _library.Error ?? Strings.SectionLibraryUnavailable;
        if (_saveError is not null) { Refresh(); return; }
        _busy = true; Refresh();
        try { _saveError = await _library.DeleteAsync(entry); }
        finally { _busy = false; Refresh(); }
    }
    public void LoadPreset(SectionLibraryEntry entry)
    {
        if (IsBusy || !HasDefinition || _library?.Entries.Contains(entry) != true) return;
        var section = SectionDefinitionCompatibility.Normalize(entry.Section);
        if (FormOf(section) != _type) return;
        var before = CaptureHistory();
        var values = PresetValues(section);
        if (IsManual)
        {
            Current.ManualAxisSelections[Current.Configuration] = Current.Axis;
            Current.Configuration = ManualConfiguration(section);
        }
        EnsureInputs();
        foreach (var value in values) Current.Inputs[value.Key].Load(value.Value);
        NormalizeAxis();
        if (IsManual) Current.ManualAxisSelections[Current.Configuration] = Current.Axis;
        if (ShowInstallationControls && section is IGeometricSectionDefinition geometry)
            LoadInstallation(InstallationSelection.Initial(geometry, _othersManual, Current.Installation));
        Current.CustomName = entry.Name;
        _editingName = false; _nameError = null;
        _highlight = null; _saveError = null;
        RefreshInputs(); Recalculate(null); RecordHistory(before);
    }
    private static ManualAxisConfiguration ManualConfiguration(ISectionDefinition section) => section.Axes.Count == 2
        ? section.Axes[0].AxisDesignation == SectionAxisDesignation.Y ? ManualAxisConfiguration.YZ : ManualAxisConfiguration.UV
        : Enum.Parse<ManualAxisConfiguration>(section.Axes[0].AxisDesignation.ToString());
    internal static SectionEditorType FormOf(ISectionDefinition section) => section is IParametricSectionDefinition p
        ? Enum.Parse<SectionEditorType>(p.ShapeKind.ToString()) : SectionEditorType.Manual;
    internal static Dictionary<string, double> PresetValues(ISectionDefinition section)
    {
        (string Key, double Value)[] values = section switch
        {
            RectangleSectionGeometry s => [("b", s.Width.Meters), ("h", s.Height.Meters)],
            RectangularHollowSectionGeometry s => [("b", s.Width.Meters), ("h", s.Height.Meters), ("t", s.WallThickness.Meters), ("r", s.OuterRadius.Meters)],
            CircleSectionGeometry s => [("d", s.Diameter.Meters)],
            CircularHollowSectionGeometry s => [("D", s.OuterDiameter.Meters), ("t", s.WallThickness.Meters)],
            ISectionGeometry s => [("h", s.Height.Meters), ("b", s.Width.Meters), ("tw", s.WebThickness.Meters), ("tf", s.FlangeThickness.Meters), ("r", s.Radius.Meters)],
            USectionGeometry s => [("h", s.Height.Meters), ("b", s.Width.Meters), ("tw", s.WebThickness.Meters), ("tf", s.FlangeThickness.Meters), ("r", s.Radius.Meters)],
            TSectionGeometry s => [("h", s.Height.Meters), ("b", s.Width.Meters), ("tw", s.WebThickness.Meters), ("tf", s.FlangeThickness.Meters), ("r", s.Radius.Meters)],
            AngleSectionGeometry s => [("b", s.Width.Meters), ("h", s.Height.Meters), ("t", s.Thickness.Meters), ("r", s.InnerRadius.Meters)],
            _ => [("A", section.Area.SquareMeters)]
        };
        var result = values.ToDictionary(v => v.Key, v => v.Value);
        if (section is ManualSectionDefinition)
            foreach (var axis in section.Axes)
            {
                result["I" + axis.AxisDesignation] = axis.SecondMomentOfArea.MetersToTheFourth;
                result["W" + axis.AxisDesignation] = axis.PositiveSectionModulus.CubicMeters;
            }
        return result;
    }
    private void RefreshLibraryEntries()
    {
        var entries = (_library?.Entries ?? []).Where(e => FormOf(SectionDefinitionCompatibility.Normalize(e.Section)) == _type)
            .Select(e =>
            {
                var section = SectionDefinitionCompatibility.Normalize(e.Section);
                var values = PresetValues(section);
                string summary = IsManual ? string.Join(" / ", section.Axes.Select(a => new AxisChoice(a.AxisDesignation).Label))
                    + " · " + SectionDisplay.Property(section, section.Area.SquareMeters, QuantityKind.Area, Presentation)
                    : SectionDisplay.Dimensions(values.Values, Presentation.Profile[QuantityKind.SectionDimension], Presentation);
                return new SectionDefinitionPreset(e, summary);
            }).ToArray();
        if (!_libraryEntries.SequenceEqual(entries)) { _libraryEntries = entries; Notify(nameof(LibraryEntries)); }
    }
    // Manual sections store their properties (given values); geometric forms derive them (results).
    private string Format(double value, QuantityKind kind) => SectionDisplay.Property(IsManual, value, kind, Presentation);
    private void RefreshInputs()
    { Notify(nameof(Parameters)); Notify(nameof(GeometryInputs)); Notify(nameof(ManualInputs)); Notify(nameof(ManualAreaInputs)); }
    private void RefreshLibraryAction()
    {
        foreach (var property in new[] { nameof(ShowLibraryAction), nameof(CanSaveLibrary), nameof(IsInLibrary),
            nameof(HasLibraryNameConflict), nameof(LibraryActionLabel), nameof(LibraryMessage), nameof(HasLibraryMessage) }) Notify(property);
        SaveLibraryCommand.Refresh();
    }
    private void Refresh(bool refreshLibraryEntries = true)
    {
        // Preview the default as soon as the last dimension parses. Once the form is
        // complete, further dimension edits must not silently rotate the installation.
        if (HasDefinition && ShowInstallationControls && Current.Installation is null &&
            InstallationInput is { IsPending: false, HasError: false } input)
        {
            var initial = _draftSection is IGeometricSectionDefinition geometry
                ? InstallationSelection.Initial(geometry, _othersManual) : SectionInstallation.Zero;
            if (_confirmedInstallation != initial)
            {
                _confirmedInstallation = initial;
                input.Load(initial.Radians);
            }
            if (_section is not null && _pendingCount == 0) Current.Installation = initial;
        }
        InstalledProjection = PreviewInstallation is { } angle && _draftSection is IGeometricSectionDefinition section
            ? InstalledSectionTensor.For(section, angle).Projection : null;
        RefreshAxisValues();
        if (refreshLibraryEntries) RefreshLibraryEntries();
        RefreshCompatibility();
        foreach (var property in new[] { nameof(Type), nameof(IsChoosingForm), nameof(HasDefinition), nameof(IsManual), nameof(HasPreview),
            nameof(ValuesTitle), nameof(SelectedFormName), nameof(SelectedFormType), nameof(IsBusy), nameof(IsEditingName), nameof(DisplayName), nameof(PendingName), nameof(NameError),
            nameof(HasNameError), nameof(LibraryError), nameof(HasLibraryError), nameof(Configuration), nameof(AvailableAxes), nameof(SelectedAxis),
            nameof(HasRadius), nameof(Preview), nameof(PreviewIsStale), nameof(Section), nameof(HasValidSection),
            nameof(Area), nameof(CanConfirm), nameof(LayoutState), nameof(ShowPreview), nameof(ShowValues),
            nameof(ShowConfirm), nameof(IsLibraryEmpty),
            nameof(HasCustomName), nameof(ShowResetName), nameof(HeaderTitle), nameof(AxesEquivalent), nameof(RequiresAxisSelection),
            nameof(IsInstalled), nameof(ShowLegacyAxisValues), nameof(ShowInstallationControls), nameof(DiscreteInstallation), nameof(CanChooseManual), nameof(IsManualBlocked), nameof(ShowManualIdealization),
            nameof(PreviewInstallation), nameof(InstalledProjection), nameof(InstalledIy), nameof(InstalledIz), nameof(InstalledIyz) }) Notify(property);
        ChangeFormCommand.Refresh(); EditNameCommand.Refresh(); ResetNameCommand.Refresh();
        RefreshLibraryAction(); ConfirmCommand.Refresh(); CancelCommand.Refresh();
        RefreshHistoryAvailability();
    }
}
