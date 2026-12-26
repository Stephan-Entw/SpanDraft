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
    // A section and the sketch drawn from it, always from the same evaluation.
    private sealed record ValidState(ISectionDefinition Section, SectionPreviewGeometry Preview, double[]? ConfirmedValues = null);
    private sealed class FormDraft
    {
        // The geometry of a contour, which is taken over as a whole and has no inputs.
        public ContourSectionDefinition? Contour { get; set; }
        // Whether the contour is the opened one or was imported in its place, so that it stays installed as the segment is.
        public bool KeepsInstallation { get; set; }
        public string AutomaticName { get; set; } = "";
        public Dictionary<string, SectionDefinitionInput> Inputs { get; } = [];
        public Dictionary<ManualAxisConfiguration, SectionAxisDesignation?> ManualAxisSelections { get; } = [];
        public ManualAxisConfiguration Configuration { get; set; } = ManualAxisConfiguration.Y;
        public SectionAxisDesignation? Axis { get; set; }
        public Dictionary<string, SectionDefinitionAxisValue> Blocks { get; } = [];
        public SectionPreviewGeometry? Preview { get; set; }
        public SectionPreviewGeometry? PendingPreview { get; set; }
        // The last valid state shown for this form, and the last one of its confirmed values alone.
        public ValidState? LastValid { get; set; }
        public ValidState? ConfirmedValid { get; set; }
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
    // The name belongs to the entry, not to one of its forms.
    private string? _customName;
    // The generated name a library entry was stored with: it stays the automatic name while the definition is unchanged.
    internal sealed record StoredName(ISectionDefinition Section, string Name);
    private StoredName? _stored;
    private int _pendingCount;
    private bool _draftValueChanged, _previewIsStale;
    private IReadOnlyList<SectionDefinitionAxisValue> _axisValues = [];
    private IReadOnlyList<SectionDefinitionPreset> _libraryEntries = [];
    // Installed geometry instead of a chosen bending axis, and what the session was opened with.
    private readonly bool _installed;
    private SectionEditorType? _openedForm;
    private ContourSectionDefinition? _openedContour;
    private SectionInstallation? _openedInstallation;
    // Global bending: the confirmed sections of the other segments. Null for the single representation of a legacy
    // project or of a session without a project.
    private readonly IReadOnlyList<SectionDescription>? _otherSections;
    private readonly bool _othersManual, _othersCoupled;
    public bool CanChooseManual => _otherSections is null ? !_installed : !_othersCoupled;
    public bool IsManualBlocked => _otherSections is not null && _othersCoupled;
    public bool ShowManualIdealization => _otherSections is not null && IsManual;

    public SectionDefinitionViewModel(ResultPresentationOptions? presentation = null, ISectionDefinitionLibrary? library = null,
        bool showLibraryOption = true, SectionDefinitionInitialState? initialState = null, Func<bool>? preserveInputs = null,
        Func<bool>? isWorkspaceBusy = null,
        IReadOnlyList<SectionDescription>? otherSections = null,
        Func<SectionLibraryEntry, Task<string?>>? saveTemplate = null, SectionEditorMode mode = SectionEditorMode.ProjectDefinition)
    {
        if ((mode == SectionEditorMode.LibraryEntry) != (saveTemplate is not null))
            throw new ArgumentException("A library entry editor needs a save path and a project definition editor must not have one.", nameof(mode));
        Mode = mode;
        if (otherSections is not null)
        {
            _otherSections = otherSections;
            var others = BendingCompatibility.Evaluate(BeamMechanics.GlobalBending, otherSections);
            if (!others.IsValid) throw new ArgumentException("The other sections do not form a compatible beam.", nameof(otherSections));
            (_othersManual, _othersCoupled) = (others.HasManual, others.HasCoupled);
        }
        _installed = otherSections is not null || initialState?.Bending is SegmentBending.InstalledGeometry;
        _presentation = presentation ?? ResultPresentationOptions.Default; _library = library;
        _preserveInputs = preserveInputs;
        _isWorkspaceBusy = isWorkspaceBusy;
        _saveTemplate = saveTemplate;
        ShowLibraryOption = showLibraryOption;
        Forms = AvailableForms();
        _choicesWithManual = [.. Forms, new(SectionEditorType.Manual, Strings.ShapeManual)];
        Configurations = new[]
        {
            new SetupChoice<ManualAxisConfiguration>(ManualAxisConfiguration.Y, "y-y"), new(ManualAxisConfiguration.Z, "z-z"),
            new(ManualAxisConfiguration.U, "u-u"), new(ManualAxisConfiguration.V, "v-v"),
            new(ManualAxisConfiguration.YZ, "y-y / z-z"), new(ManualAxisConfiguration.UV, "u-u / v-v")
        };
        ChangeFormCommand = new(() => { if (CommitName()) { _choosing = true; Refresh(); } }, () => !IsBusy);
        EditNameCommand = new(BeginNameEdit, () => HasDefinition && !IsBusy);
        ResetNameCommand = new(ResetName, () => HasDefinition && !IsContour && !IsBusy);
        CommitNameCommand = new(() => CommitName(), () => HasDefinition && !IsBusy);
        SaveLibraryCommand = new(SaveLibraryAsync, () => CanSaveLibrary);
        ConfirmCommand = new(ConfirmAsync, CanApply);
        ReimportCommand = new(ReimportAsync, () => IsContour && !IsBusy && ImportSection is not null);
        CancelCommand = new(() => { CancelErrorReveal(); CloseRequested?.Invoke(null); }, () => !IsBusy);
        if (initialState is not null) Initialize(initialState);
        _baseline = CaptureHistory();
    }

    private void Initialize(SectionDefinitionInitialState initial)
    {
        ArgumentNullException.ThrowIfNull(initial.Section);
        var section = SectionDefinitionCompatibility.Normalize(initial.Section);
        if (initial.Bending is SegmentBending.PlanarAxis initialPlanar)
            section.GetAxis(initialPlanar.Axis);
        if (initial.DisplayName is { } name && (string.IsNullOrWhiteSpace(name) || name != name.Trim()))
            throw new ArgumentException("Section display names must be nonempty and trimmed.", nameof(initial));
        _type = SectionForms.Of(section); _choosing = false;
        _drafts[_type.Value] = new() { Configuration = section is ManualSectionDefinition
            ? ManualConfiguration(section) : ManualAxisConfiguration.Y, Axis = (initial.Bending as SegmentBending.PlanarAxis)?.Axis };
        _openedForm = _type;
        Current.Contour = _openedContour = section as ContourSectionDefinition;
        Current.KeepsInstallation = IsContour;
        _openedInstallation = (initial.Bending as SegmentBending.InstalledGeometry)?.Installation;
        if (initial.StoredAutomaticName is { } stored)
        {
            if (initial.DisplayName is not null || string.IsNullOrWhiteSpace(stored) || stored != stored.Trim())
                throw new ArgumentException("A stored automatic name is nonempty, trimmed and excludes a chosen name.", nameof(initial));
            _stored = new(section, stored);
        }
        _customName = initial.DisplayName;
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
    /// <summary>All shapes of the library editor: the parametric forms and "Benutzerdefiniert".</summary>
    public IReadOnlyList<SectionDefinitionForm> ShapeChoices => IsManagement || CanChooseManual || IsManual
        ? _choicesWithManual : Forms;
    // Both lists and their entries live as long as the editor: a ComboBox keeps its selection only for the same objects.
    private readonly IReadOnlyList<SectionDefinitionForm> _choicesWithManual;
    private IReadOnlyList<SectionDefinitionForm>? _publishedChoices;
    private SectionDefinitionForm? _publishedShape;
    private bool _publishingShape;
    /// <summary>The library page that shows a project definition; null for library entries and without a main window.</summary>
    public SectionLibraryViewModel? Host { get; internal set; }
    public SectionDefinitionForm? SelectedShape
    {
        get => ShapeChoices.FirstOrDefault(f => f.Value == _type);
        set
        {
            // What a control writes back while the shape is being published or restored is an echo, not a choice.
            if (!_publishingShape && !_restoringHistory && value is not null && value.Value != _type) SelectForm(value.Value);
        }
    }
    /// <summary>Tells the views about a different list or selection only; the list goes first.</summary>
    /// <param name="restoreSelection">A refused choice: the control has moved and has to show the unchanged form again.</param>
    private void PublishShape(bool restoreSelection = false)
    {
        var choices = ShapeChoices;
        var shape = SelectedShape;
        bool listChanged = !ReferenceEquals(choices, _publishedChoices);
        if (!listChanged && !restoreSelection && ReferenceEquals(shape, _publishedShape)) return;
        bool outer = _publishingShape;
        _publishingShape = true;
        try
        {
            (_publishedChoices, _publishedShape) = (choices, shape);
            if (listChanged) Notify(nameof(ShapeChoices));
            Notify(nameof(SelectedShape));
        }
        finally { _publishingShape = outer; }
    }
    /// <summary>The name field of the library mask: the shown name, or the text being typed while the name is edited.</summary>
    public string NameText
    {
        get => IsEditingName ? PendingName : DisplayName;
        set
        {
            // A control that writes the shown name back has not started an edit.
            if (IsBusy || (!IsEditingName && value == DisplayName)) return;
            if (!IsEditingName) BeginNameEdit();
            PendingName = value;
            // The taken-name message appears after the typing pause and disappears at once when the name is free again.
            if (!DraftNameIsTaken) _nameTakenShown = false;
            ScheduleErrorReveal();
            Notify(nameof(NameMessage)); Notify(nameof(HasNameMessage)); RefreshLibraryAction(); ConfirmCommand.Refresh();
        }
    }
    /// <summary>The definition the inputs describe right now (also while typed values are not confirmed yet), if valid.</summary>
    internal ISectionDefinition? DraftSection => _draftSection;
    public IReadOnlyList<SetupChoice<ManualAxisConfiguration>> Configurations { get; }
    public SectionEditorType? Type => _type;
    public SectionEditorType SelectedFormType => _type ?? SectionEditorType.Rectangle;
    public bool IsChoosingForm => _choosing;
    public bool HasDefinition => _type is not null && !_choosing;
    public bool IsManual => _type == SectionEditorType.Manual;
    /// <summary>A finished geometry: it has no dimensions to enter, and its form is not one of the choices.</summary>
    public bool IsContour => _type == SectionEditorType.Contour;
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
    public string SelectedFormName => IsManual ? Strings.SectionDefinitionManualChoice : IsContour ? Strings.ShapeContour : Forms.FirstOrDefault(f => f.Value == _type)?.Label ?? "";
    public bool IsBusy => _busy || _isWorkspaceBusy?.Invoke() == true;
    public bool IsEditingName => _editingName;
    public string DisplayName => _type is null ? Strings.SectionDefinitionTitle : _customName ?? _draftName ?? Current.AutomaticName;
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
    public bool HasCustomName => _type is not null && _customName is not null;
    /// <summary>
    /// The generated technical designation of the state that sketch and values show (the draft or its last valid state); null
    /// before a first valid one. It is independent of a chosen name.
    /// </summary>
    public string? TechnicalName => !HasDefinition ? null : IsManual ? Strings.SectionDefinitionCustomName
        : ShownSection is { } shown ? SectionDisplay.Name(shown, Presentation) : null;
    public bool ShowResetName => HasDefinition && IsEditingName;
    public string HeaderTitle => IsChoosingForm ? Strings.SectionDefinitionChooseTitle : DisplayName;
    public string? LibraryError => _saveError;
    internal void ReportLibraryError(string message) { _saveError = message; Notify(nameof(LibraryError)); Notify(nameof(HasLibraryError)); }
    public bool HasLibraryError => LibraryError is not null;
    private string LibraryName => IsEditingName ? PendingName.Trim() : DisplayName;
    private SectionLibraryEntry? ExistingLibraryEntry => string.IsNullOrWhiteSpace(LibraryName) ? null
        : _library?.Entries.FirstOrDefault(e => StringComparer.OrdinalIgnoreCase.Equals(e.Name, LibraryName));
    /// <summary>Whether the name the library would store is a generated one; typing a different name makes it a chosen one.</summary>
    private bool LibraryNameIsAutomatic => !HasCustomName && (!IsEditingName || string.Equals(PendingName.Trim(), DisplayName, StringComparison.Ordinal));
    /// <summary>The entry has this name and definition and the same kind of name; anything else is a different entry.</summary>
    public bool IsInLibrary => HasValidLibraryDraft && ExistingLibraryEntry is { } entry
        && ProjectState.SectionContentEquals(entry.Section, _draftSection!) && entry.IsAutomaticName == LibraryNameIsAutomatic;
    public bool HasLibraryNameConflict => HasValidLibraryDraft && ExistingLibraryEntry is not null && !IsInLibrary;
    /// <summary>The entry that holds this name and definition, but names it the other way: nothing is saved, the entry must be edited on purpose.</summary>
    private bool IsNameKindConflict => HasLibraryNameConflict && ExistingLibraryEntry is { } entry
        && ProjectState.SectionContentEquals(entry.Section, _draftSection!) && entry.IsAutomaticName != LibraryNameIsAutomatic;
    public string LibraryActionLabel => IsInLibrary ? Strings.InLibrary : Strings.SaveToLibrary;
    public string? LibraryMessage => IsNameKindConflict ? Strings.LibraryNameKindDiffers : HasLibraryNameConflict ? Strings.LibraryNameTaken
        : LibraryError == Strings.LibrarySaveFailed ? Strings.LibrarySaveFailedShort : LibraryError;
    /// <summary>The short save error left of the editor buttons (Z7).</summary>
    public string? SaveErrorShort => LibraryError == Strings.LibrarySaveFailed ? Strings.LibrarySaveFailedShort : LibraryError;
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
    public bool IsInstalled => _installed && !IsManual;
    public bool ShowLegacyAxisValues => !IsManual && !IsInstalled;

    // Whether the section and its description may join the other segments; the single rule is Core's.
    private bool Fits(ISectionDefinition section, SegmentBending bending) => _otherSections is null
        || BendingCompatibility.Evaluate(BeamMechanics.GlobalBending, _otherSections.Append(new(section, bending))).IsValid;

    // The installation is derived, never chosen here: the segment card is the one place that turns a section.
    private SectionInstallation? OpenedInstallation => _type == _openedForm && (!IsContour || Current.KeepsInstallation)
        ? _openedInstallation : null;
    private SectionInstallation? InstallationFor(ISectionDefinition section) => section is IGeometricSectionDefinition geometry
        ? InstallationSelection.Compatible(geometry, _othersManual, OpenedInstallation,
            angle => Fits(section, new SegmentBending.InstalledGeometry(angle)))
        : null;
    /// <summary>The installation the draft would be applied with; null without installed geometry or a compatible one.</summary>
    public SectionInstallation? PreviewInstallation { get; private set; }
    private bool IsDraftCompatible => _draftSection is null || (IsInstalled ? PreviewInstallation is not null
        : Fits(_draftSection, new SegmentBending.PlanarAxis(ResultAxis)));
    /// <summary>Set if <see cref="PreviewInstallation"/> had to differ from the installation the segment has, or from 0° for a new section.</summary>
    internal InstallationAdjustment? Adjustment { get; private set; }
    public string? CompatibilityMessage { get; private set; }
    public bool HasCompatibilityMessage => CompatibilityMessage is not null;
    /// <summary>The message blocks applying; otherwise it only announces the adjusted orientation.</summary>
    public bool IsCompatibilityBlocking { get; private set; }

    private void RefreshCompatibility()
    {
        PreviewInstallation = IsInstalled && HasDefinition && _draftSection is { } section ? InstallationFor(section) : null;
        Adjustment = PreviewInstallation is { } chosen ? InstallationAdjustment.Of(OpenedInstallation, chosen) : null;
        IsCompatibilityBlocking = HasDefinition && !IsDraftCompatible;
        CompatibilityMessage = IsCompatibilityBlocking ? IsManual ? Strings.ManualBlockedByCoupled : Strings.NoCompatibleOrientation
            : Adjustment?.Text(Strings.OrientationAdjusted, Presentation);
        foreach (var name in new[] { nameof(PreviewInstallation), nameof(CompatibilityMessage), nameof(HasCompatibilityMessage), nameof(IsCompatibilityBlocking) }) Notify(name);
        InstalledProjection = PreviewInstallation is { } angle && _draftSection is IGeometricSectionDefinition geometric
            ? InstalledSectionTensor.For(geometric, angle).Projection : null;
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
    /// <summary>The sketch of the last valid state of this form; before a first one its template or partial sketch.</summary>
    public SectionPreviewGeometry? Preview => _type is null ? null : Current.LastValid?.Preview ?? Current.PendingPreview ?? Current.Preview;
    /// <summary>The section whose values go with <see cref="Preview"/>; null while this form was never valid.</summary>
    internal ISectionDefinition? ShownSection => _draftSection ?? (_type is null ? null : Current.LastValid?.Section);
    internal bool ShowsLastValid => _type is not null && _draftSection is null && Current.LastValid is not null;
    public bool PreviewIsStale => ShowPreview && Preview is not null && _previewIsStale;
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
    public bool CanConfirm => HasCommittedInputs && !IsBusy && !_editingName && !string.IsNullOrWhiteSpace(DisplayName) && !DraftNameIsTaken
        && (IsManagement || IsInstalled || !NeedsAxisSelection(_section!) || Current.Axis is not null) && IsDraftCompatible;
    private bool CanApply()
    {
        if (_pendingCount == 0) return CanConfirm;
        return HasDefinition && !IsBusy && !_editingName && !string.IsNullOrWhiteSpace(DisplayName) && !DraftNameIsTaken
            && _draftSection is not null && (!RequiresAxisSelection || SelectedAxis is not null) && IsDraftCompatible;
    }
    private bool CommitPendingInput()
    {
        var pending = Parameters.Where(p => p.IsPending).ToArray();
        if (pending.Length > 1) return CommitPendingInputsJointly(pending);
        return pending.Length == 0 || pending[0].Commit();
    }

    /// <summary>Enter or leaving a field: one typed value is confirmed on its own, several at once as one set.</summary>
    internal bool CommitInput(SectionDefinitionInput input)
    {
        // A field of another form or configuration can report late; it must not confirm anything.
        if (IsBusy || _restoringHistory || !IsActiveInput(input)) return false;
        var pending = Parameters.Where(p => p.IsPending).ToArray();
        return pending.Length > 1 ? CommitPendingInputsJointly(pending) : input.Commit();
    }

    internal bool IsActiveInput(SectionDefinitionInput input) => Parameters.Any(p => ReferenceEquals(p, input));

    /// <summary>
    /// All typed texts are validated as one set of values before any of them is confirmed, so a change of several
    /// dimensions never depends on the order in which they were typed. One history step covers the whole change.
    /// </summary>
    private bool CommitPendingInputsJointly(SectionDefinitionInput[] pending)
    {
        var values = Parameters.Where(p => !p.IsPending && p.ConfirmedValue is not null).ToDictionary(p => p.Key, p => p.ConfirmedValue!.Value);
        bool parsable = true;
        foreach (var input in pending)
        {
            if (input.TryParsePendingValue(out var value)) values[input.Key] = value; else parsable = false;
        }
        if (!parsable)
        {
            // Settle the unreadable texts so that their own errors show; nothing valid is confirmed on its own.
            foreach (var input in pending.Where(i => !i.TryParsePendingValue(out _))) input.Commit();
            return false;
        }
        // A confirmed unreadable text is not covered by the older value it left behind.
        if (Parameters.Any(p => !p.IsPending && p.HasParseError)) return false;
        try { EvaluateValues(values); }
        catch (PreviewGeometryException error) { MarkGeometryError(error.Key, pending[0]); return false; }
        catch (ArgumentException error) { MarkGeometryError(error.ParamName, pending[0]); return false; }
        var before = CaptureHistory(pending);
        _batchCommit = true;
        try { foreach (var input in pending) input.Commit(); }
        finally { _batchCommit = false; _beforeInputChange = null; }
        Recalculate(null);
        if (pending.Any(p => p.LastCommitChangedValue)) RecordHistory(before);
        return !Parameters.Any(p => p.HasError);
    }

    private bool _batchCommit;
    public ActionCommand ChangeFormCommand { get; }
    public ActionCommand EditNameCommand { get; }
    public ActionCommand ResetNameCommand { get; }
    /// <summary>Same as Enter in the name field: takes the typed name over, or keeps the edit open with its message.</summary>
    public ActionCommand CommitNameCommand { get; }
    public AsyncActionCommand SaveLibraryCommand { get; }
    public AsyncActionCommand ConfirmCommand { get; }
    public ActionCommand CancelCommand { get; }

    private bool CanShow(SectionEditorType type) => !IsBusy && Enum.IsDefined(type) && (type != SectionEditorType.Manual || CanChooseManual);
    public void SelectForm(SectionEditorType type)
    {
        // A refused switch leaves the form as it is; a shape list that already moved has to show it again.
        if (!CanShow(type) || (type == SectionEditorType.Contour && !_drafts.ContainsKey(type)) || !CommitName()) { PublishShape(restoreSelection: true); return; }
        var before = CaptureHistory();
        ShowForm(type);
        Recalculate(null);
        RecordHistory(before);
        RevealTypedInput();
    }
    // The switch without its history step: the caller records one for its whole action.
    private void ShowForm(SectionEditorType type)
    {
        CancelErrorReveal(); _pendingGeometryParameter = null;
        _type = type; _choosing = false; _highlight = null; _saveError = null;
        if (!_drafts.ContainsKey(type)) _drafts[type] = new();
        EnsureInputs(); NormalizeAxis(); RefreshInputs();
    }
    private void NormalizeAxis() { if (Current.Axis is { } axis && !AxesForCurrent().Contains(axis)) Current.Axis = null; }
    private IReadOnlyList<SectionAxisDesignation> AxesForCurrent() => IsManual ? Current.Configuration switch
    {
        ManualAxisConfiguration.Y => [SectionAxisDesignation.Y], ManualAxisConfiguration.Z => [SectionAxisDesignation.Z],
        ManualAxisConfiguration.U => [SectionAxisDesignation.U], ManualAxisConfiguration.V => [SectionAxisDesignation.V],
        ManualAxisConfiguration.YZ => [SectionAxisDesignation.Y, SectionAxisDesignation.Z], _ => [SectionAxisDesignation.U, SectionAxisDesignation.V]
    } : IsContour ? Current.Contour!.Axes.Select(axis => axis.AxisDesignation).ToArray()
        : _type == SectionEditorType.Angle ? [SectionAxisDesignation.U, SectionAxisDesignation.V] : [SectionAxisDesignation.Y, SectionAxisDesignation.Z];
    private string[] Keys() => IsManual ? new[] { "A" }.Concat(AxesForCurrent().SelectMany(a => new[] { "I"+a, "W"+a })).ToArray()
        : SectionPreviewGeometryResolver.ParameterKeys(_type!.Value);
    private void EnsureInputs()
    {
        foreach (var key in Keys())
        {
            if (!Current.Inputs.ContainsKey(key)) Current.Inputs[key] = CreateInput(key);
        }
    }
    private SectionDefinitionInput CreateInput(string key)
    {
        var input = new SectionDefinitionInput(key, Presentation.Profile[QuantityOf(key)], InputChanged, key == "r", InputLabel(key), () => IsBusy);
        input.BeforeCommittedValueChange += () =>
        {
            if (!_restoringHistory && IsActiveInput(input)) _beforeInputChange = CaptureHistory([input]);
        };
        return input;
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
    // ---- delayed error display --------------------------------------------------------------------------------------------

    /// <summary>The typing pause after which an invalid value is shown as an error. One constant for the whole editor.</summary>
    internal static readonly TimeSpan ErrorRevealDelay = TimeSpan.FromMilliseconds(500);
    internal TimeProvider TimeSource { get; init; } = TimeProvider.System;
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private ITimer? _revealTimer;
    private string? _pendingGeometryParameter;
    private bool _nameTakenShown;

    private int _revealGeneration;

    private void ScheduleErrorReveal()
    {
        CancelErrorReveal();
        int generation = _revealGeneration;
        // The timer fires on a pool thread: the state change itself always happens in the UI context, and only when this
        // very schedule is still current (a form change, undo/redo, cancel or close in between makes it stale).
        void Fire() { if (generation == _revealGeneration) RevealErrorsNow(); }
        _revealTimer = TimeSource.CreateTimer(_ =>
        {
            if (_context is { } context) context.Post(_ => Fire(), null); else Fire();
        }, null, ErrorRevealDelay, Timeout.InfiniteTimeSpan);
    }

    // Typed text that came back with a form or a history step gets its pause again.
    private void RevealTypedInput()
    {
        if (Parameters.Any(p => p.IsPending)) ScheduleErrorReveal();
    }

    /// <summary>Ends a pending reveal: disposes the timer and invalidates a callback that is already queued.</summary>
    internal void CancelErrorReveal() { _revealGeneration++; _revealTimer?.Dispose(); _revealTimer = null; }

    /// <summary>Shows the errors of the typed values now (after the pause or when a field is left). Validity itself is never delayed.</summary>
    internal void RevealErrorsNow()
    {
        _revealTimer?.Dispose(); _revealTimer = null;
        if (!HasDefinition || IsBusy) return;
        var pending = Parameters.Where(p => p.IsPending).ToArray();
        foreach (var input in pending) input.RevealParseError();
        if (pending.Length > 0 && pending.All(p => p.TryParsePendingValue(out _)) && _draftSection is null && _pendingGeometryParameter is { } parameter)
            MarkGeometryError(parameter, null);
        ShowNameTakenIfAny();
        Refresh(refreshLibraryEntries: false);
    }

    /// <summary>The first error in field order, prefixed with the field symbol; empty when everything is valid.</summary>
    public string? FirstError
    {
        get
        {
            var input = Parameters.FirstOrDefault(p => p.HasError);
            return input is null ? null : input.Symbol + ": " + input.Error;
        }
    }
    /// <summary>All inputs and the name are checked against this: does another library entry already carry the name?</summary>
    internal Func<string, bool>? NameTaken { get; init; }
    private string DraftNameForCheck => IsEditingName ? PendingName.Trim() : DisplayName;
    // An empty name is reported as "required"; the library lookup rejects it, so it is not asked.
    private bool DraftNameIsTaken => IsManagement && !string.IsNullOrWhiteSpace(DraftNameForCheck) && NameTaken?.Invoke(DraftNameForCheck) == true;
    private void ShowNameTakenIfAny() { _nameTakenShown = DraftNameIsTaken; }
    /// <summary>
    /// A finished action (confirmed value, form, name, reset, history step, new editor) shows a conflict of the name at once, so
    /// a blocked save always says why. While something is being typed the message waits for the typing pause
    /// (<see cref="ScheduleErrorReveal"/>); a name that is free again is never shown, whatever was shown before.
    /// </summary>
    private void RefreshNameConflict(bool typing)
    {
        if (typing || IsEditingName) { if (!DraftNameIsTaken) _nameTakenShown = false; }
        else ShowNameTakenIfAny();
    }
    /// <summary>Name error: an empty/invalid name, or (once revealed) a name another entry already has.</summary>
    public string? NameMessage => NameError ?? (_nameTakenShown && DraftNameIsTaken ? Strings.LibraryNameTaken : null);
    public bool HasNameMessage => NameMessage is not null;

    private void InputChanged(SectionDefinitionInput input, bool committed)
    {
        // Only the fields on screen may change history, axis, errors or the sketch.
        if (_restoringHistory || !IsActiveInput(input)) return;
        if (!committed) ScheduleErrorReveal(); else CancelErrorReveal();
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
            if (_batchCommit) return;
            Recalculate(input);
            // A confirmed SI-value change is undoable even when its geometry is invalid.
            if (before is not null) RecordHistory(before);
        }
        else
        {
            UpdateDraft(); Refresh(refreshLibraryEntries: false, typing: true);
        }
    }
    private void Recalculate(SectionDefinitionInput? source)
    {
        _section = null;
        Current.Preview = Current.PendingPreview ?? Current.Preview;
        Current.PendingPreview = null;
        foreach (var input in Parameters) input.SetGeometryError(null);
        var values = Parameters.Where(p => p.ConfirmedValue is not null).ToDictionary(p => p.Key, p => p.ConfirmedValue!.Value);
        if (Parameters.Any(p => p.HasParseError)) { EnsureTemplate(values); UpdateDraft(); Refresh(); return; }
        try
        {
            var result = EvaluateValues(values);
            _section = result.Section; Current.Preview = result.Preview;
            if (result is { Section: { } valid, Preview: { } preview })
            {
                // Only newly confirmed values replace the pair: revisiting a form keeps the last valid state it showed.
                var confirmed = Parameters.Select(p => p.ConfirmedValue!.Value).ToArray();
                if (Current.ConfirmedValid?.ConfirmedValues?.SequenceEqual(confirmed) != true || (IsContour && !ReferenceEquals(Current.ConfirmedValid.Section, valid)))
                    Current.ConfirmedValid = Current.LastValid = new(valid, preview, confirmed);
            }
            UpdateAutomaticName(values);
        }
        catch (PreviewGeometryException error) { MarkGeometryError(error.Key, source); }
        catch (ArgumentException error) { MarkGeometryError(error.ParamName, source); }
        EnsureTemplate(values);
        UpdateDraft(); Refresh();
    }
    // A form restored or revisited without a valid state still shows its template.
    private void EnsureTemplate(Dictionary<string, double> values)
    {
        if (IsManual || IsContour || Current.Preview is not null) return;
        try { Current.Preview = SectionPreviewGeometryResolver.Resolve(_type!.Value, values); }
        catch (Exception error) when (error is PreviewGeometryException or ArgumentException)
        { Current.Preview = SectionPreviewGeometryResolver.Resolve(_type!.Value, new Dictionary<string, double>()); }
    }
    private (ISectionDefinition? Section, SectionPreviewGeometry? Preview) EvaluateValues(Dictionary<string, double> values)
    {
        if (IsContour) return (Current.Contour, SectionPreviewGeometryResolver.Of(Current.Contour));
        if (values.Count != Parameters.Count)
            return (null, IsManual ? null : SectionPreviewGeometryResolver.Resolve(_type!.Value, values));
        var section = ConstructSection(values);
        return (section, section is IParametricSectionDefinition parametric
            ? SectionPreviewGeometryResolver.FromSection(_type!.Value, values, parametric) : null);
    }
    private void UpdateDraft()
    {
        UpdateDraftCore();
        // Typed text that is not valid keeps sketch and values on the last valid state of this form: the automatic name
        // describes that same state, never the invalid text and never an older confirmed one. Before a first valid
        // state the name stays what the incomplete values give. The stored name rule is the one of every automatic name.
        if (_draftName is null && _draftSection is null && _type is not null && Current.LastValid is { } shown)
            _draftName = AutomaticName([], shown.Section);
    }

    private void UpdateDraftCore()
    {
        _draftSection = _section; _draftName = null; _draftValueChanged = false;
        var parameters = Parameters;
        var pending = parameters.Where(p => p.IsPending).ToArray();
        _pendingCount = pending.Length;
        _previewIsStale = parameters.Any(p => p.HasError);
        if (pending.Length == 0)
        {
            if (_type is null) return;
            Current.PendingPreview = null;
            // Text typed back to the confirmed value brings the confirmed pair back.
            if (_section is not null && Current.Preview is { } confirmed) Current.LastValid = new(_section, confirmed);
            return;
        }
        _draftSection = null; _previewIsStale = true; _pendingGeometryParameter = null;
        // All typed texts are evaluated together as one set of values. Only changed texts are parsed again; the confirmed
        // SI values of the unchanged inputs are used exactly as they are.
        if (parameters.Any(p => !p.IsPending && p.HasParseError)) return;
        var values = parameters.Where(p => !p.IsPending && p.ConfirmedValue is not null)
            .ToDictionary(p => p.Key, p => p.ConfirmedValue!.Value);
        foreach (var input in pending)
        {
            if (!input.TryParsePendingValue(out var value)) return;
            values[input.Key] = value;
        }
        try
        {
            var result = EvaluateValues(values);
            _draftSection = result.Section;
            _draftValueChanged = pending.Any(input => input.TryParsePendingValue(out var value) && input.ConfirmedValue != value);
            _draftName = AutomaticName(values, _draftSection);
            if (result.Preview is { } preview)
            {
                Current.PendingPreview = preview with { Dimensions = preview.Dimensions.ToDictionary(p => p.Key,
                    p => pending.Any(input => input.Key == p.Key) ? p.Value with { IsConfirmed = false, IsPending = true } : p.Value) };
                if (result.Section is { } valid) Current.LastValid = new(valid, Current.PendingPreview);
            }
            _previewIsStale = false;
            _pendingGeometryParameter = null;
            // A revealed geometry error disappears as soon as the typed set of values is valid again.
            foreach (var input in parameters) input.SetGeometryError(null);
        }
        catch (PreviewGeometryException error) { _pendingGeometryParameter = error.Key; }
        catch (ArgumentException error) { _pendingGeometryParameter = error.ParamName; }
    }
    private void MarkGeometryError(string? parameter, SectionDefinitionInput? source)
    {
        string? key = parameter switch
        {
            "width" => "b", "height" => "h", "diameter" => "d", "outerDiameter" => "D", "wallThickness" or "thickness" => "t",
            "webThickness" => "tw", "flangeThickness" => "tf", "radius" or "outerRadius" or "innerRadius" => "r", _ => parameter
        };
        // The offending field itself is marked (Z5: the web thickness), wherever the user is typing.
        var input = Parameters.FirstOrDefault(p => p.Key == key) ?? source ?? Parameters.FirstOrDefault(p => p.HasInteracted);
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
        // A definition that equals the stored one keeps the stored name: language, units or number format never rename an entry.
        if (section is not null && _stored is { } stored && ProjectState.SectionContentEquals(stored.Section, section)) return stored.Name;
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
        ShowNameTakenIfAny();
        if (string.IsNullOrWhiteSpace(name)) { _nameError = Strings.SectionDefinitionNameRequired; Refresh(); return false; }
        var before = CaptureHistory();
        if (!string.Equals(name, DisplayName, StringComparison.Ordinal)) _customName = name;
        _editingName = false; _nameError = null; _saveError = null; Refresh(); RecordHistory(before); return true;
    }
    public void CancelNameEdit() { if (IsBusy) return; _editingName = false; _nameError = null; Refresh(); }
    public void ResetName()
    {
        if (!HasDefinition || IsContour || IsBusy) return;
        var before = CaptureHistory();
        // The explicit return to the automatic name generates it afresh.
        _customName = null; _stored = null; _editingName = false; _nameError = null; _saveError = null;
        UpdateAutomaticName(Parameters.Where(p => p.ConfirmedValue is not null).ToDictionary(p => p.Key, p => p.ConfirmedValue!.Value));
        // The name of the shown draft was derived while the stored name still applied; it is derived again without it.
        UpdateDraft();
        Refresh(); RecordHistory(before);
    }
    private readonly Func<SectionLibraryEntry, Task<string?>>? _saveTemplate;
    internal Func<Task>? RequestBack { get; set; }
    internal bool IsWriting => _busy;
    /// <summary>What this editor edits; decided by its creator, never inferred from the presence of a save path.</summary>
    public SectionEditorMode Mode { get; }
    public bool IsManagement => Mode == SectionEditorMode.LibraryEntry;
    internal string? TargetTitle { get; init; }
    public string ConfirmLabel => IsManagement ? Strings.Save : Strings.UseFor(TargetTitle);
    public string Scope => Strings.ScopeFor(TargetTitle);

    public async Task<bool> ConfirmAsync()
    {
        if (!CanApply() || !CommitPendingInput()) return false;
        if (!CanConfirm || _section is not { } section) return false;
        SegmentBending bending;
        if (!IsInstalled) bending = new SegmentBending.PlanarAxis(ResultAxis);
        else if (InstallationFor(section) is { } angle) bending = new SegmentBending.InstalledGeometry(angle);
        else return false;
        if (!Fits(section, bending)) return false;
        if (_saveTemplate is not null)
        {
            _busy = true;
            Refresh();
            try { _saveError = await _saveTemplate(new SectionLibraryEntry(DisplayName, section, isAutomaticName: !HasCustomName)); }
            finally { _busy = false; Refresh(); }
            if (_saveError is not null) return false;
        }
        CancelErrorReveal();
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
            _saveError = await _library!.SaveAsync(new SectionLibraryEntry(name, section, isAutomaticName: LibraryNameIsAutomatic));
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
        if (SectionForms.Of(section) != _type) return;
        var before = CaptureHistory();
        LoadValues(section, entry.IsAutomaticName ? null : entry.Name);
        RecordHistory(before with { Replaced = _type });
    }
    /// <summary>
    /// Takes a listed definition over as the starting point of this project definition, whatever its shape, as one history
    /// step. False when it was refused and nothing was taken over.
    /// </summary>
    public bool LoadTemplate(ISectionDefinition source, string? name)
    {
        if (IsBusy) return false;
        var section = SectionDefinitionCompatibility.Normalize(source);
        var form = SectionForms.Of(section);
        bool switching = form != _type || _choosing;
        if ((switching && !CanShow(form)) || !CommitName()) return false;
        var before = CaptureHistory();
        if (switching) ShowForm(form);
        LoadValues(section, name);
        RecordHistory(before with { Replaced = form });
        return true;
    }
    // ---- contour ------------------------------------------------------------------------------------------------------

    /// <summary>Lets the user import a section; null if this was cancelled. Without it no geometry can be imported.</summary>
    internal Func<Task<ImportedSection?>>? ImportSection { get; init; }
    public AsyncActionCommand ReimportCommand { get; }
    public string? ContourExtent => IsContour ? SectionDisplay.Extent(Current.Contour!, Presentation) : null;
    public string? ContourHoles => IsContour ? Current.Contour!.Geometry.Holes.Count.ToString(CultureInfo.CurrentCulture) : null;

    /// <summary>
    /// Begins a new entry with an imported section and its proposed name. That is no history step, but it is unsaved work,
    /// because nothing else holds the section.
    /// </summary>
    internal void StartWithContour(ImportedSection imported)
    {
        LoadTemplate(imported.Section, imported.Name);
        _undo.Clear(); _redo.Clear();
        RefreshHistoryAvailability();
    }

    internal async Task<bool> ReimportAsync() =>
        ImportSection is { } import && await import() is { } imported && ReplaceContour(imported.Section);

    /// <summary>
    /// Puts another geometry in the place of the contour, as one history step. The name, the group and the favorite flag belong
    /// to the entry and the installation to the segment, so all of them stay.
    /// </summary>
    internal bool ReplaceContour(ContourSectionDefinition contour)
    {
        if (IsBusy || !IsContour) return false;
        var before = CaptureHistory();
        Current.Contour = contour;
        _highlight = null; _saveError = null;
        Recalculate(null);
        RecordHistory(before with { Replaced = _type });
        return true;
    }

    private void LoadValues(ISectionDefinition section, string? name)
    {
        CancelErrorReveal(); _pendingGeometryParameter = null;
        var values = PresetValues(section);
        Current.Contour = section as ContourSectionDefinition;
        // Another contour is another shape, so it starts upright like a new one.
        Current.KeepsInstallation = Current.Contour is not null && _openedContour is { } opened && ProjectState.SectionContentEquals(opened, section);
        if (IsManual)
        {
            Current.ManualAxisSelections[Current.Configuration] = Current.Axis;
            Current.Configuration = ManualConfiguration(section);
        }
        EnsureInputs();
        foreach (var value in values) Current.Inputs[value.Key].Load(value.Value);
        NormalizeAxis();
        if (IsManual) Current.ManualAxisSelections[Current.Configuration] = Current.Axis;
        _customName = name; _stored = null;
        _editingName = false; _nameError = null;
        _highlight = null; _saveError = null;
        RefreshInputs();
        if (name is null) UpdateAutomaticName(values);
        // The new definition brings its own valid state; nothing of the replaced one stays on screen.
        Current.LastValid = Current.ConfirmedValid = null; Current.PendingPreview = null;
        Recalculate(null);
    }
    private static ManualAxisConfiguration ManualConfiguration(ISectionDefinition section) => section.Axes.Count == 2
        ? section.Axes[0].AxisDesignation == SectionAxisDesignation.Y ? ManualAxisConfiguration.YZ : ManualAxisConfiguration.UV
        : Enum.Parse<ManualAxisConfiguration>(section.Axes[0].AxisDesignation.ToString());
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
            ManualSectionDefinition => [("A", section.Area.SquareMeters)],
            // A contour is no set of values.
            _ => []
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
        var entries = (_library?.Entries ?? []).Where(e => SectionForms.Of(e.Section) == _type)
            .Select(e =>
            {
                var section = SectionDefinitionCompatibility.Normalize(e.Section);
                var values = PresetValues(section);
                string summary = IsManual ? string.Join(" / ", section.Axes.Select(a => new AxisChoice(a.AxisDesignation).Label))
                    + " · " + SectionDisplay.Property(section, section.Area.SquareMeters, QuantityKind.Area, Presentation)
                    : IsContour ? SectionDisplay.Name(section, Presentation)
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
    /// <param name="typing">Called while a value is being typed: a taken name may show its message after the pause only.</param>
    private void Refresh(bool refreshLibraryEntries = true, bool typing = false)
    {
        RefreshNameConflict(typing);
        RefreshCompatibility();
        RefreshAxisValues();
        if (refreshLibraryEntries) RefreshLibraryEntries();
        foreach (var property in new[] { nameof(Type), nameof(IsChoosingForm), nameof(HasDefinition), nameof(IsManual), nameof(IsContour), nameof(ContourExtent), nameof(ContourHoles), nameof(HasPreview),
            nameof(ValuesTitle), nameof(SelectedFormName), nameof(SelectedFormType), nameof(IsBusy), nameof(IsEditingName), nameof(DisplayName), nameof(PendingName), nameof(NameError),
            nameof(HasNameError), nameof(SaveErrorShort), nameof(LibraryError), nameof(HasLibraryError), nameof(Configuration), nameof(AvailableAxes), nameof(SelectedAxis),
            nameof(HasRadius), nameof(Preview), nameof(PreviewIsStale), nameof(Section), nameof(HasValidSection),
            nameof(Area), nameof(CanConfirm), nameof(LayoutState), nameof(ShowPreview), nameof(ShowValues),
            nameof(ShowConfirm), nameof(IsLibraryEmpty),
            nameof(HasCustomName), nameof(TechnicalName), nameof(ShowResetName), nameof(HeaderTitle), nameof(AxesEquivalent), nameof(RequiresAxisSelection),
            nameof(IsInstalled), nameof(ShowLegacyAxisValues), nameof(CanChooseManual), nameof(IsManualBlocked), nameof(ShowManualIdealization),
            nameof(NameText), nameof(NameMessage), nameof(HasNameMessage), nameof(FirstError), nameof(DraftSection), nameof(InstalledProjection), nameof(InstalledIy), nameof(InstalledIz), nameof(InstalledIyz) }) Notify(property);
        PublishShape();
        ChangeFormCommand.Refresh(); EditNameCommand.Refresh(); ResetNameCommand.Refresh(); ReimportCommand.Refresh(); CommitNameCommand.Refresh();
        RefreshLibraryAction(); ConfirmCommand.Refresh(); CancelCommand.Refresh();
        RefreshHistoryAvailability();
    }
}

/// <summary>
/// The two kinds of section editing. A project definition belongs to a segment (axis, installation and compatibility with the
/// other sections matter); a library entry is a named, grouped definition without any beam context.
/// </summary>
public enum SectionEditorMode
{
    ProjectDefinition,
    LibraryEntry
}
