using System.ComponentModel;
using System.Globalization;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Diagnostics;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Desktop.State;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Desktop.ViewModels;

public enum ProjectSetupMode { Create, Edit }

/// <summary>The properties of one segment in the setup; the selected segment's working copy lives in the view model.</summary>
internal sealed record SegmentDraft(Guid Id, Length? Length, Material? Material, ISectionDefinition? Section,
    SegmentBending Bending, string? Name);
public enum ProjectSetupPage { Overview, MaterialSelection, SectionDefinition }

public sealed class ProjectSetupViewModel : ObservableObject
{
    private readonly Func<ProjectSetupViewModel, Task<bool>> _apply;
    private readonly InteractionPerformance? _performance;
    private readonly EditorDocument? _originalDocument;
    private readonly bool _recovered;
    private bool _acceptedInfo;
    private ISectionDefinition? _selectedSection;
    private Material? _selectedMaterial;
    private SegmentBending _bending;
    private BeamMechanics _mechanics;
    private string? _sectionDisplayName;
    private ResultPresentationOptions _resultPresentation;
    private ProjectSetupPage _page;
    private object? _step;
    private MaterialSelectionViewModel? _materials;
    private bool _definitionBusy;
    private readonly bool _canCancel;
    private ProjectSetupDraft _confirmedDraft;
    // All segments of the setup. The working fields above hold the selected segment's material, section, bending and
    // name and are authoritative for it; the length of every segment lives in its draft.
    private readonly List<SegmentDraft> _segments = [];
    private int _selectedSegment;

    public ProjectSetupViewModel(ProjectSetupMode mode, Section section, Material material,
        Action<ProjectSetupViewModel> apply, Action cancel, ResultPresentationOptions? resultPresentation = null)
        : this(mode, section, ProjectSetupDraft.DefaultBending, material, apply, cancel, resultPresentation) { }

    public ProjectSetupViewModel(ProjectSetupMode mode, ISectionDefinition? section, SegmentBending bending,
        Material? material, Action<ProjectSetupViewModel> apply, Action cancel,
        ResultPresentationOptions? resultPresentation = null, MainWindowViewModel? libraries = null)
        : this(mode, section, bending, material, setup => { apply(setup); return Task.FromResult(true); },
            cancel, resultPresentation, libraries) { }

    public ProjectSetupViewModel(ProjectSetupMode mode, ISectionDefinition? section, SegmentBending bending,
        Material? material, Func<ProjectSetupViewModel, Task<bool>> apply, Action cancel,
        ResultPresentationOptions? resultPresentation = null, MainWindowViewModel? libraries = null,
        EditorDocument? originalDocument = null, bool canCancel = false, ProjectSetupDraft? recoveredDraft = null,
        ProjectInfo? originalInfo = null,
        InteractionPerformance? performance = null, BeamMechanics? mechanics = null)
    {
        if (mode == ProjectSetupMode.Edit)
        {
            ArgumentNullException.ThrowIfNull(section);
            ArgumentNullException.ThrowIfNull(material);
        }
        ArgumentNullException.ThrowIfNull(bending);
        // An edited project and a recovered draft bring their contract; a new project states it, and the historical
        // callers get it from the description they pass.
        _mechanics = originalDocument?.Mechanics ?? recoveredDraft?.EffectiveMechanics ?? mechanics
            ?? (bending is SegmentBending.InstalledGeometry ? BeamMechanics.GlobalBending : BeamMechanics.LegacyPlanar);
        if (section is null && originalDocument is null && recoveredDraft?.Bending is null)
            bending = ProjectSetupDraft.EmptyBending(_mechanics);
        ValidateBending(section, bending);
        Mode = mode; _selectedSection = section; _bending = bending; _selectedMaterial = material;
        _canCancel = canCancel;
        _performance = performance;
        _originalDocument = originalDocument;
        _sectionDisplayName = recoveredDraft?.SectionDisplayName ?? originalDocument?.Segments[0].SectionDisplayName;
        if (originalDocument is not null)
            _segments.AddRange(originalDocument.Segments.Select(g => new SegmentDraft(g.Id, g.Length, g.Material, g.Section,
                g.Bending, g.SectionDisplayName)));
        else
        {
            // The first segment is the selected one; its working fields are the constructor arguments.
            _segments.Add(new(Guid.NewGuid(), recoveredDraft?.Length ?? (mode == ProjectSetupMode.Edit ? Length.FromMillimeters(1000) : null),
                null, null, bending, null));
            foreach (var further in recoveredDraft?.FurtherSegments ?? [])
                _segments.Add(new(Guid.NewGuid(), further.Length, further.Material, further.Section, further.Bending, further.SectionDisplayName));
        }
        _recovered = recoveredDraft is not null;
        CalculationTitleInput = new(this, recoveredDraft is not null ? recoveredDraft.CalculationTitle : originalInfo?.CalculationTitle);
        ProjectTitleInput = new(this, recoveredDraft is not null ? recoveredDraft.ProjectTitle : originalInfo?.ProjectTitle);
        ReferenceInput = new(this, recoveredDraft is not null ? recoveredDraft.Reference : originalInfo?.Reference);
        AuthorInput = new(this, recoveredDraft is not null ? recoveredDraft.Author : originalInfo?.Author);
        _confirmedDraft = Draft;
        _baseline = _recovered ? new ProjectSetupDraft(Mechanics: _mechanics) : _confirmedDraft;
        OriginalMaterial = IsEdit ? material : null;
        _resultPresentation = resultPresentation ?? ResultPresentationOptions.Default;
        Libraries = libraries; _apply = apply;
        RefreshCards();
        RefreshLength();
        ApplyCommand = new(ConfirmAsync, () => CanApply);
        CancelCommand = new(cancel, () => CanCancel && !IsBusy);
        ChangeMaterialCommand = new(ShowMaterials, () => !IsBusy);
        ChangeSectionCommand = new(ShowSections, () => !IsBusy);
        AddSegmentCommand = new(() => InsertSegment(_segments.Count), () => !IsBusy);
    }
    public event Action<ProjectSetupViewModel>? ConfirmedDraftChanged;
    public ProjectSetupDraft Draft
    {
        get
        {
            var all = AllSegments();
            var first = all[0];
            return new(first.Length, first.Material, first.Section, first.Bending, first.Name,
                CalculationTitleInput.ConfirmedValue, ProjectTitleInput.ConfirmedValue, ReferenceInput.ConfirmedValue,
                AuthorInput.ConfirmedValue, all.Skip(1).Select(g => new SetupSegmentDraft(g.Length, g.Material, g.Section, g.Bending, g.Name)).ToArray(),
                _mechanics);
        }
    }
    public ProjectInfoInput CalculationTitleInput { get; private set; }
    public ProjectInfoInput ProjectTitleInput { get; private set; }
    public ProjectInfoInput ReferenceInput { get; private set; }
    public ProjectInfoInput AuthorInput { get; private set; }
    private readonly ProjectSetupDraft _baseline;
    internal bool HasPendingChanges
    {
        get
        {
            var draft = Draft;
            if (IsEdit && _originalDocument is { } original &&
                !original.Segments.Select(g => g.Id).SequenceEqual(_segments.Select(g => g.Id))) return true;
            if (InfoInputs.Any(i => ProjectInfo.Optional(i.Text) != i.ConfirmedValue)) return true;
            for (int i = 0; i < Cards.Count; i++)
            {
                if (Cards[i].HasAngleError) return true;
                var input = Cards[i].LengthInput;
                if (!input.IsEditing) continue;
                if (!input.TryGetLength(out var value))
                {
                    if (_segments[i].Length is not null || !string.IsNullOrWhiteSpace(input.Text)) return true;
                    continue;
                }
                if (i == 0) draft = draft with { Length = value };
                else if (draft.FurtherSegments is { } further)
                {
                    var copy = further.ToArray();
                    copy[i - 1] = copy[i - 1] with { Length = value };
                    draft = draft with { FurtherSegments = copy };
                }
            }
            return !_baseline.ContentEquals(draft) || Definition?.HasPendingChanges == true ||
                CurrentStep is MaterialSelectionViewModel { HasPendingCopy: true };
        }
    }

    public bool CanSuggestAuthor => !IsEdit && !_recovered && !_acceptedInfo && Info is null;
    public bool RememberAuthor => !IsEdit && Info is not null && (_acceptedInfo || !_recovered);
    public void SetInformation(ProjectInfo? value)
    {
        _acceptedInfo = true;
        CalculationTitleInput = new(this, value?.CalculationTitle);
        ProjectTitleInput = new(this, value?.ProjectTitle);
        ReferenceInput = new(this, value?.Reference);
        AuthorInput = new(this, value?.Author);
        DraftCommitted();
    }

    private IEnumerable<ProjectInfoInput> InfoInputs => [CalculationTitleInput, AuthorInput, ProjectTitleInput, ReferenceInput];
    public ProjectInfo? Info => ProjectInfo.Normalize(new(CalculationTitleInput.ConfirmedValue,
        ProjectTitleInput.ConfirmedValue, ReferenceInput.ConfirmedValue, AuthorInput.ConfirmedValue));
    internal void RefreshInfo() { Notify(nameof(CanApply)); ApplyCommand?.Refresh(); }
    internal void InfoCommitted() { RefreshInfo(); DraftCommitted(); }
    private void DraftCommitted()
    {
        if (IsEdit) return;
        var draft = Draft;
        if (_confirmedDraft.ContentEquals(draft)) return;
        _confirmedDraft = draft;
        ConfirmedDraftChanged?.Invoke(this);
    }
    internal string? ReturnField { get; set; }
    internal double ScrollOffset { get; set; }
    internal MainWindowViewModel? Libraries { get; }
    public ProjectSetupMode Mode { get; }
    public EditorViewModel? HostEditor => IsEdit ? Libraries?.Editor : null;
    public bool IsDocked => HostEditor is not null;
    public SetupSegmentCard SelectedCard => Cards[_selectedSegment];
    public bool IsEdit => Mode == ProjectSetupMode.Edit;
    public bool CanCancel => IsEdit || _canCancel;
    public bool IsBusy => Libraries?.IsBusy == true || Definition?.IsBusy == true;
    public ProjectSetupPage Page => _page;
    public object? CurrentStep => _step;
    public SectionDefinitionViewModel? Definition => CurrentStep as SectionDefinitionViewModel;
    /// <summary>The overview is the current page. It stays on screen behind a material form opened from a card.</summary>
    public bool ShowsOverview => Page == ProjectSetupPage.Overview;
    /// <summary>The overview is the current page and no form is open over it, so it accepts input.</summary>
    public bool IsOverview => ShowsOverview && !IsEditingMaterial;
    /// <summary>The material selection that is the current page, or the one holding a form opened from a card.</summary>
    internal MaterialSelectionViewModel? ActiveMaterials =>
        CurrentStep as MaterialSelectionViewModel ?? (_materials?.IsEditing == true ? _materials : null);
    public MaterialEditorViewModel? MaterialEditor => ActiveMaterials?.Editor;
    public bool IsEditingMaterial => MaterialEditor is not null;
    public bool IsSectionDefinition => Page == ProjectSetupPage.SectionDefinition;
    public string Title => IsEdit ? Strings.BeamSections : Strings.NewProject;
    public string Subtitle => IsEdit ? Strings.EditSetupSubtitle : Strings.SetupSubtitle;
    public string PrimaryAction => IsEdit ? Strings.Apply : Strings.CreateProject;
    public Material? OriginalMaterial { get; }
    /// <summary>The length of the first segment, which for a beam of one segment is the beam length.</summary>
    public Length? SelectedLength => _segments[0].Length;
    /// <summary>The length input of the first segment.</summary>
    public LengthInputViewModel LengthInput => Cards[0].LengthInput;
    public string? LengthError => LengthInput.HasError ? LengthInput.ErrorText : null;
    public bool HasLengthError => LengthError is not null;
    /// <summary>The confirmed total. TotalText shows the live preview, including unconfirmed input.</summary>
    public Length? TotalLength => Evaluate(AllSegments()).Total;
    private UnitDefinition LengthUnit => ResultPresentation.Profile[QuantityKind.BeamLength];
    public string TotalText => _preview.Total is { } total
        ? QuantityFormatter.FormatInput(total.Meters, LengthUnit, ResultPresentation) : "—";

    private sealed record ChainEvaluation(Length[] Ends, Length? Total, string? Error);
    private ChainEvaluation _preview = new([], null, null);

    internal string Range(int index)
    {
        if (index < 0 || index >= _preview.Ends.Length) return "—";
        string Position(double meters) => QuantityFormatter.FormatInputNumber(meters, LengthUnit, ResultPresentation);
        return Position(index == 0 ? 0 : _preview.Ends[index - 1].Meters) + " … "
            + Position(_preview.Ends[index].Meters) + " " + LengthUnit.Symbol;
    }

    public bool CanApply => IsOverview && !IsBusy && CanConfirm(ChainWithBuffers());

    private bool CanConfirm(List<SegmentDraft> chain) =>
        Cards.All(c => c.AngleError is null) && chain.All(g => g.Section is not null && g.Material?.StrengthType is not null && ValidateProjectMaterial(g.Material) is null)
        && IsCompatible(chain) && Evaluate(chain) is { Total: not null, Error: null };

    private List<SegmentDraft> ChainWithBuffers()
    {
        var all = AllSegments();
        for (int i = 0; i < all.Count; i++)
        {
            var input = Cards[i].LengthInput;
            if (input.IsEditing)
                all[i] = all[i] with { Length = input.TryGetLength(out var length) ? length : null };
        }
        return all;
    }

    private ChainEvaluation Evaluate(IReadOnlyList<SegmentDraft> chain)
    {
        var ends = new Length[chain.Count];
        double end = 0;
        for (int i = 0; i < chain.Count; i++)
        {
            if (chain[i].Length is not { } length)
                return new(ends[..i], null, MissingReference(chain));
            if (!EditorDocument.TryNextBoundary(end, length, out end))
                return new(ends[..i], null, string.Format(CultureInfo.CurrentUICulture, Strings.InvalidBoundary, i + 1));
            ends[i] = Length.FromMeters(end);
        }
        return new(ends, ends[^1], ChainError(chain, ends[^1]));
    }

    private string? MissingReference(IReadOnlyList<SegmentDraft> chain)
    {
        if (_originalDocument is not { } doc) return null;
        var ids = chain.Select(g => g.Id).ToHashSet();
        bool Missing(PositionRef? reference) => reference switch
        {
            PositionRef.FromSegmentStart start => !ids.Contains(start.Segment),
            PositionRef.AtSegmentEnd end => !ids.Contains(end.Segment),
            _ => false
        };
        var names = doc.Supports.Where(s => Missing(s.Reference)).Select(s => s.Name)
            .Concat(doc.Loads.Where(s => Missing(s.Reference)).Select(s => s.Name))
            .Concat(doc.DistributedLoads.Where(s => Missing(s.StartReference) || Missing(s.EndReference)).Select(s => s.Name))
            .Concat(doc.MomentReleases.Where(s => Missing(s.Reference)).Select(s => s.Name)).ToArray();
        return names.Length == 0 ? null : string.Format(CultureInfo.CurrentCulture, Strings.SegmentChangeBlocked, string.Join(", ", names));
    }

    // ---- Segments: the beam is a chain of segments, each with its own card (Create and Edit) ----
    public bool ShowFooterLength => !IsDocked && HasSeveralSegments;
    public bool HasSeveralSegments => _segments.Count > 1;
    public string SelectedSegmentTitle => string.Format(CultureInfo.CurrentUICulture, Strings.SegmentSelected, _selectedSegment + 1);
    public System.Collections.ObjectModel.ObservableCollection<SetupSegmentCard> Cards { get; } = [];
    internal event Action<Guid>? SegmentAdded;
    public ActionCommand AddSegmentCommand { get; }
    /// <summary>The mechanical contract of the project being set up.</summary>
    public BeamMechanics Mechanics => _mechanics;

    private static IEnumerable<SectionDescription> Descriptions(IEnumerable<SegmentDraft> chain) => chain
        .Where(segment => segment.Section is not null).Select(segment => new SectionDescription(segment.Section!, segment.Bending));

    // Only confirmed sections count; a segment without one restricts nothing.
    private bool IsCompatible(IEnumerable<SegmentDraft> chain) =>
        BendingCompatibility.Evaluate(_mechanics, Descriptions(chain)).IsValid;

    // The chain with this section in the selected segment.
    private bool FitsSelected(ISectionDefinition section, SegmentBending bending)
    {
        var all = AllSegments();
        all[_selectedSegment] = all[_selectedSegment] with { Section = section, Bending = bending };
        return IsCompatible(all);
    }

    private string? _segmentError;

    /// <summary>Why the last change of the segment chain was rejected; null when there is nothing to say.</summary>
    public string? SegmentError
    {
        get => _segmentError;
        private set { if (Set(ref _segmentError, value)) Notify(nameof(HasSegmentError)); }
    }
    public bool HasSegmentError => _segmentError is not null;

    public int SelectedSegmentIndex
    {
        get => _selectedSegment;
        set
        {
            if (IsBusy || value < 0 || value >= _segments.Count || value == _selectedSegment) return;
            _segments[_selectedSegment] = CurrentDraft();
            Load(value);
        }
    }

    private SegmentDraft CurrentDraft() => _segments[_selectedSegment] with
    { Material = _selectedMaterial, Section = _selectedSection, Bending = _bending, Name = _sectionDisplayName };
    private List<SegmentDraft> AllSegments()
    {
        var all = _segments.ToList();
        all[_selectedSegment] = CurrentDraft();
        return all;
    }
    private void Load(int index)
    {
        var draft = _segments[index];
        _selectedSegment = index;
        _selectedMaterial = draft.Material; _selectedSection = draft.Section; _bending = draft.Bending;
        _sectionDisplayName = draft.Name;
        RefreshSegments();
        RefreshSection();
        foreach (var name in new[] { nameof(SelectedMaterial), nameof(HasMaterial), nameof(MaterialName), nameof(MaterialSummary),
            nameof(MaterialSummaryText), nameof(YoungsModulus), nameof(YieldStrength), nameof(Density), nameof(PoissonRatio),
            nameof(HasDensity), nameof(HasPoissonRatio), nameof(MaterialError), nameof(HasMaterialError), nameof(SelectedSection) }) Notify(name);
    }
    private void RefreshSegments()
    {
        RefreshCards();
        foreach (var name in new[] { nameof(SelectedSegmentIndex), nameof(SelectedCard), nameof(SelectedSegmentTitle), nameof(HasSeveralSegments), nameof(ShowFooterLength),
            nameof(TotalLength), nameof(SelectedLength), nameof(CanApply) }) Notify(name);
        RefreshLength();
    }

    // Brings the cards up to date. A card keeps its identity and its input session for as long as its segment exists.
    private void RefreshCards()
    {
        var all = AllSegments();
        for (int i = 0; i < all.Count; i++)
        {
            int at = Cards.Select(c => c.Id).ToList().IndexOf(all[i].Id);
            if (at < 0) Cards.Insert(i, NewCard(all[i].Id));
            else if (at != i) Cards.Move(at, i);
        }
        while (Cards.Count > all.Count) Cards.RemoveAt(Cards.Count - 1);
        bool hasManual = all.Any(g => g.Section is { } section && BendingCompatibility.IsManual(section));
        for (int i = 0; i < all.Count; i++)
            Cards[i].Update(i + 1, all.Count, i == _selectedSegment, all[i], ResultPresentation, hasManual);
    }

    private SetupSegmentCard NewCard(Guid id)
    {
        var card = new SetupSegmentCard(this, id, new LengthInputViewModel(() => _segments.FirstOrDefault(g => g.Id == id)?.Length,
            length => CommitSegmentLength(id, length), () => IsBusy || Libraries?.PreserveSetupInputs == true,
            () => ResultPresentation.Profile[QuantityKind.BeamLength], retainRejectedOnBlur: true,
            readPresentation: () => ResultPresentation, isBlocked: () => IsBusy));
        card.LengthInput.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(LengthInputViewModel.Text) or nameof(LengthInputViewModel.IsEditing)
                or nameof(LengthInputViewModel.HasError) or nameof(LengthInputViewModel.ErrorText)) RefreshLength();
        };
        return card;
    }

    /// <summary>The segments of the setup in order, with the working copy of the selected one.</summary>
    internal IReadOnlyList<EditorSegment> BuildSegments() => Array.AsReadOnly(AllSegments().Select(g => new EditorSegment(
        g.Material ?? throw new InvalidOperationException("A segment has no material."),
        g.Section ?? throw new InvalidOperationException("A segment has no section."), g.Bending, g.Name)
        { Id = g.Id, Length = g.Length ?? throw new InvalidOperationException("A segment has no length.") }).ToArray());

    // Segment chain checks are positional. Incomplete segments use temporary sections of the same bending mode.
    private string? ChainError(IReadOnlyList<SegmentDraft> chain, Length total)
    {
        if (_originalDocument is not { } document) return null;
        var placeholder = document.Segments[0];
        // A square has equal principal moments, so as a placeholder it restricts no other section.
        var placeholderSection = _mechanics == BeamMechanics.GlobalBending
            ? new RectangleSectionGeometry(Length.FromMeters(.1), Length.FromMeters(.1))
            : placeholder.Section;
        var segments = chain.Select(g => new EditorSegment(
            g.Material ?? placeholder.Material, g.Section ?? placeholderSection,
            g.Section is not null ? g.Bending
                : _mechanics == BeamMechanics.GlobalBending ? ProjectSetupDraft.EmptyBending(_mechanics)
                : new SegmentBending.PlanarAxis(placeholderSection.Axes[0].AxisDesignation))
            { Id = g.Id, Length = g.Length!.Value }).ToArray();
        if (segments.Length == 0) return null;
        var change = document.WithSegmentChain(segments, _mechanics);
        if (change.IsAccepted) return null;
        if (change.Rejection == GeometryRejection.IncompatibleSections) return change.Message;
        // A segment without density is reported by its own material (ValidateProjectMaterial) and blocks Apply there;
        // it is no reason to reject a length, a copy or a removal of some other segment.
        if (change.Rejection == GeometryRejection.SelfWeightDensity) return null;
        var names = change.Conflicts.Select(c => c.Role switch
        {
            DistributedLoadEndpoint.Start => $"{c.EntityName} ({Strings.DistributedStartLabel})",
            DistributedLoadEndpoint.End => $"{c.EntityName} ({Strings.DistributedEndLabel})",
            _ => c.EntityName
        });
        // The established message for a beam that has become too short for elements that are all measured from its start.
        var elements = document.Supports.Cast<object>().Concat(document.Loads).Concat(document.DistributedLoads).Concat(document.MomentReleases);
        if (change.Conflicts.All(c => c.Kind == GeometryConflictKind.RuleViolation) && elements.All(IsFixedFromStart)
            && BeamLengthConstraints.Error(document, total, []) is { } legacy)
            return legacy + " " + string.Join(", ", names.Distinct());
        return string.Format(CultureInfo.CurrentCulture, Strings.SegmentChangeBlocked,
            string.Join(", ", names));
    }
    private static bool IsFixedFromStart(object entity) => entity switch
    {
        EditorSupport s => s.Reference is null,
        EditorPointLoad l => l.Reference is null,
        EditorMomentRelease r => r.Reference is null,
        EditorDistributedLoad d => d.StartReference is null && d.EndReference is null,
        _ => true
    };

    private LengthCommitResult CommitSegmentLength(Guid id, Length length)
    {
        if (IsBusy) return new(false, Strings.ProjectBusy);
        if (!(length.Meters > 0)) return new(false, Strings.InvalidLength);
        var all = ChainWithBuffers();
        int index = all.FindIndex(g => g.Id == id);
        if (index < 0) return new(false, Strings.InvalidLength);
        all[index] = all[index] with { Length = length };
        if (Evaluate(all).Error is { } error) return new(false, error);
        SegmentError = null;
        _segments[index] = _segments[index] with { Length = length };
        RefreshSegments(); DraftCommitted();
        return LengthCommitResult.Success;
    }

    // Replaces the chain with the given one and keeps the segment that is selected now selected.
    private void ReplaceSegments(List<SegmentDraft> chain, Guid keepSelected)
    {
        _segments.Clear(); _segments.AddRange(chain);
        int selected = Math.Max(0, chain.FindIndex(g => g.Id == keepSelected));
        Load(selected);
        DraftCommitted();
    }

    /// <summary>Inserts an empty segment so that it gets this place in the chain; it counts once it has a length.</summary>
    internal void InsertSegment(int index)
    {
        if (IsBusy || index < 0 || index > _segments.Count) return;
        var all = AllSegments();
        all.Insert(index, new(Guid.NewGuid(), null, null, null, ProjectSetupDraft.EmptyBending(_mechanics), null));
        SegmentError = null;
        ReplaceSegments(all, IsDocked ? all[index].Id : all[Math.Min(_selectedSegment + (index <= _selectedSegment ? 1 : 0), all.Count - 1)].Id);
        SegmentAdded?.Invoke(all[index].Id);
    }

    internal void DuplicateSegment(Guid id)
    {
        if (IsBusy) return;
        var all = AllSegments();
        int index = all.FindIndex(g => g.Id == id);
        if (index < 0) return;
        var keep = all[_selectedSegment].Id;
        var proposed = ChainWithBuffers();
        if (proposed[index].Length is null && Cards[index].LengthInput.IsEditing)
        { SegmentError = Strings.InvalidLength; return; }
        var copy = proposed[index] with { Id = Guid.NewGuid() };
        proposed.Insert(index + 1, copy);
        all.Insert(index + 1, copy);
        if (Evaluate(proposed).Error is { } error) { SegmentError = error; return; }
        SegmentError = null;
        ReplaceSegments(all, IsDocked ? copy.Id : keep);
        SegmentAdded?.Invoke(copy.Id);
    }

    internal void RemoveSegment(Guid id)
    {
        if (IsBusy || _segments.Count < 2) return;
        var all = AllSegments();
        int index = all.FindIndex(g => g.Id == id);
        if (index < 0) return;
        var selected = all[_selectedSegment].Id;
        var proposed = ChainWithBuffers();
        proposed.RemoveAt(index);
        all.RemoveAt(index);
        if (Evaluate(proposed).Error is { } error) { SegmentError = error; return; }
        SegmentError = null;
        // The dock follows the next row, or the preceding one at the end.
        ReplaceSegments(all, selected == id ? all[IsDocked ? Math.Min(index, all.Count - 1) : Math.Max(0, index - 1)].Id : selected);
    }

    /// <summary>Makes the segment the one whose section and material the steps edit.</summary>
    internal void Activate(Guid id)
    {
        int index = _segments.FindIndex(g => g.Id == id);
        if (index >= 0) SelectedSegmentIndex = index;
    }
    public string? SectionDisplayName => _sectionDisplayName;
    internal string? ValidateProjectMaterial(Material? material) => _originalDocument?.SelfWeight?.Enabled == true
        && material?.Density is null ? Strings.SelfWeightMissingDensity : null;
    public string? MaterialError => ValidateProjectMaterial(SelectedMaterial);
    public bool HasMaterialError => MaterialError is not null;
    public bool HasSection => SelectedSection is not null;
    public ISectionDefinition? SelectedSection
    {
        get => _selectedSection;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            var candidate = Candidate(value);
            if (!AcceptSection(candidate.Section, candidate.Bending, _sectionDisplayName, candidate.Adjustment))
                throw new ArgumentException("The section does not fit the other segments.", nameof(value));
        }
    }

    private (ISectionDefinition Section, SegmentBending Bending, InstallationAdjustment? Adjustment) Candidate(ISectionDefinition section)
    {
        var bending = _bending;
        InstallationAdjustment? adjustment = null;
        if (_mechanics == BeamMechanics.GlobalBending)
        {
            // The representation follows the section: manual values keep an axis, geometry keeps an installation.
            if (!BendingCompatibility.IsManual(section))
            {
                section = SectionDefinitionCompatibility.Normalize(section);
                if (section is IGeometricSectionDefinition geometry)
                {
                    var existing = KeepsInstallation(_selectedSection, section)
                        ? (bending as SegmentBending.InstalledGeometry)?.Installation : null;
                    bool othersManual = _segments.Where((_, i) => i != _selectedSegment)
                        .Any(g => g.Section is { } other && BendingCompatibility.IsManual(other));
                    // Without a compatible candidate the standard one is kept, so that the check below rejects the section.
                    var candidate = section;
                    var chosen = InstallationSelection.Compatible(geometry, othersManual, existing,
                            angle => FitsSelected(candidate, new SegmentBending.InstalledGeometry(angle)))
                        ?? InstallationSelection.Initial(geometry, othersManual, existing);
                    bending = new SegmentBending.InstalledGeometry(chosen);
                    adjustment = InstallationAdjustment.Of(existing, chosen);
                }
            }
            else if (bending is not SegmentBending.PlanarAxis axis || !section.Axes.Any(a => a.AxisDesignation == axis.Axis))
                bending = new SegmentBending.PlanarAxis(section.Axes[0].AxisDesignation);
        }
        else if (bending is SegmentBending.PlanarAxis planar && !section.Axes.Any(a => a.AxisDesignation == planar.Axis))
            bending = new SegmentBending.PlanarAxis(section.Axes[0].AxisDesignation);
        return (section, bending, adjustment);
    }

    // The same form in other dimensions stays as it is installed. A contour is only its own form: another one starts upright.
    private static bool KeepsInstallation(ISectionDefinition? current, ISectionDefinition next) =>
        SectionForms.Of(next) is var form && form == SectionForms.Of(current)
        && (form != SectionEditorType.Contour || ProjectState.SectionContentEquals(current!, next));

    internal string? SectionRejection(ISectionDefinition section) => SectionPlacement(section).Rejection;

    /// <summary>What choosing the section for the selected segment would mean: why it is refused, or which installation it has to get.</summary>
    internal (string? Rejection, InstallationAdjustment? Adjustment) SectionPlacement(ISectionDefinition section)
    {
        var candidate = Candidate(section);
        return FitsSelected(candidate.Section, candidate.Bending) ? (null, candidate.Adjustment)
            : (BendingCompatibility.IsManual(section) ? Strings.ManualBlockedByCoupled : Strings.NoCompatibleOrientation, null);
    }

    internal ProjectDefinitions Definitions => new(AllSegments());

    internal bool PickSection(Libraries.SectionLibraryEntry entry) => PickSection(entry.Section, entry.IsAutomaticName ? null : entry.Name);

    internal bool PickSection(ISectionDefinition section, string? name)
    {
        var candidate = Candidate(section);
        return !IsBusy && AcceptSection(candidate.Section, candidate.Bending, name, candidate.Adjustment);
    }

    private bool AcceptSection(ISectionDefinition section, SegmentBending bending, string? name, InstallationAdjustment? adjustment)
    {
        if (!FitsSelected(section, bending)) return false;
        _selectedSection = section;
        _bending = bending;
        _sectionDisplayName = name;
        SelectedCard.Announce(section, adjustment);
        Notify(nameof(SelectedSection)); RefreshSection(); DraftCommitted();
        return true;
    }

    public SegmentBending Bending
    {
        get => _bending;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ValidateBending(SelectedSection, value);
            if (SelectedSection is { } section && !FitsSelected(section, value))
                throw new ArgumentException("The bending description does not fit the other segments.", nameof(value));
            if (Set(ref _bending, value)) { RefreshSection(); DraftCommitted(); }
        }
    }
    private void ValidateBending(ISectionDefinition? section, SegmentBending bending)
    {
        if (section is null)
        {
            if ((bending is SegmentBending.InstalledGeometry) != (_mechanics == BeamMechanics.GlobalBending))
                throw new ArgumentException("The bending description does not belong to this project.", nameof(bending));
            return;
        }
        if (bending is SegmentBending.PlanarAxis planar) section.GetAxis(planar.Axis);
        if (!BendingCompatibility.Evaluate(_mechanics, [new(section, bending)]).IsValid)
            throw new ArgumentException("The bending description does not belong to this section.", nameof(bending));
    }
    private SectionAxisProperties? SelectedAxis => _bending is SegmentBending.PlanarAxis planar
        ? SelectedSection?.GetAxis(planar.Axis) : null;
    public Material? SelectedMaterial
    {
        get => _selectedMaterial;
        set
        {
            if (!Set(ref _selectedMaterial, value)) return;
            foreach (var name in new[] { nameof(HasMaterial), nameof(MaterialName), nameof(MaterialSummary), nameof(MaterialSummaryText), nameof(YoungsModulus), nameof(YieldStrength),
                nameof(Density), nameof(PoissonRatio), nameof(HasDensity), nameof(HasPoissonRatio), nameof(CanApply),
                nameof(MaterialError), nameof(HasMaterialError) }) Notify(name);
            RefreshCards(); RefreshLength(); DraftCommitted();
        }
    }
    public bool HasMaterial => SelectedMaterial is not null;
    public string MaterialName => SelectedMaterial is { } material ? MaterialDisplay.Format(material) : Strings.SelectMaterialRequired;
    public TechnicalText MaterialSummaryText => SelectedMaterial is null ? (TechnicalText)"" : MaterialSummaryTextOf(SelectedMaterial, ResultPresentation);
    internal static TechnicalText MaterialSummaryTextOf(Material material, ResultPresentationOptions presentation) =>
        TechnicalSymbols.YoungsModulus + " " + QuantityFormatter.FormatInput(material.YoungsModulus.Pascals,
            presentation.Profile[QuantityKind.YoungsModulus], presentation) + " · "
        + MaterialStrengthDisplay.SummaryText(material, presentation) + " " + presentation.Profile[QuantityKind.MaterialStrength].Symbol;
    public string MaterialSummary => MaterialSummaryText.PlainText;
    public string? StartupError => Libraries?.BuiltInError;
    public bool HasStartupError => StartupError is not null;
    public string SectionName => SelectedSection is { } section
        ? SectionDisplayName ?? SectionDisplay.Name(section, ResultPresentation) : Strings.SectionSelection;
    public string AxisSummary => AxisSummaryOf(SelectedSection, Bending, ResultPresentation);
    internal static string AxisSummaryOf(ISectionDefinition? section, SegmentBending bending, ResultPresentationOptions presentation) => section is null ? ""
        : bending switch
        {
            SegmentBending.PlanarAxis planar => Strings.BendingAxis + " " + new AxisChoice(planar.Axis).Label
                + (section.Axes.Count == 2 && SectionDefinitionViewModel.HaveEquivalentProperties(section.Axes[0], section.Axes[1])
                    ? " · " + Strings.SectionDefinitionEquivalent : ""),
            SegmentBending.InstalledGeometry installed => Strings.InstallationAngle + " "
                + QuantityFormatter.FormatInstallationAngle(installed.Installation.Radians, presentation),
            _ => ""
        };
    public SectionEditorType SectionType => SectionForms.Of(SelectedSection);
    public ResultPresentationOptions ResultPresentation => _resultPresentation;
    public string Area => SelectedSection is { } section ? SectionProperty(section.Area.SquareMeters, QuantityKind.Area) : "";
    public string Inertia => SelectedAxis is { } axis ? SectionProperty(axis.SecondMomentOfArea.MetersToTheFourth, QuantityKind.SecondMomentOfArea) : "";
    public string Modulus => !IsAsymmetric ? PositiveModulus : "W+ = " + PositiveModulus + "; W− = " + NegativeModulus;
    public bool IsAsymmetric => SelectedAxis is { } axis && axis.PositiveSectionModulus != axis.NegativeSectionModulus;
    public string PositiveModulus => SelectedAxis is { } axis ? SectionProperty(axis.PositiveSectionModulus.CubicMeters, QuantityKind.SectionModulus) : "";
    public string NegativeModulus => SelectedAxis is { } axis ? SectionProperty(axis.NegativeSectionModulus.CubicMeters, QuantityKind.SectionModulus) : "";
    public string YoungsModulus => SelectedMaterial is { } m ? Given(m.YoungsModulus.Pascals, QuantityKind.YoungsModulus) : "";
    public string YieldStrength => SelectedMaterial is { } m ? Given(m.YieldStrength.Pascals, QuantityKind.MaterialStrength) : "";
    public bool HasDensity => SelectedMaterial?.Density is not null;
    public bool HasPoissonRatio => SelectedMaterial?.PoissonRatio is not null;
    public string Density => SelectedMaterial?.Density is { } rho ? Given(rho.KilogramsPerCubicMeter, QuantityKind.Density) : "";
    public string PoissonRatio => SelectedMaterial?.PoissonRatio is { } nu ? Given(nu.Value, QuantityKind.PoissonRatio) : "";
    public AsyncActionCommand ApplyCommand { get; }
    public ActionCommand CancelCommand { get; }
    public ActionCommand ChangeMaterialCommand { get; }
    public ActionCommand ChangeSectionCommand { get; }

    private void RefreshLength()
    {
        var previous = _preview;
        _preview = Evaluate(ChainWithBuffers());
        // Focusing a length field refreshes too; that must not erase why a removal or a copy was refused.
        if (_preview.Error != previous.Error || !_preview.Ends.SequenceEqual(previous.Ends)) SegmentError = _preview.Error;
        foreach (var card in Cards)
        {
            card.RefreshRange();
            card.LengthInput.ClearResolvedConflict(_preview.Error);
        }
        Notify(nameof(TotalText));
        Notify(nameof(LengthError)); Notify(nameof(HasLengthError)); Notify(nameof(CanApply)); ApplyCommand?.Refresh();
    }
    public void ShowMaterials()
    {
        if (IsBusy || IsEditingMaterial) return;
        if (IsOverview || _materials is null) _materials = new MaterialSelectionViewModel(this);
        _materials.Refresh();
        Navigate(ProjectSetupPage.MaterialSelection, _materials);
    }
    internal void EditMaterial(Material? source)
    {
        if (IsBusy || !IsOverview) return;
        // The form opens over the cards: no page change, the selection only owns the form.
        _materials = new MaterialSelectionViewModel(this);
        _materials.EditProjectCopy(source);
    }

    internal void MaterialFormChanged()
    {
        foreach (var name in new[] { nameof(MaterialEditor), nameof(IsEditingMaterial), nameof(IsOverview), nameof(CanApply) }) Notify(name);
        ApplyCommand.Refresh();
    }

    internal bool PickMaterial(Material material)
    {
        if (IsBusy || ValidateProjectMaterial(material) is not null) return false;
        if (material.StrengthType is null) EditMaterial(material);
        else SelectedMaterial = material;
        return true;
    }

    public void ShowSections() => ShowSections(false);
    internal void ShowSections(bool createNew) => OpenDefinition(!createNew && SelectedSection is { } section
        ? new(section, Bending, SectionDisplayName) : null);

    internal void ConfigureNewSection(Action resume)
    {
        _resumeSelection = resume;
        ShowSections(true);
    }
    private Action? _resumeSelection;

    /// <summary>
    /// Lets the user import a section of a CAD drawing for the selected segment and opens it in the section editor. The segment
    /// changes only when the editor is confirmed.
    /// </summary>
    internal async Task ImportSectionAsync()
    {
        if (IsBusy || !IsOverview || Libraries is not { } main || await main.ImportSectionAsync() is not { } imported) return;
        // The definition the segment already has is not a new one, so it stays installed as it is.
        bool same = SelectedSection is { } current && ProjectState.SectionContentEquals(current, imported.Section);
        OpenDefinition(same ? new(SelectedSection!, Bending, SectionDisplayName) : null, imported);
    }

    private void OpenDefinition(SectionDefinitionInitialState? initial, ImportedSection? imported = null)
    {
        if (IsBusy || IsSectionDefinition || IsEditingMaterial) return;
        var library = Libraries is { } main ? new SectionDefinitionLibrary(main) : null;
        var others = _mechanics == BeamMechanics.GlobalBending
            ? Descriptions(AllSegments().Where((_, index) => index != _selectedSegment)).ToArray() : null;
        var definition = new SectionDefinitionViewModel(ResultPresentation, library,
            initialState: initial,
            preserveInputs: () => Libraries?.PreserveSetupInputs == true,
            isWorkspaceBusy: () => Libraries?.IsBusy == true,
            otherSections: others) { ImportSection = Libraries is { } importer ? importer.ImportSectionAsync : null, TargetTitle = Cards[SelectedSegmentIndex].Title };
        if (imported is not null) definition.StartWithContour(imported);
        definition.CloseRequested += FinishDefinition;
        definition.PropertyChanged += DefinitionChanged;
        if (Libraries is { } owner)
        {
            definition.Host = SectionLibraryViewModel.ForProject(owner, this, definition, initial is null || imported is not null);
        }
        Navigate(ProjectSetupPage.SectionDefinition, definition);
    }
    private void FinishDefinition(SectionDefinitionResult? result)
    {
        if (IsBusy) return;
        // The definition does not confirm an incompatible section; the chain is checked again at the point of entry.
        if (result is not null && !AcceptSection(result.Section, result.Bending,
            result.IsAutomaticName ? null : result.DisplayName, Definition?.Adjustment)) return;
        var resume = _resumeSelection;
        _resumeSelection = null;
        ShowOverview();
        if (result is null) resume?.Invoke();
    }
    private void DefinitionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SectionDefinitionViewModel.CanUndo) or nameof(SectionDefinitionViewModel.CanRedo))
        { Libraries?.RefreshHistoryState(); return; }
        if (e.PropertyName != nameof(SectionDefinitionViewModel.IsBusy) || _definitionBusy == Definition?.IsBusy) return;
        _definitionBusy = Definition?.IsBusy == true;
        RefreshLibraryState(); Libraries?.RefreshWorkspaceState();
    }
    public void ShowOverview() { if (!IsBusy) Navigate(ProjectSetupPage.Overview, null); }
    public void Escape()
    {
        if (IsBusy) return;
        if (ActiveMaterials is { IsEditing: true } editing) { editing.EndEdit(); return; }
        switch (Page)
        {
            case ProjectSetupPage.MaterialSelection:
                ShowOverview();
                break;
            case ProjectSetupPage.SectionDefinition: Definition?.CancelCommand.Execute(null); break;
            default: CancelCommand.Execute(null); break;
        }
    }
    public async Task<bool> ConfirmAsync()
    {
        if (MaterialEditor is { } material) return await material.ConfirmAsync();
        if (Definition is { } definition) return await definition.ConfirmAsync();
        return await ConfirmOverviewAsync();
    }

    private Task<bool> ConfirmOverviewAsync()
    {
        if (!IsOverview || IsBusy) return Task.FromResult(false);
        // The context ends with synchronous confirmation, before any asynchronous setup work can yield.
        using var measurement = IsEdit ? InteractionPerformance.Measure(_performance, InteractionAction.ProjectSetup) : default;
        bool infoAccepted = true;
        foreach (var input in InfoInputs) infoAccepted &= input.Confirm();
        var proposed = ChainWithBuffers();
        if (!infoAccepted || !CanConfirm(proposed))
        {
            foreach (var card in Cards)
                if (card.LengthInput.IsEditing && !card.LengthInput.TryGetLength(out _)) card.LengthInput.Confirm();
            return Task.FromResult(false);
        }
        for (int i = 0; i < proposed.Count; i++) _segments[i] = proposed[i];
        foreach (var card in Cards)
            if (card.LengthInput.IsEditing) card.LengthInput.AcceptChain();
        RefreshSegments();
        DraftCommitted();
        return _apply(this);
    }
    private void Navigate(ProjectSetupPage page, object? step)
    {
        if (Definition is { } previous)
        {
            previous.CloseRequested -= FinishDefinition; previous.PropertyChanged -= DefinitionChanged;
        }
        _page = page; _step = step; _definitionBusy = false;
        RefreshUpgradeCommand();
        foreach (var name in new[] { nameof(Page), nameof(CurrentStep), nameof(ShowsOverview), nameof(IsOverview), nameof(IsSectionDefinition), nameof(CanApply) }) Notify(name);
        ApplyCommand.Refresh(); Libraries?.RefreshWorkspaceState();
    }
    public bool CanApplyInputUnits(UnitProfile profile) => (Cards.All(card => !card.LengthInput.IsEditing)
        || profile[QuantityKind.BeamLength].Id == ResultPresentation.Profile[QuantityKind.BeamLength].Id)
        && (Definition?.CanApplyInputUnits(profile) ?? true)
        && (!IsEditingMaterial
            || new[] { QuantityKind.YoungsModulus, QuantityKind.MaterialStrength, QuantityKind.Density, QuantityKind.PoissonRatio }
                .All(kind => profile[kind].Id == ResultPresentation.Profile[kind].Id));
    internal void ApplyResultPresentation(ResultPresentationOptions options)
    {
        if (!Set(ref _resultPresentation, options, nameof(ResultPresentation))) return;
        foreach (var card in Cards) card.LengthInput.Refresh(preserveError: card.LengthInput.IsEditing);
        RefreshSection();
        Definition?.ApplyResultPresentation(options);
        Definition?.Host?.Refresh();
        foreach (var name in new[] { nameof(MaterialSummary), nameof(MaterialSummaryText), nameof(YoungsModulus), nameof(YieldStrength), nameof(Density), nameof(PoissonRatio) }) Notify(name);
        ActiveMaterials?.Refresh();
    }
    private void RefreshSection()
    {
        RefreshCards();
        RefreshLength();
        RefreshUpgradeCommand();
        foreach (var name in new[] { nameof(HasSection), nameof(CanApply), nameof(SectionName), nameof(SectionDisplayName), nameof(Bending), nameof(AxisSummary), nameof(SectionType),
            nameof(Area), nameof(Inertia), nameof(Modulus), nameof(IsAsymmetric), nameof(PositiveModulus), nameof(NegativeModulus) }) Notify(name);
        ApplyCommand.Refresh();
    }
    internal void RefreshLibraryState()
    {
        foreach (var name in new[] { nameof(IsBusy), nameof(CanApply), nameof(CanCancel), nameof(MaterialName), nameof(StartupError), nameof(HasStartupError) }) Notify(name);
        RefreshBusyDependentCommands();
        ActiveMaterials?.Refresh();
        Definition?.RefreshLibraryState();
        Definition?.Host?.Refresh();
    }
    /// <summary>
    /// Every command whose availability follows <see cref="IsBusy"/>, the actions of the cards included: the setup
    /// is created while the libraries still load, so each of them has to learn when the busy phase ends.
    /// </summary>
    private void RefreshBusyDependentCommands()
    {
        ApplyCommand.Refresh(); CancelCommand.Refresh(); ChangeMaterialCommand.Refresh(); ChangeSectionCommand.Refresh();
        AddSegmentCommand.Refresh();
        RefreshUpgradeCommand();
        foreach (var card in Cards) card.RefreshCommands();
    }
    private void RefreshUpgradeCommand()
    {
    }
    private string Given(double si, QuantityKind kind) => QuantityFormatter.FormatInput(si, ResultPresentation.Profile[kind], ResultPresentation);
    private string SectionProperty(double si, QuantityKind kind) => SectionDisplay.Property(SelectedSection!, si, kind, ResultPresentation);
}

public abstract class SetupStepViewModel(ProjectSetupViewModel? setup, MainWindowViewModel? owner) : ObservableObject
{
    protected ProjectSetupViewModel? Project { get; } = setup;
    protected MainWindowViewModel? Libraries { get; } = owner ?? setup?.Libraries;
    protected ResultPresentationOptions Presentation => Project?.ResultPresentation ?? Libraries!.ResultPresentation;
    public bool IsBusy => Project?.IsBusy ?? Libraries!.IsBusy;
    public virtual void Refresh() => Notify(nameof(IsBusy));
}
