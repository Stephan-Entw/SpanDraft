using System.Collections.ObjectModel;
using System.Globalization;
using SpanDraft.Core.Materials;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Desktop.ViewModels;

public enum MaterialSelectionKind { BuiltIn, User, Project }
public enum MaterialFilterKind { All, Category, Project, BuiltIn, User }
public sealed record MaterialFilter(MaterialFilterKind Kind, string Label, MaterialCategory? Category = null);

/// <summary>One line of the material list: a group header or a material.</summary>
public interface IMaterialListRow { string AccessibleName { get; } }

/// <summary>A group header. It is never a material selection. The project group has no category and does not collapse.</summary>
public sealed class MaterialGroupRow : ObservableObject, IMaterialListRow
{
    private bool _isExpanded = true;
    private int _count;

    internal MaterialGroupRow(string title, MaterialCategory? category, Action<MaterialGroupRow> toggle)
    {
        Title = title;
        Category = category;
        ToggleCommand = new(() => toggle(this));
    }

    public string Title { get; }
    public MaterialCategory? Category { get; }
    public bool CanCollapse => Category is not null;
    public bool IsExpanded { get => _isExpanded; private set => Set(ref _isExpanded, value); }
    public bool IsCollapsed => !IsExpanded;
    public int Count { get => _count; private set => Set(ref _count, value); }
    public string AccessibleName => IsExpanded ? Title : $"{Title} ({Count})";
    public ActionCommand ToggleCommand { get; }

    internal void Update(bool expanded, int count)
    {
        IsExpanded = expanded;
        Count = count;
        Notify(nameof(IsCollapsed));
        Notify(nameof(AccessibleName));
    }
}

/// <summary>Origin is transient browser state; all values belong to the material snapshot.</summary>
public sealed class MaterialSelectionItem(Material material, MaterialSelectionKind kind, Func<ResultPresentationOptions>? readPresentation = null) : ObservableObject, IMaterialListRow
{
    private ResultPresentationOptions Presentation => readPresentation?.Invoke() ?? ResultPresentationOptions.Default;
    public string YoungsModulusUnit => Presentation.Profile[QuantityKind.YoungsModulus].Symbol;
    public string StrengthUnit => Presentation.Profile[QuantityKind.MaterialStrength].Symbol;
    public string DensityUnit => Presentation.Profile[QuantityKind.Density].Symbol;
    public Material Material { get; } = material;
    public MaterialSelectionKind Kind { get; } = kind;
    public bool IsProject => Kind == MaterialSelectionKind.Project;
    public bool IsUser => Kind == MaterialSelectionKind.User;
    public bool IsBuiltIn => Kind == MaterialSelectionKind.BuiltIn;
    public bool IsCurrent { get; init; }
    public bool IsAdjusted { get; init; }
    public string Source => IsProject ? (IsAdjusted ? Strings.AdjustedCopy : Strings.ProjectMaterialOrigin)
        : IsUser ? Strings.MyMaterials : Strings.BuiltInMaterialReadOnly;
    public string OriginLabel => IsCurrent ? Strings.MaterialCurrentEntry : Source;
    public string? ProjectSuffix => IsAdjusted ? Strings.AdjustedCopy :
        IsCurrent ? $"{Usage} · {Strings.CurrentDefinition}" : Usage;
    public bool HasUsage => Usage is not null;
    public string UsageLabel => Usage == Strings.SingleBeam ? Strings.SingleBeam : string.Format(CultureInfo.CurrentUICulture, Strings.MaterialUsage, Usage);
    public string StandardsValue => HasOtherStandards ? OtherStandards : "—";
    public string DensityValue => HasDensity ? $"{Density} {DensityUnit}" : "—";
    public string PoissonValue => PoissonRatio ?? "—";
    public string Name => Material.Name;
    public string? Usage { get; init; }
    public string CategoryCode => MaterialDisplay.CategoryCode(Material.Category);
    public string DisplayName => MaterialDisplay.Format(Material);
    public string? Note => MaterialNoteDisplay.Resolve(Material.Note, CultureInfo.CurrentUICulture);
    public bool HasNote => Material.Note is not null;
    public string? MaterialNumber => Material.MaterialNumber;
    public bool HasMaterialNumber => MaterialNumber is not null;
    public bool HasCategory => true;
    public string CategoryLabel => MaterialSelectionViewModel.Categories().Single(c => c.Value == Material.Category).Label;
    public string OtherStandards => string.Join(" · ", Material.OtherStandards);
    public bool HasOtherStandards => OtherStandards.Length > 0;
    public string YoungsModulus => Given(Material.YoungsModulus.Pascals, QuantityKind.YoungsModulus);
    public string StrengthValue => Given(Material.YieldStrength.Pascals, QuantityKind.MaterialStrength);
    public TechnicalText StrengthLabelText => MaterialStrengthDisplay.LabelText(Material.StrengthType);
    public string StrengthLabel => StrengthLabelText.PlainText;
    public TechnicalText StrengthSummaryText => MaterialStrengthDisplay.SummaryText(Material, Presentation);
    public string StrengthSummary => StrengthSummaryText.PlainText;
    public TechnicalText YoungsModulusLabel => Strings.MaterialYoungsModulus + " " + TechnicalSymbols.YoungsModulus;
    public TechnicalText DensityLabel => Strings.MaterialDensity + " " + TechnicalSymbols.Density;
    public TechnicalText PoissonRatioLabel => Strings.MaterialPoissonRatio + " " + TechnicalSymbols.PoissonRatio;
    public string AccessibleName => DisplayName + " · " + (OriginLabel is { } origin ? origin + " · " : "") + StrengthSummary + " " + StrengthUnit;
    public bool HasDensity => Material.Density is not null;
    public bool HasPoissonRatio => Material.PoissonRatio is not null;
    public string? Density => Material.Density is { } rho ? Given(rho.KilogramsPerCubicMeter, QuantityKind.Density) : null;
    internal void Refresh()
    {
        foreach (string name in new[] { nameof(DensityValue), nameof(PoissonValue), nameof(Note), nameof(YoungsModulus), nameof(StrengthValue), nameof(StrengthSummaryText), nameof(StrengthSummary), nameof(Density), nameof(PoissonRatio), nameof(AccessibleName), nameof(YoungsModulusUnit), nameof(StrengthUnit), nameof(DensityUnit) }) Notify(name);
    }
    public string? PoissonRatio => Material.PoissonRatio is { } nu ? Given(nu.Value, QuantityKind.PoissonRatio) : null;
    private string Given(double si, QuantityKind kind) => QuantityFormatter.FormatInputNumber(si, Presentation.Profile[kind], Presentation);
}

public sealed class MaterialSelectionViewModel : SetupStepViewModel
{
    public string StrengthHeader => string.Format(CultureInfo.CurrentUICulture, Strings.MaterialStrengthColumn, Presentation.Profile[QuantityKind.MaterialStrength].Symbol);
    public TechnicalText YoungsModulusHeader => TechnicalSymbols.YoungsModulus + " [" + Presentation.Profile[QuantityKind.YoungsModulus].Symbol + "]";
    private readonly IReadOnlyList<MaterialSelectionItem> _builtIns;
    private UserMaterialLibrary? _shownLibrary;
    private IReadOnlyList<MaterialSelectionItem> _users = [], _entries = [], _filtered = [];
    private MaterialSelectionItem? _currentEntry, _selected;
    // Both live as long as the view: the collapsed state is not persisted.
    private readonly HashSet<MaterialCategory> _collapsed = [];
    private readonly Dictionary<object, MaterialGroupRow> _groups = [];
    private static readonly object ProjectGroup = new();
    private readonly Guid? _target;
    private readonly List<MaterialSelectionItem> _snapshots = [];
    private string _search = "";
    private MaterialFilter _filter;
    private MaterialFilter _category;
    private MaterialFilter _source;
    private readonly MaterialFilter _allSources = new(MaterialFilterKind.All, Strings.AllSources);
    private string? _error;
    private MaterialEditorViewModel? _editor;
    private bool _actionBusy;

    public MaterialSelectionViewModel(ProjectSetupViewModel setup) : this(setup, setup.Libraries) { }
    internal MaterialSelectionViewModel(MainWindowViewModel owner) : this(null, owner) { }

    private MaterialSelectionViewModel(ProjectSetupViewModel? setup, MainWindowViewModel? owner) : base(setup, owner)
    {
        _target = setup?.Cards[setup.SelectedSegmentIndex].Id;
        var context = setup?.Definitions ?? ProjectDefinitions.From(owner);
        HasContext = context is not null;
        if (context is not null)
        {
            foreach (var snapshot in context.MaterialSnapshots())
            {
                var item = new MaterialSelectionItem(snapshot.Value, MaterialSelectionKind.Project, () => Presentation)
                    { Usage = context.Usage(snapshot.Segments), IsCurrent = _target is { } id && snapshot.Segments.Contains(id) };
                if (item.IsCurrent)
                    _currentEntry = item;
                _snapshots.Add(item);
            }
        }
        _builtIns = (Libraries?.BuiltInMaterials?.All ?? []).Select(m => new MaterialSelectionItem(m, MaterialSelectionKind.BuiltIn, () => Presentation)).ToArray();
        FileNotice = Libraries is { } workspace ? new(workspace, sections: false) : null;
        Filters = new[] { new MaterialFilter(MaterialFilterKind.All, Strings.AllMaterialCategories) }
            .Concat(Categories().Select(c => new MaterialFilter(MaterialFilterKind.Category, c.Label, c.Value)))
            .Append(new(MaterialFilterKind.Project, Strings.PickerProject))
            .Append(new(MaterialFilterKind.BuiltIn, Strings.BuiltInMaterials))
            .Append(new(MaterialFilterKind.User, Strings.MyMaterials)).ToArray();
        _category = _filter = Filters[0];
        _source = _allSources;
        BackCommand = new(setup is null ? owner!.CloseLibrary : setup.ShowOverview, () => CanBrowse);
        CreateLocalCommand = new(() => BeginEdit(null, SetupEditorMode.ProjectDraft, useOnAccept: true), () => !IsManagement && CanBrowse);
        NewCommand = new(() => BeginEdit(null, SetupEditorMode.UserLibraryCreate), () => CanBrowse && CanSaveLibrary);
        UseSelectedCommand = new(UseSelected, () => CanUseSelected);
        EditSelectedCommand = new(EditSelected, () => CanEditSelected);
        SaveSelectedCommand = new(SaveSelectedAsync, () => CanSaveSelected);
        DuplicateCommand = new(() => BeginEdit(SelectedEntry!.Material, SetupEditorMode.UserLibraryCreate),
            () => CanBrowse && CanSaveLibrary && SelectedEntry?.IsUser == true);
        DeleteSelectedCommand = new(DeleteSelectedAsync, () => CanDeleteSelected);
        ShowUserCommand = new(() => SelectedFilter = UserFilter, () => CanBrowse);
        ShowBuiltInCommand = new(() => SelectedFilter = BuiltInFilter, () => CanBrowse);
        ShowProjectCommand = new(() => SelectedFilter = ProjectFilter, () => CanBrowse);
        RebuildEntries();
        SelectedEntry = _currentEntry;
        Refresh();
    }
    public IReadOnlyList<MaterialFilter> Filters { get; }
    public IReadOnlyList<MaterialFilter> CategoryFilters => Filters.Where(f => f.Kind is MaterialFilterKind.All or MaterialFilterKind.Category).ToArray();
    public IReadOnlyList<MaterialFilter> SourceFilters => HasContext ? [_allSources, ProjectFilter, UserFilter, BuiltInFilter] : [_allSources, UserFilter, BuiltInFilter];
    public MaterialFilter UserFilter => Filters.Single(f => f.Kind == MaterialFilterKind.User);
    public MaterialFilter BuiltInFilter => Filters.Single(f => f.Kind == MaterialFilterKind.BuiltIn);
    public MaterialFilter ProjectFilter => Filters.Single(f => f.Kind == MaterialFilterKind.Project);
    public bool IsUserFilter => SelectedFilter.Kind == MaterialFilterKind.User;
    public bool IsBuiltInFilter => SelectedFilter.Kind == MaterialFilterKind.BuiltIn;
    public bool IsProjectFilter => SelectedFilter.Kind == MaterialFilterKind.Project;
    public MaterialEditorViewModel? Editor => _editor;
    public bool IsEditing => Editor is not null;
    public bool IsActionBusy => _actionBusy;
    public bool CanBrowse => !IsBusy && !IsEditing && !_actionBusy;
    private bool CanSaveLibrary => Libraries?.CanSaveMaterials == true;
    internal bool HasPendingCopy => Project is { } setup && _currentEntry is { } copy &&
        (setup.SelectedMaterial is not { } current || !ProjectState.MaterialContentEquals(current, copy.Material));
    public bool IsManagement => Project is null;
    public bool HasContext { get; }
    public string CreateHint => IsManagement ? Strings.NewLibraryMaterial : Strings.ScopeFor(TargetTitle);
    public string UseLabel => Strings.UseFor(TargetTitle);
    public string? TargetTitle => Project?.Cards[Project.SelectedSegmentIndex].Title;
    public string AdjustLabel => TargetTitle == Strings.SingleBeam ? Strings.MaterialCustomize : string.Format(CultureInfo.CurrentUICulture, Strings.AdjustForTarget, TargetTitle);
    public bool ShowMenu => !IsManagement && (ShowEdit || ShowSave);
    public bool HasActions => IsManagement && (ShowEdit || ShowSave);
    public bool ShowEdit => SelectedEntry is { IsProject: false };
    public string BackLabel => IsManagement ? Strings.Back : Strings.Cancel;
    public string Title => IsManagement ? Strings.MaterialLibrary : Strings.MaterialSelection;
    public IReadOnlyList<MaterialSelectionItem> AllEntries => _entries;
    public IReadOnlyList<MaterialSelectionItem> BuiltInEntries => _builtIns;
    public IReadOnlyList<MaterialSelectionItem> UserEntries => _users;
    public MaterialSelectionItem? CurrentEntry => _currentEntry;
    public IReadOnlyList<MaterialSelectionItem> FilteredEntries => _filtered;
    public bool IsEmpty => _filtered.Count == 0;
    /// <summary>The list as shown: group headers and the materials of the expanded groups.</summary>
    public ObservableCollection<IMaterialListRow> Rows { get; } = [];
    public IEnumerable<MaterialSelectionItem> VisibleEntries => Rows.OfType<MaterialSelectionItem>();
    /// <summary>The list control's selection. A header is never accepted as a selection.</summary>
    public object? SelectedRow
    {
        get => SelectedEntry;
        set
        {
            if (value is MaterialGroupRow) Notify();
            else SelectedEntry = value as MaterialSelectionItem;
        }
    }
    private bool IsSearching => SearchText.Trim().Length > 0;
    public string SearchText { get => _search; set { if (CanBrowse && Set(ref _search, value)) RebuildVisible(); } }
    public MaterialFilter SelectedFilter
    {
        get => _filter;
        set
        {
            if (!CanBrowse || value is null || !Filters.Contains(value)) return;
            bool category = CategoryFilters.Contains(value);
            ApplyFilters(category ? value : Filters[0], category ? _allSources : value);
        }
    }
    public MaterialFilter CategoryFilter
    {
        get => _category;
        set { if (CanBrowse && value is not null && CategoryFilters.Contains(value)) ApplyFilters(value, _source); }
    }
    public MaterialFilter SourceFilter
    {
        get => _source;
        set { if (CanBrowse && value is not null && SourceFilters.Contains(value)) ApplyFilters(_category, value); }
    }
    private void ApplyFilters(MaterialFilter category, MaterialFilter source)
    {
        if (_category == category && _source == source) return;
        _category = category;
        _source = source;
        _filter = source.Kind == MaterialFilterKind.All ? category : source;
        Notify(nameof(CategoryFilter)); Notify(nameof(SourceFilter)); Notify(nameof(SelectedFilter));
        RebuildVisible();
    }
    public MaterialSelectionItem? SelectedEntry
    {
        get => _selected;
        set
        {
            if (value is not null && !Rows.Contains(value) || !Set(ref _selected, value)) return;
            _proposed = null;
            Notify(nameof(SelectedRow));
            NotifySelection();
        }
    }
    public bool HasSelection => SelectedEntry is not null;
    // The neighbor the page selected by itself after a deletion, until the selection changes.
    private MaterialSelectionItem? _proposed;
    /// <summary>The name of the selected library material, if the user chose it and not the page.</summary>
    internal string? ChosenName => _selected is { IsUser: true } selected && selected != _proposed ? selected.Name : null;
    public bool CanUseSelected => Project is { } setup && CanBrowse && HasSelection &&
        setup.Cards[setup.SelectedSegmentIndex].Id == _target;
    public bool CanEditSelected => CanBrowse && SelectedEntry is { } selected && (selected.IsProject ? !IsManagement : CanSaveLibrary);
    public bool CanDeleteSelected => CanBrowse && SelectedEntry?.IsUser == true && CanSaveLibrary;
    public bool ShowDelete => SelectedEntry?.IsUser == true;
    public bool ShowSave => SelectedEntry?.IsProject == true && !_builtIns.Concat(_users).Any(e => MaterialSnapshotComparison.Equals(e.Material, SelectedEntry.Material));
    public bool CanSaveSelected => CanBrowse && ShowSave && CanSaveLibrary;
    public string EditLabel => SelectedEntry?.IsBuiltIn == true ? Strings.CopyMaterial :
        SelectedEntry?.IsProject == true ? AdjustLabel : Strings.EditEntry;
    public string? BuiltInError => Libraries?.BuiltInError;
    public bool HasBuiltInError => BuiltInError is not null;
    /// <summary>Shown in the detail pane only where no file band explains the failure (a page without its own library file).</summary>
    public string? LibraryError => FileNotice is { HasFile: true } ? null : Libraries?.MaterialLibraryError;

    /// <summary>The state of the user library file and the ways out of it (band and menu); null without the workspace.</summary>
    public LibraryFileNoticeViewModel? FileNotice { get; private set; }
    public bool HasLibraryError => LibraryError is not null;
    public string? Error => _error;
    public bool HasError => Error is not null;
    public ActionCommand BackCommand { get; }
    public ActionCommand CreateLocalCommand { get; }
    public ActionCommand CreateCommand => IsManagement ? NewCommand : CreateLocalCommand;
    public ActionCommand NewCommand { get; }
    public ActionCommand UseSelectedCommand { get; }
    public ActionCommand EditSelectedCommand { get; }
    public AsyncActionCommand SaveSelectedCommand { get; }
    public ActionCommand DuplicateCommand { get; }
    public AsyncActionCommand DeleteSelectedCommand { get; }
    public ActionCommand ShowUserCommand { get; }
    public ActionCommand ShowBuiltInCommand { get; }
    public ActionCommand ShowProjectCommand { get; }

    public void UseSelected()
    {
        if (!CanUseSelected || SelectedEntry is not { } selected) return;
        if (Project!.ValidateProjectMaterial(selected.Material) is { } error)
        {
            _error = error;
            Notify(nameof(Error)); Notify(nameof(HasError));
            return;
        }
        _error = null;
        if (selected.Material.StrengthType is null)
        {
            BeginEdit(selected.Material, SetupEditorMode.ProjectDraft, useOnAccept: true);
            return;
        }
        Project!.SelectedMaterial = selected.Material;
        Project!.ShowOverview();
    }
    private void EditSelected()
    {
        if (!CanEditSelected || SelectedEntry is not { } selected) return;
        BeginEdit(selected.Material, selected.IsProject && !IsManagement ? SetupEditorMode.ProjectDraft
            : selected.IsUser ? SetupEditorMode.UserLibraryEdit : SetupEditorMode.UserLibraryCreate);
    }
    internal void EditProjectCopy(Material? material) => BeginEdit(material, SetupEditorMode.ProjectDraft, fromCard: true);

    private void BeginEdit(Material? material, SetupEditorMode mode, bool keepProjectSelection = false, bool fromCard = false, bool useOnAccept = false)
    {
        if (!CanBrowse) return;
        // The editor keeps the entry it started from; the save is checked against it, not against whatever the library holds later.
        var originalEntry = mode == SetupEditorMode.UserLibraryEdit ? material : null;
        var editor = new MaterialEditorViewModel(Project, material, mode,
            result => mode == SetupEditorMode.ProjectDraft ? Task.FromResult(Project!.ValidateProjectMaterial(result))
                : Libraries!.SaveMaterialAsync(result, originalEntry),
            showNameConflict: mode == SetupEditorMode.UserLibraryCreate && material is not null, owner: Libraries);
        _editor = editor;
        editor.CloseRequested += Finish;
        NotifyMode();
        _ = ShowEditorAsync(editor);
        void Finish(bool accepted)
        {
            editor.CloseRequested -= Finish;
            _editor = null;
            if (accepted && editor.Draft is { } result)
            {
                if (mode == SetupEditorMode.ProjectDraft)
                {
                    _currentEntry = _snapshots.FirstOrDefault(e => ProjectState.MaterialContentEquals(e.Material, result))
                        ?? new(result, MaterialSelectionKind.Project, () => Presentation) { IsAdjusted = true };
                    SelectVisible(_currentEntry);
                    Notify(nameof(CurrentEntry));
                }
                else
                {
                    Refresh();
                    if (!keepProjectSelection)
                    {
                        if (mode == SetupEditorMode.UserLibraryCreate) SelectedFilter = UserFilter;
                        SelectReplacement(result.Name);
                    }
                }
            }
            NotifyMode();
            bool use = useOnAccept && accepted && Project is { } setup && setup.Cards[setup.SelectedSegmentIndex].Id == _target;
            if ((fromCard || use) && accepted && editor.Draft is { } copy) Project!.SelectedMaterial = copy;
            // A form opened from a card never left the overview, so there is nothing to return from.
            if (use) Project!.ShowOverview();
        }
    }
    private async Task ShowEditorAsync(MaterialEditorViewModel editor)
    {
        if (Libraries is { } main) await main.ShowMaterialEditorAsync(editor);
    }
    internal void EndEdit() => Editor?.CancelCommand.Execute(null);
    private void NotifyMode()
    {
        foreach (var name in new[] { nameof(Editor), nameof(IsEditing), nameof(CanBrowse), nameof(IsActionBusy) }) Notify(name);
        Refresh();
        Project?.MaterialFormChanged();
        Libraries?.RefreshWorkspaceState();
    }
    public async Task<bool> SaveSelectedAsync()
    {
        if (!CanSaveSelected || SelectedEntry is not { } selected) return false;
        if (selected.Material.StrengthType is null)
        {
            // Resolve the local snapshot first; saving still requires a separate explicit action.
            BeginEdit(selected.Material, IsManagement ? SetupEditorMode.UserLibraryCreate : SetupEditorMode.ProjectDraft);
            return false;
        }
        var material = selected.Material;
        var librarySnapshot = new Material(material.Name.Trim(), material.YoungsModulus, material.YieldStrength, material.StrengthType.Value,
            material.Density, material.PoissonRatio, material.Category, material.MaterialNumber, material.OtherStandards,
            MaterialNoteDisplay.Resolve(material.Note, CultureInfo.CurrentUICulture) is { } note ? new MaterialNote(note) : null);
        bool rename = false;
        _error = null;
        _actionBusy = true; NotifyMode();
        try
        {
            var main = Libraries!;
            var existing = main.UserMaterials.Find(selected.Name.Trim());
            if (existing is not null)
            {
                var choice = await main.ResolveMaterialNameConflictAsync(existing);
                if (choice == MaterialNameConflictDecision.Cancel) return false;
                if (choice == MaterialNameConflictDecision.Rename) rename = true;
                else
                {
                    if (!await main.ConfirmMaterialReplaceAsync(existing)) return false;
                    _error = await main.SaveMaterialAsync(librarySnapshot, existing);
                }
            }
            else _error = await main.SaveMaterialAsync(librarySnapshot);
            return !rename && _error is null;
        }
        finally
        {
            _actionBusy = false; NotifyMode();
            if (rename) BeginEdit(selected.Material, SetupEditorMode.UserLibraryCreate, keepProjectSelection: true);
        }
    }
    public async Task<bool> DeleteSelectedAsync()
    {
        if (!CanDeleteSelected || SelectedEntry is not { } selected) return false;
        int index = VisibleEntries.ToList().IndexOf(selected);
        _error = await Libraries!.DeleteMaterialAsync(selected.Material);
        Refresh();
        if (_error is null && !_filtered.Contains(selected))
        {
            var visible = VisibleEntries.ToList();
            SelectedEntry = visible.FirstOrDefault(e => e.IsProject) ?? visible.ElementAtOrDefault(Math.Min(index, visible.Count - 1));
            _proposed = SelectedEntry;
        }
        Notify(nameof(Error)); Notify(nameof(HasError));
        return _error is null;
    }
    internal void SelectReplacement(string name)
    {
        Refresh();
        var replacement = _users.SingleOrDefault(e => e.Name == name);
        if (replacement is null) return;
        SelectVisible(replacement);
    }
    private void SelectVisible(MaterialSelectionItem replacement)
    {
        if (!MatchesFilter(replacement)) SelectedFilter = Filters[0];
        if (!MatchesSearch(replacement)) SearchText = "";
        if (!replacement.IsProject) _collapsed.Remove(replacement.Material.Category);
        RebuildVisible(replacement);
    }
    private void RebuildEntries()
    {
        var previous = SelectedEntry;
        _shownLibrary = Libraries?.UserMaterials;
        _users = (_shownLibrary?.All ?? []).Select(m => new MaterialSelectionItem(m, MaterialSelectionKind.User, () => Presentation)).ToArray();
        var preferred = previous?.IsProject == true ? previous : _builtIns.Concat(_users).FirstOrDefault(e => e.Kind == previous?.Kind && e.Material == previous.Material);
        RebuildVisible(preferred);
        Notify(nameof(UserEntries));
    }
    private void RebuildVisible(MaterialSelectionItem? preferred = null)
    {
        IEnumerable<MaterialSelectionItem> project = _snapshots;
        if (_currentEntry is { } current)
            project = new[] { current }.Concat(_snapshots.Where(s => !ProjectState.MaterialContentEquals(s.Material, current.Material)));
        var entries = project.Concat(_users).Concat(_builtIns).ToArray();
        if (!_entries.SequenceEqual(entries)) { _entries = entries; Notify(nameof(AllEntries)); }
        var filtered = _entries.Where(e => MatchesFilter(e) && MatchesSearch(e)).ToArray();
        // Read before the rows change: the list control clears its selection when the selected row leaves.
        var selection = preferred ?? SelectedEntry;
        if (!_filtered.SequenceEqual(filtered)) { _filtered = filtered; Notify(nameof(FilteredEntries)); }
        ShowRows(BuildRows());
        // The one place that keeps a hidden material from staying selected, and so from being acted on.
        SelectedEntry = selection is not null && Rows.Contains(selection) ? selection : null;
        Notify(nameof(SelectedRow));
        Notify(nameof(IsEmpty)); Notify(nameof(IsUserFilter)); Notify(nameof(IsBuiltInFilter)); Notify(nameof(IsProjectFilter));
    }
    private List<IMaterialListRow> BuildRows()
    {
        var rows = new List<IMaterialListRow>();
        var project = _filtered.Where(e => e.IsProject).ToArray();
        if (project.Length > 0)
        {
            rows.Add(Group(ProjectGroup, Strings.PickerProject, null, true, project.Length));
            rows.AddRange(project);
        }
        foreach (var category in Categories())
        {
            // _filtered already lists the user's materials before the built-in ones.
            var members = _filtered.Where(e => !e.IsProject && e.Material.Category == category.Value).ToArray();
            if (members.Length == 0) continue;
            // A search opens every group with a match and leaves the stored state alone.
            bool expanded = IsSearching || !_collapsed.Contains(category.Value);
            rows.Add(Group(category.Value, category.Label, category.Value, expanded, members.Length));
            if (expanded) rows.AddRange(members);
        }
        return rows;
    }
    private MaterialGroupRow Group(object key, string title, MaterialCategory? category, bool expanded, int count)
    {
        if (!_groups.TryGetValue(key, out var group)) _groups[key] = group = new(title, category, ToggleGroup);
        group.Update(expanded, count);
        return group;
    }
    private void ToggleGroup(MaterialGroupRow group)
    {
        if (!CanBrowse || IsSearching || group.Category is not { } category) return;
        if (!_collapsed.Remove(category)) _collapsed.Add(category);
        RebuildVisible();
    }
    /// <summary>Changes the rows in place, so the focused header and the selected row keep their containers.</summary>
    private void ShowRows(List<IMaterialListRow> target)
    {
        var keep = new HashSet<IMaterialListRow>(target);
        for (int i = Rows.Count - 1; i >= 0; i--)
            if (!keep.Contains(Rows[i])) Rows.RemoveAt(i);
        for (int i = 0; i < target.Count; i++)
        {
            if (i < Rows.Count && ReferenceEquals(Rows[i], target[i])) continue;
            int current = Rows.IndexOf(target[i]);
            if (current < 0) Rows.Insert(i, target[i]);
            else Rows.Move(current, i);
        }
    }
    private bool MatchesFilter(MaterialSelectionItem entry) => (_category.Category is null || _category.Category == entry.Material.Category) && _source.Kind switch
    {
        MaterialFilterKind.All => true,
        MaterialFilterKind.Project => entry.IsProject,
        MaterialFilterKind.BuiltIn => entry.IsBuiltIn,
        MaterialFilterKind.User => entry.IsUser,
        _ => false
    };
    private bool MatchesSearch(MaterialSelectionItem entry) => Contains(entry.Name) || Contains(entry.MaterialNumber) || entry.Material.OtherStandards.Any(Contains);
    private bool Contains(string? text) => text?.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase) == true;
    private void NotifySelection()
    {
        foreach (var name in new[] { nameof(HasActions), nameof(ShowMenu), nameof(ShowEdit), nameof(HasSelection), nameof(CanUseSelected), nameof(CanEditSelected), nameof(CanDeleteSelected), nameof(ShowDelete), nameof(ShowSave), nameof(CanSaveSelected), nameof(EditLabel) }) Notify(name);
        UseSelectedCommand.Refresh(); DuplicateCommand.Refresh(); EditSelectedCommand.Refresh(); SaveSelectedCommand.Refresh(); DeleteSelectedCommand.Refresh();
    }
    public override void Refresh()
    {
        base.Refresh();
        Editor?.Refresh();
        FileNotice?.Refresh();
        Notify(nameof(YoungsModulusHeader)); Notify(nameof(StrengthHeader));
        foreach (var entry in _entries) entry.Refresh();
        if (!ReferenceEquals(_shownLibrary, Libraries?.UserMaterials)) RebuildEntries();
        foreach (var name in new[] { nameof(BuiltInError), nameof(HasBuiltInError), nameof(LibraryError), nameof(HasLibraryError), nameof(CanBrowse), nameof(Error), nameof(HasError) }) Notify(name);
        BackCommand.Refresh(); CreateLocalCommand.Refresh(); NewCommand.Refresh(); ShowUserCommand.Refresh(); ShowBuiltInCommand.Refresh(); ShowProjectCommand.Refresh(); NotifySelection();
    }
    internal static IReadOnlyList<SetupChoice<MaterialCategory>> Categories() =>
    [
        new(MaterialCategory.StructuralSteel, Strings.CategoryStructuralSteel),
        new(MaterialCategory.StainlessSteel, Strings.CategoryStainlessSteel),
        new(MaterialCategory.AlloySteel, Strings.CategoryAlloySteel),
        new(MaterialCategory.Aluminium, Strings.CategoryAluminium),
        new(MaterialCategory.Other, Strings.CategoryOther)
    ];
}
