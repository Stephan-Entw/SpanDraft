using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>One entry of the group filter ("Alle Gruppen" has a null key).</summary>
public sealed record SectionGroupFilter(string? Key, string Title);

public sealed partial class SectionLibraryViewModel : ObservableObject
{
    private readonly MainWindowViewModel _owner;
    private readonly ProjectSetupViewModel? _setup;
    private readonly Guid? _target;
    private readonly SectionChoice[] _snapshots;
    private readonly HashSet<string> _expanded = [];
    private SectionListRow? _selectedRow;
    private string? _selectedKey;
    private string _search = "";
    private string? _groupFilter;
    private SectionListColumn _column = SectionListColumn.Name;
    private bool _descending;
    private SectionListResult _result = new([], 0, 0, new HashSet<string>(), []);
    private string? _error;
    private bool _initialized;
    private (string Old, string New)? _pendingRename;

    internal SectionLibraryViewModel(MainWindowViewModel owner, ProjectSetupViewModel? setup = null)
    {
        _owner = owner;
        _setup = setup;
        _target = setup?.Cards[setup.SelectedSegmentIndex].Id;
        // Project snapshots ("Im Projekt") exist in the selection mode only.
        var definitions = setup is null ? null : ProjectDefinitions.From(owner);
        _snapshots = definitions?.SectionSnapshots().Select(snapshot =>
        {
            string label = snapshot.Name ?? SectionDisplay.Name(snapshot.Value, owner.ResultPresentation);
            return new SectionChoice(new(label, snapshot.Value), ProjectSetupViewModel.SectionTypeOf(snapshot.Value),
                Strings.PickerProject, definitions.Usage(snapshot.Segments)) { Snapshot = snapshot, IsCurrent = _target is { } target && snapshot.Segments.Contains(target) };
        }).ToArray() ?? [];
        BackCommand = new(() => { if (IsProjectEdit) Editor!.CancelCommand.Execute(null); else _ = owner.CloseLibraryAsync(); }, () => !owner.IsBusy);
        CreateCommand = new(() => { if (_setup is null) StartNew(null); else { owner.CloseLibrary(); _setup.ConfigureNewSection(() => owner.ResumeLibrary(this)); } }, () => Editor is null && !owner.IsWorkspaceBusy && (HasTarget || !IsSelection && owner.CanSaveSections));
        NewCommand = new(() => StartNew(null), () => Editor is null && !owner.IsBusy && owner.CanSaveSections);
        EditCommand = new(() => _ = ThenAsync(() => owner.EditTemplate(Selected!.Entry)), CanChange);
        DeleteCommand = new(DeleteAsync, CanChange);
        CopyCommand = new(() => _ = ThenAsync(() => owner.EditTemplate(Selected!.Entry, copy: true)),
            () => Editor is null && !owner.IsBusy && owner.CanSaveSections && Selected is not null);
        UseCommand = new(Use, () => Editor is null && !owner.IsWorkspaceBusy && Selected is not null && HasTarget &&
            Rejection is null);
        if (_target is { } id) _selectedKey = _snapshots.FirstOrDefault(e => e.Snapshot!.Segments.Contains(id)) is { } current ? KeyOf(current) : null;
        Refresh();
    }

    // ---- Editing session -------------------------------------------------------------------------------------------------

    /// <summary>The open editing session (a new, duplicated or changed entry); null while only browsing.</summary>
    internal SectionDefinitionViewModel? Editor { get; private set; }
    internal SectionEditSession? Session { get; private set; }

    internal void AttachEditor(SectionDefinitionViewModel editor, SectionEditSession session)
    {
        Editor = editor; Session = session;
        editor.PropertyChanged += EditorChanged;
        if (session.Original is null && editor.IsManagement) { _draftBlock = DraftBlock(editor); _selectedKey = "draft"; _expanded.Add(_draftBlock.BlockKey); }
        Refresh();
        NotifyEditing();
        RefreshCommands();
    }

    /// <summary>Ends the session after the editor closed itself; the entry it saved stays selected and visible.</summary>
    internal void DetachEditor(string? savedName)
    {
        if (Editor is { } closing) { closing.PropertyChanged -= EditorChanged; closing.CancelErrorReveal(); }
        if (savedName is null && _selectedKey == "draft")
            _selectedKey = Session?.OriginSelection is { } origin ? $"library:{origin.Name}" : null;
        Editor = null; Session = null; _draftBlock = null; _draftPresentation = null;
        Refresh(savedName);
        NotifyEditing();
        RefreshCommands();
    }

    public bool IsEditing => Editor is not null;

    /// <summary>
    /// The one way out of an editing session (close, change of entry, "new", cancel in the header): true when no session is left.
    /// Unsaved changes are confirmed exactly once; nothing can be left while a save is running.
    /// </summary>
    public async Task<bool> TryLeaveEditAsync()
    {
        if (Editor is not { } editor) return true;
        if (editor.IsWriting) return false;
        if (editor.HasPendingChanges && !await _owner.ConfirmDiscardLibraryDraftAsync()) return false;
        if (Editor != editor || editor.IsWriting) return false;   // changed while the question was open
        editor.CancelCommand.Execute(null);
        return Editor is null;
    }

    /// <summary>Runs an action that starts something new once an open session was left.</summary>
    private async Task ThenAsync(Action action)
    {
        if (await TryLeaveEditAsync()) action();
    }

    private void RefreshCommands()
    {
        BackCommand.Refresh(); CreateCommand.Refresh(); NewCommand.Refresh(); EditCommand.Refresh(); DeleteCommand.Refresh(); CopyCommand.Refresh(); UseCommand.Refresh();
    }

    public bool IsSelection => _setup is not null;
    public string Title => IsSelection ? Strings.SectionSelection : Strings.SectionCatalog;
    public string BackLabel => IsSelection ? Strings.Cancel : Strings.Close;
    private bool HasTarget => _target is { } id && _setup!.Cards[_setup.SelectedSegmentIndex].Id == id;
    private string? Rejection => Selected is { } item ? _setup?.SectionRejection(item.Entry.Section) : null;
    public string? TargetTitle => _setup?.Cards[_setup.SelectedSegmentIndex].Title;
    public string UseLabel => Strings.UseFor(TargetTitle);
    public bool HasSelection => Selected is not null;
    /// <summary>Library entries keep their ⋯ menu in the selection mode (F2); project snapshots have none.</summary>
    public bool ShowDetailMenu => IsSelection && CanManageEntry;
    public bool CanManageEntry => Selected is { IsProject: false };
    public bool ShowManagementActions => !IsSelection && HasSelection && !IsEditing;
    public Presentation.ResultPresentationOptions Presentation => _owner.ResultPresentation;
    /// <summary>The detail table of the selected section, from the shared property model.</summary>
    /// <summary>196 as in F1; the angle section with two value blocks gets the shorter drawing of V2 so that everything fits without scrolling.</summary>

    public Sections.SectionPropertiesView? Properties => Selected is { } item
        ? SectionPropertyPresenter.Present(SectionPropertyModel.Of(item.Entry.Section), _owner.ResultPresentation) : null;
    public string? Geometry
    {
        get
        {
            if (Selected is not { } item) return null;
            var text = SectionDisplay.Name(item.Entry.Section, _owner.ResultPresentation);
            return text == item.Entry.Name ? null : text;
        }
    }
    public string CreateLabel => Strings.NewSectionShort;
    public ActionCommand CreateCommand { get; }
    public string CopyLabel => Selected?.IsProject == true ? Strings.SaveToLibrary : Strings.SegmentDuplicate;
    public ActionCommand CopyCommand { get; }
    public ActionCommand UseCommand { get; }

    private void Use()
    {
        if (!HasTarget || Selected is not { } item || _owner.CurrentViewModel != this) return;
        if (!item.IsProject && !ReferenceEquals(_owner.UserSections.Find(item.Entry.Name), item.Entry))
        {
            _error = Strings.PickerChanged;
            Refresh();
            return;
        }
        var name = item.IsProject ? item.Snapshot!.Name : item.Entry.Name;
        if (_setup!.PickSection(item.Entry.Section, name)) _owner.CloseLibrary();
    }

    public ActionCommand BackCommand { get; }
    public ActionCommand NewCommand { get; }
    public ActionCommand EditCommand { get; }
    public AsyncActionCommand DeleteCommand { get; }

    // ---- list state -------------------------------------------------------------------------------------------------

    /// <summary>The visible rows: group headers and entries, in display order.</summary>
    public IReadOnlyList<SectionListRow> Rows => _result.Rows;
    /// <summary>The distinct entries that pass search and group filter, whether their group is expanded or not.</summary>
    public IReadOnlyList<SectionChoice> Entries { get; private set; } = [];
    public IReadOnlyList<SectionGroupFilter> GroupFilters { get; private set; } = [new(null, Strings.AllGroups)];
    public SectionGroupFilter SelectedGroupFilter
    {
        get => GroupFilters.FirstOrDefault(f => f.Key == _groupFilter) ?? GroupFilters[0];
        set { if (value is not null && value.Key != _groupFilter) { _groupFilter = value.Key; Refresh(); } }
    }
    public string Search
    {
        get => _search;
        set { if (Set(ref _search, value ?? "")) Refresh(); }
    }
    public SectionListColumn SortColumn => _column;
    public bool SortDescending => _descending;

    /// <summary>Sorts by the column; the same column again reverses the direction. Group order never changes.</summary>
    public void SortBy(SectionListColumn column)
    {
        if (Editor is not null) return;
        if (column == _column) _descending = !_descending; else { _column = column; _descending = false; }
        Refresh();
        Notify(nameof(SortColumn)); Notify(nameof(SortDescending));
    }

    /// <summary>The own groups in stored order (targets of the move menu).</summary>
    public IReadOnlyList<SectionLibraryGroup> OwnGroups => _owner.UserSections.Groups;

    /// <summary>
    /// What dropping <paramref name="dragged"/> on <paramref name="target"/> (a group header or an entry of that group) does:
    /// assign an own group, or remove the assignment on the entry's own shape group. Null where the drop is not allowed.
    /// </summary>
    public SectionGroupTarget? DropTargetFor(SectionChoice dragged, SectionListRow target)
    {
        if (dragged.IsProject || Locked || !_owner.CanSaveSections) return null;
        switch (target.GroupKind)
        {
            case SectionGroupKind.User:
                var group = _owner.UserSections.FindGroup(target.BlockKey[5..]);
                return group is null || string.Equals(dragged.Entry.GroupName, group.Name, StringComparison.Ordinal) ? null : new SectionGroupTarget.Existing(group);
            case SectionGroupKind.Shape:
                return target.BlockKey == $"shape:{dragged.Type}" && dragged.Entry.GroupName is not null ? SectionGroupTarget.Shape : null;
            default:
                return null;
        }
    }

    /// <summary>The drop hint "In „X“ ablegen" for an allowed drop target.</summary>
    public static string DropHint(SectionListRow target) => string.Format(Strings.DropInto, target.Title);

    public bool IsExpanded(string blockKey) => _expanded.Contains(blockKey);

    public void ToggleBlock(string blockKey)
    {
        if (!_expanded.Remove(blockKey)) _expanded.Add(blockKey);
        Refresh();
    }

    /// <summary>The focused row (entry rows only). Which entry is selected is decided by its key, not by the row.</summary>
    public SectionListRow? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (value is { IsHeader: true }) return;
            // The list control clears its selection whenever the rows are replaced; that is not a choice of the user.
            if (value is null || _refreshing) return;
            if (ReferenceEquals(_selectedRow, value)) return;
            // In a project session a listed section is the starting point: its values are taken over into the editor.
            if (IsProjectEdit)
            {
                if (Editor!.IsBusy || value.Choice is not { } template) return;
                var (previousRow, previousKey) = (_selectedRow, _selectedKey);
                _selectedRow = value; _selectedKey = value.EntryKey;
                // A refused template is not shown as taken over: the list goes back to what it showed.
                if (!Editor.LoadTemplate(template.Entry.Section, template.IsProject ? template.Snapshot!.Name : template.Entry.Name))
                { _selectedRow = previousRow; _selectedKey = previousKey; }
                Notify(nameof(SelectedRow)); SelectionChanged();
                return;
            }
            if (Editor is not null && value.EntryKey == _selectedKey) { _selectedRow = value; return; }
            if (Editor is not null && !_switchingSelection)
            {
                // A change of entry leaves the session first; until then the selection stays where it is.
                _ = SwitchSelectionAsync(value);
                Notify(nameof(SelectedRow));
                return;
            }
            _selectedRow = value;
            _selectedKey = value is null ? null : value.EntryKey;
            Notify(nameof(SelectedRow)); SelectionChanged();
        }
    }

    private bool _switchingSelection;

    private async Task SwitchSelectionAsync(SectionListRow row)
    {
        if (!await TryLeaveEditAsync()) return;
        _switchingSelection = true;
        try { SelectedRow = Rows.FirstOrDefault(r => !r.IsHeader && r.EntryKey == row.EntryKey) ?? row; }
        finally { _switchingSelection = false; }
    }

    private void ClearSelection()
    {
        if (_selectedRow is null) return;
        _selectedRow = null; _selectedKey = null;
        Notify(nameof(SelectedRow)); SelectionChanged();
    }

    public SectionChoice? Selected
    {
        get => _selectedRow?.Choice;
        set
        {
            if (value is null) { ClearSelection(); return; }
            SectionListRow? Find() => Rows.FirstOrDefault(r => r.Choice is { } c && (c == value || KeyOf(c) == KeyOf(value)));
            if (Find() is null)
            {
                // The entry sits in a collapsed group: open it so that it can be shown and selected.
                _expanded.Add(value.IsProject ? "project" : _owner.UserSections.GroupOf(value.Entry) is { } group ? $"user:{group.Name}" : $"shape:{value.Type}");
                Refresh();
            }
            SelectedRow = Find();
        }
    }

    private static string KeyOf(SectionChoice choice) => choice.IsProject ? $"project:{choice.Snapshot!.Segments.First()}" : $"library:{choice.Entry.Name}";

    private void SelectionChanged()
    {
        EditCommand.Refresh(); DeleteCommand.Refresh(); CopyCommand.Refresh(); UseCommand.Refresh();
        Notify(nameof(Selected)); Notify(nameof(Properties)); Notify(nameof(Geometry)); Notify(nameof(HasSelection));
        Notify(nameof(CanManageEntry)); Notify(nameof(ShowDetailMenu)); Notify(nameof(ShowManagementActions)); Notify(nameof(Message)); Notify(nameof(UseLabel)); Notify(nameof(CopyLabel));
        Notify(nameof(SelectedTitle)); Notify(nameof(StorageText)); Notify(nameof(StorageName)); Notify(nameof(StorageSuffix)); Notify(nameof(ShapeName)); Notify(nameof(IsFavorite)); Notify(nameof(CanFavorite)); Notify(nameof(ShowStorage));
        NotifyDetail();
    }

    // ---- detail pane ------------------------------------------------------------------------------------------------

    /// <summary>Title with non-breaking spaces inside the radius suffix and between number and unit.</summary>
    public string? SelectedTitle => Selected is { } item ? SectionDisplay.NonBreaking(item.Entry.Name) : null;
    public string? ShapeName => Selected is { } item ? ShapeLabel(item.Type) : null;
    public bool CanFavorite => Selected is { IsProject: false };
    public bool ShowStorage => Selected is { IsProject: false };
    public bool IsFavorite => Selected is { IsProject: false } item && item.Entry.IsFavorite;
    /// <summary>"Gruppe": the user group, or the shape group with the "by shape" suffix.</summary>
    public string? StorageText => Selected is { IsProject: false } item
        ? item.Entry.GroupName ?? $"{ShapeLabel(item.Type)} · {Strings.ByShapeSuffix}" : null;
    public string? StorageName => Selected is { IsProject: false } item ? item.Entry.GroupName ?? ShapeLabel(item.Type) : null;
    public string? StorageSuffix => Selected is { IsProject: false, Entry.GroupName: null } ? " · " + Strings.ByShapeSuffix : null;

    private static string ShapeLabel(SectionEditorType type) => type == SectionEditorType.Manual ? Strings.ShapeManual
        : SectionDefinitionViewModel.AvailableForms().First(f => f.Value == type).Label;

    // ---- messages and status ------------------------------------------------------------------------------------------

    public string? Message => Rejection;

    /// <summary>
    /// The hint centred in the list when it has nothing to show (Z1-Z3): the library could not be loaded, it is empty, or the
    /// search / group filter has no hits.
    /// </summary>
    public string? ListHint => _owner.SectionLibraryError is not null ? Strings.SectionLibraryUnavailable
        : _result.Rows.Count > 0 || _snapshots.Length > 0 ? null
        : _owner.UserSections.All.Count == 0 ? Strings.EmptySectionLibrary : Strings.PickerEmpty;
    public bool ListHintIsError => _owner.SectionLibraryError is not null;
    /// <summary>Z1 repeats the toolbar's menu button below the hint.</summary>
    public bool ListHintHasAction => _owner.SectionLibraryError is null && _result.Rows.Count == 0 && _snapshots.Length == 0 && _owner.UserSections.All.Count == 0;
    /// <summary>Left of the status bar: only problems.</summary>
    public string? StatusError => _error ?? (_owner.SectionLibraryError is null ? null : Strings.SectionLibraryUnavailableShort);
    public string CountText => _search.Trim().Length > 0 || _groupFilter is not null
        ? string.Format(Strings.SectionLibraryFilteredCount, _result.VisibleEntries, _result.TotalEntries)
        : string.Format(Strings.SectionLibraryCount, _result.TotalEntries);
    public string StatusRightText => CountText + " · " + UnitProfileText;
    public string UnitProfileText => _owner.Editor?.UnitProfileText ?? UnitProfileTextOf(_owner.ResultPresentation);

    private static string UnitProfileTextOf(SpanDraft.Desktop.Presentation.ResultPresentationOptions options) => options.Profile.Kind switch
    {
        SpanDraft.Desktop.Presentation.UnitProfileKind.MechanicalEngineering => Strings.ProfileMechanical,
        SpanDraft.Desktop.Presentation.UnitProfileKind.StructuralEngineering => Strings.ProfileStructural,
        SpanDraft.Desktop.Presentation.UnitProfileKind.UnitedStates => Strings.ProfileUnitedStates,
        _ => Strings.ProfileCustom
    };

    public bool IsBusy => _owner.IsBusy;
    private bool CanChange() => Editor is null && !_owner.IsBusy && _owner.CanSaveSections && Selected is { IsProject: false };

    // ---- refresh ----------------------------------------------------------------------------------------------------

    private bool _refreshing;

    internal void Refresh(string? preferred = null)
    {
        _refreshing = true;
        try { RefreshCore(preferred); }
        finally { _refreshing = false; }
    }

    private void RefreshCore(string? preferred)
    {
        if (preferred is not null) { _selectedKey = $"library:{preferred}"; _error = null; }
        var library = _owner.UserSections;
        // A filter whose group no longer exists falls back to all groups; the same for favorites without any favorite.
        var keys = FilterKeys(library);
        // The service publishes the renamed library before the rename call returns; follow the group at that moment.
        if (_pendingRename is { } rename && !keys.Contains(rename.Old) && keys.Contains(rename.New)) { FollowGroup(rename.Old, rename.New); _pendingRename = null; }
        if (_groupFilter is not null && !keys.Contains(_groupFilter)) _groupFilter = null;
        if (!_initialized)
        {
            _initialized = true;
            _expanded.Add("favorites");
            if (_selectedKey is null && Rows.Count == 0) _selectedKey = FirstEntryKey(library);
            if (_selectedKey is { } initial && initial.StartsWith("library:", StringComparison.Ordinal) && library.Find(initial[8..]) is { } entry)
                _expanded.Add(library.GroupOf(entry) is { } group ? $"user:{group.Name}" : $"shape:{ProjectSetupViewModel.SectionTypeOf(entry.Section)}");
        }
        else if (preferred is not null && library.Find(preferred) is { } saved)
        {
            // A saved entry stays selected: reset only the filters that would hide it and open its group.
            if (_search.Trim().Length > 0 && !MatchesSearch(saved)) { _search = ""; Notify(nameof(Search)); }
            _expanded.Add(library.GroupOf(saved) is { } group ? $"user:{group.Name}" : $"shape:{ProjectSetupViewModel.SectionTypeOf(saved.Section)}");
            if (_groupFilter is { } active && active != "favorites" && active != (library.GroupOf(saved) is { } g ? $"user:{g.Name}" : $"shape:{ProjectSetupViewModel.SectionTypeOf(saved.Section)}")) _groupFilter = null;
        }
        _result = SectionLibraryListBuilder.Build(library, _snapshots, new(_search, _groupFilter, _column, _descending, _expanded), _owner.ResultPresentation);
        _result = WithDraft(_result);
        Entries = _result.Choices;
        GroupFilters = [new(null, Strings.AllGroups), .. keys.Select(key => new SectionGroupFilter(key, FilterTitle(key, library)))];
        // The selection survives only while its entry is still listed; nothing else is selected automatically.
        SectionListRow? row2 = null;
        if (_selectedKey is { } selected && (IsVisible(selected)))
            row2 = _result.Rows.FirstOrDefault(r => !r.IsHeader && r.EntryKey == selected && r.BlockKey == _selectedRow?.BlockKey)
                ?? _result.Rows.FirstOrDefault(r => !r.IsHeader && r.EntryKey == selected);
        else _selectedKey = null;
        _selectedRow = row2;
        Notify(nameof(ListHint)); Notify(nameof(ListHintIsError)); Notify(nameof(ListHintHasAction));
        Notify(nameof(Rows)); Notify(nameof(Entries)); Notify(nameof(GroupFilters)); Notify(nameof(SelectedGroupFilter)); Notify(nameof(SelectedRow));
        Notify(nameof(CountText)); Notify(nameof(StatusRightText)); Notify(nameof(StatusError)); Notify(nameof(UnitProfileText));
        SelectionChanged();
        Notify(nameof(Presentation));
        CreateCommand.Refresh(); BackCommand.Refresh(); NewCommand.Refresh();
    }

    private bool IsVisible(string key) => key.StartsWith("library:", StringComparison.Ordinal)
        ? _result.VisibleNames.Contains(key[8..]) : _result.Rows.Any(r => r.EntryKey == key);

    private bool MatchesSearch(SectionLibraryEntry entry) => $"{ShapeLabel(ProjectSetupViewModel.SectionTypeOf(entry.Section))} {entry.Name} {SectionDisplay.Name(entry.Section, _owner.ResultPresentation)} {entry.GroupName}"
        .Contains(_search.Trim(), StringComparison.CurrentCultureIgnoreCase);

    private string? FirstEntryKey(UserSectionLibrary library) => IsSelection && _snapshots.Length > 0 ? KeyOf(_snapshots[0])
        : library.All.OrderBy(e => e.Name, NaturalComparer.Instance).Select(e => $"library:{e.Name}").FirstOrDefault();

    private List<string> FilterKeys(UserSectionLibrary library)
    {
        var keys = new List<string>();
        if (library.All.Any(e => e.IsFavorite)) keys.Add("favorites");
        keys.AddRange(library.Groups.Select(g => $"user:{g.Name}"));
        foreach (var type in SectionDefinitionViewModel.AvailableForms().Select(f => f.Value).Append(SectionEditorType.Manual))
            if (library.All.Any(e => ProjectSetupViewModel.SectionTypeOf(e.Section) == type && library.GroupOf(e) is null)) keys.Add($"shape:{type}");
        return keys;
    }

    private static string FilterTitle(string key, UserSectionLibrary library) => key == "favorites" ? Strings.Favorites
        : key.StartsWith("user:", StringComparison.Ordinal) ? key[5..]
        : ShapeLabel(Enum.Parse<SectionEditorType>(key[6..]));

    // ---- mutations --------------------------------------------------------------------------------------------------

    private async Task<bool> RunAsync(Func<Task<string?>> mutation)
    {
        _error = await mutation();
        Refresh();
        return _error is null;
    }

    private async Task<bool> DeleteAsync()
    {
        if (!CanChange()) return false;
        var entry = Selected!.Entry;
        return await RunAsync(() => _owner.DeleteSectionAsync(entry));
    }

    public Task<bool> ToggleFavoriteAsync(SectionChoice choice) => choice.IsProject || Locked ? Task.FromResult(false)
        : RunAsync(async () =>
        {
            bool becomesFavorite = !choice.Entry.IsFavorite;
            var error = await _owner.SetSectionFavoriteAsync(choice.Entry, becomesFavorite);
            return error;
        });

    public Task<bool> MoveToGroupAsync(SectionChoice choice, SectionGroupTarget target) => choice.IsProject || Locked ? Task.FromResult(false)
        : RunAsync(() => _owner.AssignSectionGroupAsync(choice.Entry, target));

    /// <summary>Asks for a name and moves the entry into the new group.</summary>
    public async Task<bool> MoveToNewGroupAsync(SectionChoice choice)
    {
        if (choice.IsProject || Locked) return false;
        var name = await _owner.PromptGroupNameAsync(Strings.NewGroupTitle, "");
        if (name is null) return false;
        return await RunAsync(async () => GroupNameError(name) ?? await _owner.AssignSectionGroupAsync(choice.Entry, new SectionGroupTarget.New(name)));
    }

    public async Task<bool> RenameGroupAsync(SectionListRow header)
    {
        if (header.UserGroup is not { } group || Locked) return false;
        var name = await _owner.PromptGroupNameAsync(Strings.RenameGroup.TrimEnd(' ', '…'), group.Name);
        if (name is null || string.Equals(name, group.Name, StringComparison.Ordinal)) return false;
        string oldKey = header.BlockKey;
        _pendingRename = (oldKey, $"user:{name}");
        try
        {
            return await RunAsync(async () => GroupNameError(name, group) ?? await _owner.RenameSectionGroupAsync(group, name));
        }
        finally { _pendingRename = null; }
    }

    public Task<bool> MoveGroupAsync(SectionListRow header, SectionGroupMove move) => header.UserGroup is not { } group || Locked
        ? Task.FromResult(false) : RunAsync(() => _owner.MoveSectionGroupAsync(group, move, _owner.UserSections.Groups.ToArray()));

    public Task<bool> DeleteGroupAsync(SectionListRow header)
    {
        if (header.UserGroup is not { } group || Locked) return Task.FromResult(false);
        string key = header.BlockKey;
        return RunAsync(async () =>
        {
            var error = await _owner.DeleteSectionGroupAsync(group);
            if (error is null && !_owner.UserSections.Groups.Contains(group)) { _expanded.Remove(key); if (_groupFilter == key) _groupFilter = null; }
            return error;
        });
    }

    private void FollowGroup(string oldKey, string newKey)
    {
        if (_expanded.Remove(oldKey)) _expanded.Add(newKey);
        if (_groupFilter == oldKey) _groupFilter = newKey;
    }

    private string? GroupNameError(string name, SectionLibraryGroup? self = null)
    {
        if (name.Length == 0 || name != name.Trim() || SectionLibraryGroupNames.IsReserved(name)) return Strings.GroupNameExists;
        return _owner.UserSections.FindGroup(name) is { } other && !ReferenceEquals(other, self) ? Strings.GroupNameExists : null;
    }
}
