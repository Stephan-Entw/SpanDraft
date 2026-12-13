using System.Globalization;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// One segment of the beam in the project setup: its length, section and material, and the actions on it. The card
/// keeps its identity, and with it its input session, for as long as its segment exists.
/// </summary>
public sealed class SetupSegmentCard : ObservableObject, ISegmentRow
{
    private readonly ProjectSetupViewModel _setup;
    private int _number = 1;
    private bool _hasSeveralSegments, _isSelected;
    private ISectionDefinition? _section;
    private string _sectionName = "", _axisSummary = "", _materialName = "";
    private SectionEditorType _sectionType = SectionEditorType.Manual;
    private bool _hasMaterial;
    private TechnicalText _materialSummary = "";

    internal SetupSegmentCard(ProjectSetupViewModel setup, Guid id, LengthInputViewModel lengthInput)
    {
        _setup = setup; Id = id; LengthInput = lengthInput;
        LengthInput.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(LengthInputViewModel.HasError) or nameof(LengthInputViewModel.ErrorText))
            { Notify(nameof(LengthError)); Notify(nameof(HasLengthError)); }
        };
        ChangeSectionCommand = new(() => { _setup.Activate(Id); _setup.ShowSections(); }, () => !_setup.IsBusy);
        ChangeMaterialCommand = new(() => { _setup.Activate(Id); _setup.ShowMaterials(); }, () => !_setup.IsBusy);
        EditMaterialCommand = new(() => { _setup.Activate(Id); _setup.EditMaterial(_setup.SelectedMaterial); },
            () => HasMaterial && !_setup.IsBusy);
        InsertBeforeCommand = new(() => _setup.InsertSegment(Index), () => !_setup.IsBusy);
        InsertAfterCommand = new(() => _setup.InsertSegment(Index + 1), () => !_setup.IsBusy);
        DuplicateCommand = new(() => _setup.DuplicateSegment(Id), () => !_setup.IsBusy);
        RemoveCommand = new(() => _setup.RemoveSegment(Id), () => !_setup.IsBusy && HasSeveralSegments);
    }

    public Guid Id { get; }
    public LengthInputViewModel LengthInput { get; }
    public int Number { get => _number; private set { if (Set(ref _number, value)) { Notify(nameof(Title)); Notify(nameof(Index)); } } }
    private int Index => _number - 1;
    public string Range => _setup.Range(Index);
    internal void RefreshRange() { Notify(nameof(Range)); Notify(nameof(RowRange)); }
    public string RowTitle => SegmentLabels.Title(Number);
    public string RowRange => Range.Replace(" … ", "…").Replace(" ", "\u00a0");
    public string Description => SegmentLabels.Description(SectionName, MaterialName)
        + (ShowAngles ? SegmentLabels.Separator + QuantityFormatter.FormatInstallationAngle(Installation.Radians, _setup.ResultPresentation) : "");
    public SetupSegmentCard Draft => this;
    public Avalonia.Thickness CardPadding => Docked ? default : new(16, 10, 16, 15);
    public int MaterialRow => Docked ? 3 : 4;
    public int OrientationRow => Docked ? 4 : 3;
    private bool _negativeHalfTurn;
    public double Degrees => _negativeHalfTurn && Installation == SectionInstallation.HalfTurn ? -180 : -IconRotation;
    public string AngleText
    {
        get => _angleBuffer ?? InputQuantityFormatter.FormatAngle(Installation.Radians);
        set
        {
            if (!Docked || !Expanded || value == AngleText) return;
            _angleBuffer = value;
            if (!InputQuantityFormatter.TryParse(value, UnitCatalog.Degree, out var radians) || Math.Abs(radians) > Math.PI)
            {
                AngleError = Strings.InvalidInstallationAngle;
                return;
            }
            _negativeHalfTurn = radians < 0;
            SetAngle(SectionInstallation.FromRadians(radians));
        }
    }

    private void SetAngle(SectionInstallation angle)
    {
        AngleError = Allowed(angle) ? null : Strings.OrientationCoupled;
        if (AngleError is null) ApplyAngle(angle);
    }

    internal void Slide(double degrees, double width)
    {
        var tick = Math.Round(degrees / 15) * 15;
        if (width > 0 && Math.Abs(degrees - tick) * width / 360 <= 6) degrees = tick;
        _negativeHalfTurn = degrees < 0;
        _angleBuffer = degrees == -180 ? "-180" : null;
        SetAngle(SectionInstallation.FromRadians(degrees * Math.PI / 180));
        Notify(nameof(AngleText));
        Notify(nameof(Degrees));
    }

    public bool Visible => !Docked || IsSelected;
    public bool Docked => _setup.IsDocked;
    internal void Select() => _setup.Activate(Id);

    private bool _expanded;
    public bool Expanded { get => Docked && ShowAngles && _expanded; set => Set(ref _expanded, value); }
    private string? _angleError;
    public string? AngleError
    {
        get => _angleError;
        internal set { if (Set(ref _angleError, value)) { Notify(nameof(HasAngleError)); _setup.RefreshInfo(); } }
    }
    public bool HasAngleError => AngleError is not null;
    private string? _angleBuffer;
    public string Title => !HasSeveralSegments ? Strings.SingleBeam : string.Format(CultureInfo.CurrentUICulture, Strings.SegmentSelected, Number);

    public bool HasSeveralSegments
    {
        get => _hasSeveralSegments;
        private set { if (Set(ref _hasSeveralSegments, value)) { Notify(nameof(Title)); Notify(nameof(CanRemove)); RemoveCommand.Refresh(); } }
    }
    public bool CanRemove => HasSeveralSegments;

    /// <summary>True for the segment whose section or material the setup steps currently edit.</summary>
    public bool IsSelected { get => _isSelected; private set => Set(ref _isSelected, value); }

    public string? LengthError => LengthInput.HasError ? LengthInput.ErrorText : null;
    public bool HasLengthError => LengthError is not null;
    public bool HasSection => _section is not null;
    public string SectionName { get => _sectionName; private set => Set(ref _sectionName, value); }
    public string AxisSummary { get => _axisSummary; private set => Set(ref _axisSummary, value); }
    public SectionEditorType SectionType { get => _sectionType; private set => Set(ref _sectionType, value); }
    public bool HasMaterial { get => _hasMaterial; private set => Set(ref _hasMaterial, value); }
    public string MaterialName { get => _materialName; private set => Set(ref _materialName, value); }
    public TechnicalText MaterialSummaryText { get => _materialSummary; private set { if (Set(ref _materialSummary, value)) Notify(nameof(MaterialSummary)); } }
    public string MaterialSummary => MaterialSummaryText.PlainText;

    public ActionCommand ChangeSectionCommand { get; }
    public ActionCommand ChangeMaterialCommand { get; }
    public ActionCommand EditMaterialCommand { get; }
    public bool ShowOrientation => HasSection && SectionType is not (SectionEditorType.Circle or SectionEditorType.CircularHollow);
    public bool ShowAngles => ShowOrientation && _setup.Mechanics == BeamMechanics.GlobalBending && Profile is not null;
    public bool ShowSingleAxis => ShowOrientation && Orientations.Count == 0;
    public bool ShowInstalledIcon => ShowAngles && !Orientations.Any(option => option.Selected);
    internal SectionInstallation Installation { get; private set; }
    private SegmentDraft? _manual;
    private int _period;
    public double InstalledSize => IconSize(IconRotation);

    internal static double IconSize(double degrees)
    {
        double radians = degrees * Math.PI / 180;
        return 22 / (Math.Abs(Math.Cos(radians)) + Math.Abs(Math.Sin(radians)));
    }

    internal bool Allowed(SectionInstallation angle) => _manual is null ||
        BendingCompatibility.Evaluate(_setup.Mechanics,
            [new(_manual.Section!, _manual.Bending), new(_section!, new SegmentBending.InstalledGeometry(angle))]).IsValid;

    internal void ApplyAngle(SectionInstallation angle)
    {
        if (!_setup.IsOverview || _setup.IsBusy || !ShowAngles || !_setup.Cards.Contains(this) ||
            angle == Installation || !Allowed(angle)) return;
        _setup.Activate(Id);
        _setup.Bending = new SegmentBending.InstalledGeometry(angle);
    }

    internal int Period => _period;
    private IEnumerable<SegmentOrientationOption> Presets(ISectionDefinition section)
    {
        _period = DistinctTurns(section);
        for (int i = 0; i < _period; i++)
            yield return Option(SectionInstallation.Zero.AddQuarterTurns(i), $"{90 * i}°");
        if (_period == 1) yield return Option(SectionInstallation.FromRadians(Math.PI / 4), "45°");
        if (SectionDefinitionCompatibility.Normalize(section) is AngleSectionGeometry l)
            foreach (var axis in l.Axes.Where(a => a.AxisDesignation is SectionAxisDesignation.U or SectionAxisDesignation.V))
                yield return Option(SectionInstallation.FromPlanarAxis(l, axis.AxisDesignation), axis.AxisDesignation.ToString());

        SegmentOrientationOption Option(SectionInstallation angle, string label) =>
            new(this, new SegmentBending.InstalledGeometry(angle), label, -angle.Radians * 180 / Math.PI, Allowed(angle));
    }
    public IReadOnlyList<SegmentOrientationOption> Orientations { get; private set; } = [];
    private bool _restricted;

    // Count distinct shapes under quarter turns. Equal bounding dimensions alone
    // do not make a profile (e.g. an I-section) invariant under a quarter turn.
    private static int DistinctTurns(ISectionDefinition section) =>
        SectionDefinitionCompatibility.Normalize(section) switch
        {
            RectangleSectionGeometry r when r.Width.Equals(r.Height) => 1,
            RectangularHollowSectionGeometry r when r.Width.Equals(r.Height) => 1,
            RectangleSectionGeometry or RectangularHollowSectionGeometry or ISectionGeometry => 2,
            _ => 4
        };

    private void BuildOrientations(SegmentDraft draft, SegmentDraft? manual)
    {
        _restricted = manual is not null;
        Orientations = ShowAngles
            ? Presets(draft.Section!).ToArray()
            : ShowOrientation && draft.Section is { Axes.Count: > 1 } section && draft.Bending is SegmentBending.PlanarAxis
                ? section.Axes.Select(axis => new SegmentOrientationOption(this, new SegmentBending.PlanarAxis(axis.AxisDesignation),
                    new AxisChoice(axis.AxisDesignation).Label, 0, true)).ToArray()
                : [];
        Notify(nameof(Orientations));
        Notify(nameof(ShowAngles));
    }

    internal void Choose(SegmentOrientationOption option)
    {
        if (!_setup.IsOverview || _setup.IsBusy || !Orientations.Contains(option)) return;
        Expanded = false;
        _angleBuffer = AngleError = null;
        if (option.Selected) { Notify(nameof(AngleText)); return; }
        _setup.Activate(Id);
        _setup.Bending = option.Bending;
    }
    internal static SectionPreviewGeometry? Preview(ISectionDefinition? section, SectionEditorType type) =>
        section is not null && SectionDefinitionCompatibility.Normalize(section) is IParametricSectionDefinition profile
            ? SectionPreviewGeometryResolver.FromSection(type, SectionDefinitionViewModel.PresetValues(profile), profile)
            : null;

    public SectionPreviewGeometry? Profile { get; private set; }
    public string Orientation { get; private set; } = "";
    public string MaterialLabel { get; private set; } = "";
    public string? MaterialNumber { get; private set; }
    public double IconRotation { get; private set; }
    public string CategoryCode { get; private set; } = "";

    public ActionCommand InsertBeforeCommand { get; }
    public ActionCommand InsertAfterCommand { get; }
    public ActionCommand DuplicateCommand { get; }
    public ActionCommand RemoveCommand { get; }

    internal void Update(int number, int count, bool selected, SegmentDraft draft, ResultPresentationOptions presentation, SegmentDraft? manual)
    {
        bool entering = selected && !IsSelected;
        Number = number; HasSeveralSegments = count > 1; IsSelected = selected;
        bool changed = !ReferenceEquals(_section, draft.Section);
        if (changed)
        {
            _angleBuffer = AngleError = null;
            _negativeHalfTurn = false;
            _section = draft.Section;
            SectionType = ProjectSetupViewModel.SectionTypeOf(_section);
            Profile = Preview(_section, SectionType);
            Notify(nameof(Profile));
            Notify(nameof(HasSection));
        }
        _manual = manual;
        Installation = draft.Bending is SegmentBending.InstalledGeometry current ? current.Installation : default;
        if (changed || _restricted != (manual is not null)) BuildOrientations(draft, manual);
        foreach (var option in Orientations) option.Update(draft.Bending);
        SectionName = draft.Section is { } section ? draft.Name ?? SectionDisplay.Name(section, presentation) : Strings.SectionSelection;
        AxisSummary = ProjectSetupViewModel.AxisSummaryOf(draft.Section, draft.Bending, presentation);
        Orientation = draft.Bending is SegmentBending.InstalledGeometry geometry
            ? QuantityFormatter.Input(geometry.Installation.Radians, UnitCatalog.Degree, presentation).Number + "°"
            : AxisSummary;
        Notify(nameof(Orientation));
        // Profile coordinates have +z up, screen coordinates have +Y down.
        IconRotation = draft.Bending is SegmentBending.InstalledGeometry installed
            ? -installed.Installation.Radians * 180 / Math.PI : 0;
        CategoryCode = draft.Material is { } source ? MaterialDisplay.CategoryCode(source.Category) : "";
        MaterialLabel = draft.Material?.Name ?? Strings.SelectMaterialRequired;
        MaterialNumber = draft.Material?.MaterialNumber;
        Notify(nameof(MaterialLabel));
        Notify(nameof(MaterialNumber));
        Notify(nameof(IconRotation)); Notify(nameof(Degrees)); Notify(nameof(AngleText));
        Notify(nameof(InstalledSize));
        Notify(nameof(ShowOrientation));
        Notify(nameof(ShowInstalledIcon));
        Notify(nameof(ShowSingleAxis));
        Notify(nameof(CategoryCode));
        HasMaterial = draft.Material is not null;
        MaterialName = draft.Material is { } material ? MaterialDisplay.Format(material) : Strings.SelectMaterialRequired;
        MaterialSummaryText = draft.Material is { } m ? ProjectSetupViewModel.MaterialSummaryTextOf(m, presentation) : (TechnicalText)"";
        if (changed || entering) Expanded = ShowInstalledIcon || HasAngleError;
        Notify(nameof(Expanded)); Notify(nameof(Visible)); Notify(nameof(RowTitle)); Notify(nameof(Description));
        Notify(nameof(LengthError)); Notify(nameof(HasLengthError));
        RefreshCommands();
    }

    public bool CanPick => !_setup.IsBusy;

    internal void RefreshCommands()
    {
        Notify(nameof(CanPick));
        foreach (var option in Orientations) option.Command.Refresh();
        foreach (var command in new[] { ChangeSectionCommand, ChangeMaterialCommand, EditMaterialCommand, InsertBeforeCommand, InsertAfterCommand,
            DuplicateCommand, RemoveCommand }) command.Refresh();
    }
}

public sealed class SegmentOrientationOption : ObservableObject
{
    private bool _selected;
    private readonly string _defaultLabel;
    private readonly bool _allowed;
    private string _label;

    internal SegmentOrientationOption(SetupSegmentCard card, SegmentBending bending, string label, double rotation, bool allowed)
    {
        Card = card;
        Bending = bending;
        _defaultLabel = _label = label;
        Rotation = rotation;
        _allowed = allowed;
        Command = new(() => card.Choose(this), () => allowed && card.CanPick);
    }

    public SetupSegmentCard Card { get; }
    internal SegmentBending Bending { get; }
    public string Label => _label;
    public string Hint => _allowed ? Label : Strings.OrientationCoupled;
    public double Rotation { get; }
    public double Size => SetupSegmentCard.IconSize(Rotation);
    public bool ShowLabel => !Card.ShowAngles || Card.Period < 4 || _defaultLabel is "U" or "V";
    public double ButtonWidth => !ShowLabel ? 44 : Card.Period < 4 ? 72 : 54;
    public ActionCommand Command { get; }
    public bool Selected => _selected;
    internal void Update(SegmentBending current)
    {
        bool selected = current == Bending;
        string label = _defaultLabel;
        // Only collapse exact quarter turns in the UI. Keep the actual stored
        // installation visible and never rewrite it when selecting its own icon.
        if (current is SegmentBending.InstalledGeometry { Installation: var angle } &&
            angle.OffsetRadians == 0 && Bending is SegmentBending.InstalledGeometry option && option.Installation.OffsetRadians == 0)
        {
            selected = angle.QuarterTurns % Card.Period == option.Installation.QuarterTurns;
            if (selected) label = $"{angle.QuarterTurns * 90}°";
        }
        if (Set(ref _label, label, nameof(Label))) Notify(nameof(Hint));
        Set(ref _selected, selected, nameof(Selected));
    }
}
