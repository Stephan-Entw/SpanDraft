using SpanDraft.Core.Sections;
using System.ComponentModel;
using Avalonia.Controls;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>The editing session shown inside the library: draft row, detail pane of the draft and the group choice of the mask.</summary>
public sealed partial class SectionLibraryViewModel
{
    /// <summary>What the draft rows show, to publish them only when that changes.</summary>
    private SectionListRow? _draftPresentation;
    /// <summary>The block the draft row stays in until the session ends, as the header to add if it is not listed.</summary>
    private SectionListRow? _draftBlock;
    /// <summary>The row of the edited entry in that block, shown if search, filter or an external change no longer list it.</summary>
    private SectionListRow? _anchor;
    /// <summary>The selected representation before the session, restored when it ends without a save.</summary>
    private (string Key, string Block)? _origin;
    private double _listWidth = double.PositiveInfinity;

    /// <summary>Every mutation of the library (and a second editing session) waits until the open session ended.</summary>
    private bool _announcedWriting;
    private bool Locked => Editor is not null || _owner.IsBusy;
    public bool CanMutate => !Locked;
    /// <summary>The "Neuer Querschnitt" menu: also off while the library file could not be loaded (Z3).</summary>
    public bool CanStartNew => !Locked && _owner.CanSaveSections;

    /// <summary>Measured width of the list area; while editing and below 720 only name and favorite are shown (E1).</summary>
    public double ListWidth
    {
        get => _listWidth;
        set { if (Set(ref _listWidth, value)) Notify(nameof(ShowValueColumns)); }
    }
    public bool ShowValueColumns => !IsEditing || _listWidth >= 720;

    /// <summary>The open session edits the definition of one segment: it is applied to the project, not saved as an entry.</summary>
    public bool IsProjectEdit => Editor is { IsManagement: false };
    public bool IsLibraryDraft => Editor is { IsManagement: true };
    public bool ShowUse => IsSelection && !IsProjectEdit;

    /// <summary>The page of a project definition: the library to start from on the left, the editor beside it.</summary>
    internal static SectionLibraryViewModel ForProject(MainWindowViewModel owner, ProjectSetupViewModel setup,
        SectionDefinitionViewModel editor, bool isNew)
    {
        var page = new SectionLibraryViewModel(owner, setup);
        if (isNew) page.ClearSelection();
        page.AttachEditor(editor, new SectionEditSession(null, false, null));
        return page;
    }

    /// <summary>The forms offered by "Neuer Querschnitt": the parametric shapes and the custom section.</summary>
    public IReadOnlyList<SectionDefinitionForm> NewMenuForms => SectionDefinitionViewModel.AvailableForms();
    public string CustomFormLabel => Strings.ShapeManual;
    public bool HasNewMenu => true;
    /// <summary>While editing, the disabled menu button shrinks to its icon and chevron (E1) so that the toolbar fits the narrower list.</summary>
    public bool ShowNewLabel => !IsEditing;

    /// <summary>Starts a new entry in the chosen form; without one it starts as a rectangle.</summary>
    public void StartNew(SectionEditorType? form)
    {
        if (Editor is not null || !_owner.CanSaveSections || _owner.IsBusy) return;
        _ = ThenAsync(() => _owner.EditTemplate(null, form: form ?? SectionEditorType.Rectangle));
    }

    /// <summary>Starts a new entry with a section of a CAD drawing. Nothing changes if the import is cancelled.</summary>
    public async Task StartImportAsync()
    {
        if (!CanStartNew || await _owner.ImportSectionAsync() is not { } imported) return;
        _owner.EditTemplate(null, imported: imported);
    }

    private void EditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SectionDefinitionViewModel.DisplayName) or nameof(SectionDefinitionViewModel.IsFavorite)
            or nameof(SectionDefinitionViewModel.Type) or nameof(SectionDefinitionViewModel.DraftSection))
            UpdateDraftRows();
        // The editor's write flag belongs to the workspace state: without this the page stays disabled after a failed save.
        if (e.PropertyName is nameof(SectionDefinitionViewModel.IsBusy) && Editor is { } writing && writing.IsWriting != _announcedWriting)
        { _announcedWriting = writing.IsWriting; _owner.NotifyWorkspaceState(); }
        if (e.PropertyName is nameof(SectionDefinitionViewModel.Preview) or nameof(SectionDefinitionViewModel.DraftSection)
            or nameof(SectionDefinitionViewModel.IsEditingName) or nameof(SectionDefinitionViewModel.HasCustomName)
            or nameof(SectionDefinitionViewModel.TechnicalName)
            or nameof(SectionDefinitionViewModel.DisplayName) or nameof(SectionDefinitionViewModel.IsManual) or nameof(SectionDefinitionViewModel.HasDefinition)
            or nameof(SectionDefinitionViewModel.IsFavorite) or nameof(SectionDefinitionViewModel.GroupTarget) or nameof(SectionDefinitionViewModel.LibraryError)
            or nameof(SectionDefinitionViewModel.IsBusy) or nameof(SectionDefinitionViewModel.CanConfirm))
            NotifyDetail();
    }

    private string DraftKey => Session is { Original: { } original, IsDuplicate: false } ? $"library:{original.Name}" : "draft";

    /// <summary>Remembers, for this session, the selection it started from and the place of its draft row.</summary>
    private void CaptureAnchor(SectionDefinitionViewModel editor, SectionEditSession session)
    {
        _origin = _selectedRow is { } selected ? (selected.EntryKey, selected.BlockKey) : null;
        if (session.Original is not { } original || session.IsDuplicate)
        {
            _draftBlock = DraftBlock(editor);
            _selectedRow = null; _selectedKey = "draft";
            return;
        }
        string key = $"library:{original.Name}";
        var rows = _result.Rows;
        _anchor = _selectedRow?.EntryKey == key ? _selectedRow : null;
        if (_anchor is null)
        {
            // Without a selected representation the regular group row of the entry is the anchor.
            var library = _owner.UserSections;
            var block = GroupBlockKey(library, original);
            rows = SectionLibraryListBuilder.Build(library, [], new("", null, _column, _descending, new HashSet<string> { block }), _owner.ResultPresentation).Rows;
            _anchor = rows.FirstOrDefault(r => !r.IsHeader && r.EntryKey == key && r.BlockKey == block);
        }
        _draftBlock = rows.FirstOrDefault(r => r.IsHeader && r.BlockKey == _anchor?.BlockKey);
        _selectedRow = _anchor; _selectedKey = key;
    }

    /// <summary>The block a new or duplicated draft starts in: its own group, otherwise the shape group of its form.</summary>
    private static SectionListRow DraftBlock(SectionDefinitionViewModel editor)
    {
        if (editor.GroupTarget is SectionGroupTarget.Existing { Group: var group })
            return new() { GroupKind = SectionGroupKind.User, BlockKey = $"user:{group.Name}", Title = SectionGroupLabels.Own(group), UserGroup = group };
        var type = editor.Type ?? SectionEditorType.Rectangle;
        return new() { GroupKind = SectionGroupKind.Shape, BlockKey = $"shape:{type}", Title = ShapeLabel(type) };
    }

    private SectionListRow PresentDraft(SectionDefinitionViewModel editor, SectionEditSession session) => SectionLibraryListBuilder.WithValues(new()
    {
        HasDraftPresentation = true, DraftName = editor.DisplayName, DraftType = editor.Type ?? SectionEditorType.Rectangle,
        DraftFavorite = editor.IsFavorite, Marker = session.Original is null ? Strings.NewNotSaved : Strings.EditingInProgress
    }, editor.DraftSection, _owner.ResultPresentation);

    /// <summary>The row in its place and with its identity, showing the draft.</summary>
    private static SectionListRow Show(SectionListRow row, SectionListRow draft) => row with
    {
        HasDraftPresentation = true, DraftName = draft.DraftName, DraftType = draft.DraftType, DraftFavorite = draft.DraftFavorite,
        Marker = draft.Marker, Iy = draft.Iy, Wy = draft.Wy, Iz = draft.Iz, Wz = draft.Wz
    };

    /// <summary>Replaces only the rows of the draft: typing neither sorts nor rebuilds the list.</summary>
    private void UpdateDraftRows()
    {
        if (Editor is not { } editor || Session is not { } session || IsProjectEdit) return;
        var draft = PresentDraft(editor, session);
        if (draft == _draftPresentation) return;
        _draftPresentation = draft;
        var rows = _result.Rows.ToList();
        var selected = _selectedRow;
        for (int i = 0; i < rows.Count; i++)
        {
            if (!rows[i].HasDraftPresentation) continue;
            var row = Show(rows[i], draft);
            if (ReferenceEquals(rows[i], _selectedRow)) selected = row;
            rows[i] = row;
        }
        _refreshing = true;
        try
        {
            // The view puts its selection back while the rows are replaced: it must not ask for a row the list does not hold yet.
            _selectedRow = null;
            _result = _result with { Rows = rows };
            Notify(nameof(Rows));
            _selectedRow = selected;
            Notify(nameof(SelectedRow));
        }
        finally { _refreshing = false; }
    }

    /// <summary>
    /// The list with the open draft: its rows show the draft, and its block holds at least the draft row, whatever search
    /// and group filter say. Entry count and hits stay those of the stored library.
    /// </summary>
    private SectionListResult WithDraft(SectionListResult result)
    {
        if (Editor is not { } editor || Session is not { } session || IsProjectEdit || _draftBlock is not { } block) return result;
        var draft = _draftPresentation = PresentDraft(editor, session);
        var rows = result.Rows.ToList();
        SectionListRow? added = null;
        if (session.Original is { } original && !session.IsDuplicate)
        {
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].Choice is { IsProject: false } c && c.Entry.Name == original.Name) rows[i] = Show(rows[i], draft);
            if (_anchor is { } anchor && !rows.Any(r => !r.IsHeader && r.EntryKey == anchor.EntryKey && r.BlockKey == anchor.BlockKey))
                added = Show(anchor, draft) with { IsPinned = true };
        }
        else added = Show(new() { GroupKind = block.GroupKind, BlockKey = block.BlockKey, IsDraft = true, Expanded = true }, draft);
        int header = rows.FindIndex(r => r.IsHeader && r.BlockKey == block.BlockKey);
        if (header < 0)
        {
            int rank = BlockRank(block);
            header = rows.FindIndex(r => r.IsHeader && BlockRank(r) > rank);
            if (header < 0) header = rows.Count;
            rows.Insert(header, block with { Count = 0 });
        }
        rows[header] = rows[header] with { Count = rows[header].Count + (added is null ? 0 : 1), Expanded = true, Collapsible = false };
        if (added is not null)
        {
            var members = rows.Skip(header + 1).TakeWhile(r => !r.IsHeader).ToList();
            int index = members.Count;
            if (added.Choice is { } choice)
            {
                // The edited entry keeps its place among the stored entries; a new draft stays at the end of its block.
                var sorted = SectionLibraryListBuilder.Sort([.. members.Select(r => r.Choice!), choice],
                    new("", null, _column, _descending, _expanded), _owner.ResultPresentation).ToList();
                index = sorted.FindIndex(c => ReferenceEquals(c, choice));
            }
            rows.Insert(header + 1 + index, added);
        }
        return result with { Rows = rows };
    }

    /// <summary>The order of the group headers: project, favorites, own groups as stored, forms, custom sections last.</summary>
    private int BlockRank(SectionListRow header)
    {
        var groups = _owner.UserSections.Groups;
        int Index<T>(IEnumerable<T> items, Func<T, bool> match) => items.TakeWhile(item => !match(item)).Count();
        return header.GroupKind switch
        {
            SectionGroupKind.Project => 0,
            SectionGroupKind.Favorites => 1,
            SectionGroupKind.User => 2 + Index(groups, g => $"user:{g.Name}" == header.BlockKey),
            _ => 3 + groups.Count + Index(SectionForms.All,
                type => $"shape:{type}" == header.BlockKey)
        };
    }

    private void NotifyEditing()
    {
        foreach (var name in new[] { nameof(Editor), nameof(IsEditing), nameof(IsProjectEdit), nameof(IsLibraryDraft), nameof(ShowUse), nameof(CanMutate), nameof(CanStartNew), nameof(ListHintHasAction), nameof(IsEditingParametric), nameof(IsEditingManual), nameof(DetailWidth), nameof(ShowDetailBody) })
            Notify(name);
        NotifyDetail();
    }

    private void NotifyDetail()
    {
        foreach (var name in new[] { nameof(HasDetail), nameof(DetailTitle), nameof(DetailTitleFull), nameof(DetailGeometry), nameof(ShowDetailValues), nameof(ShowDrawing), nameof(DetailProperties), nameof(DetailShape),
            nameof(ShowDetailFavorite), nameof(DetailIsFavorite), nameof(ShowDetailStorage), nameof(EditorGroupText), nameof(EditorGroupType),
            nameof(EditorGroupIsShape), nameof(IsEditingParametric), nameof(IsEditingManual), nameof(ShowMask), nameof(DetailWidth), nameof(ShowDetailBody), nameof(EditCaption), nameof(CanSaveDraft), nameof(ShowManagementActions), nameof(ShowNewLabel), nameof(ShowOrigin), nameof(ShowLastValidCaption), nameof(ShowValueColumns),
            nameof(IsNameEditing), nameof(ShowFavoriteStar), nameof(ShowEditName), nameof(ShowResetName), nameof(DetailTechnicalName), nameof(ShowTechnicalName) })
            Notify(name);
    }

    public bool ShowOrigin => !IsEditing && Selected is { IsProject: true };
    public bool HasDetail => IsEditing || HasSelection;
    public string? DetailTitle => IsEditing ? SectionDisplay.NonBreaking(Editor!.DisplayName) : SelectedTitle;
    /// <summary>The complete name for the tooltip of the title, which shows two lines at most.</summary>
    public string? DetailTitleFull => IsEditing ? Editor!.DisplayName : Selected?.Entry.Name;
    // While editing, sketch, values and caption all come from the editor's one state of the current form.
    public SectionPreviewGeometry? DetailGeometry => IsEditing ? Editor?.Preview : Selected?.Profile;
    /// <summary>The value table has nothing to show before a first valid state: no empty heading.</summary>
    public bool ShowDetailValues => DetailProperties is not null;
    public bool ShowDrawing => IsEditing ? IsEditingParametric && DetailGeometry is not null : Selected?.HasGeometry == true;
    /// <summary>Sketch and values show the last valid state while the typed values are not valid: one quiet caption says so.</summary>
    public bool ShowLastValidCaption => IsEditing && IsEditingParametric && Editor!.ShowsLastValid;
    public Sections.SectionPropertiesView? DetailProperties => IsEditing
        ? Editor!.ShownSection is { } draft ? SectionPropertyPresenter.Present(SectionPropertyModel.Of(draft), _owner.ResultPresentation) : null
        : Properties;
    public string? DetailShape => IsEditing ? Editor!.Type is { } type ? ShapeLabel(type) : null : ShapeName;
    public bool ShowDetailFavorite => IsEditing ? IsLibraryDraft : CanFavorite;
    public bool DetailIsFavorite => IsEditing ? Editor!.IsFavorite : IsFavorite;
    /// <summary>The stored detail names the library group only for an own group; the automatic shape group is no information.</summary>
    public bool ShowDetailStorage => !IsEditing && ShowStorage && StorageName is not null;
    /// <summary>The name is being typed: the header shows the field instead of the title.</summary>
    public bool IsNameEditing => Editor is { IsEditingName: true };
    /// <summary>The pencil next to the title starts the name edit; it is offered where a session is open and no edit is active.</summary>
    public bool ShowEditName => Editor is { HasDefinition: true, IsEditingName: false };
    /// <summary>
    /// "Automatischen Namen verwenden" and the confirmation replace pencil and favorite while the name is typed. The generated
    /// designation of a contour tells no contours apart, so it is not offered as a name.
    /// </summary>
    public bool ShowResetName => Editor is { HasDefinition: true, IsEditingName: true, IsContour: false };
    public bool ShowFavoriteStar => ShowDetailFavorite && !IsNameEditing;
    /// <summary>The generated designation of the shown definition, for a section that is not named automatically.</summary>
    public string? DetailTechnicalName => IsEditing ? Editor!.TechnicalName
        : Selected is { } item ? SectionDisplay.Name(item.Entry.Section, _owner.ResultPresentation) : null;
    public bool ShowTechnicalName => DetailTechnicalName is { } technical
        && (IsEditing ? Editor!.HasCustomName && technical != Editor.DisplayName : Selected is { Entry.IsAutomaticName: false } chosen && technical != chosen.Entry.Name);
    public bool IsEditingParametric => Editor is { HasDefinition: true, IsManual: false };
    public bool IsEditingManual => Editor is { IsManual: true };
    /// <summary>The input mask: a new project definition shows it before a form is chosen, so that the form can be picked there.</summary>
    public bool ShowMask => Editor is { IsManual: false };
    /// <summary>Mask and detail pane form one card; the manual panel keeps the width of the detail pane.</summary>
    public GridLength DetailWidth => new(ShowMask ? 692 : 396);
    public bool ShowDetailBody => HasDetail && !IsEditingManual;
    public string EditCaption => IsProjectEdit ? Editor!.TargetTitle ?? "" : Session?.Original is not null && !Session.IsDuplicate ? Strings.EditSectionCaption : Strings.NewSectionShort;
    public bool CanSaveDraft => Editor?.ConfirmCommand.CanExecute(null) == true;

    // ---- group choice of the mask -----------------------------------------------------------------------------------

    public string EditorGroupText => Editor?.GroupTarget switch
    {
        SectionGroupTarget.Existing { Group: var group } => SectionGroupLabels.Own(group),
        SectionGroupTarget.New { Name: var name } => SectionGroupLabels.Own(name),
        _ => Strings.GroupAutomaticByShape
    };
    public bool EditorGroupIsShape => Editor?.GroupTarget is SectionGroupTarget.ByShape;
    public SectionEditorType EditorGroupType => Editor?.Type ?? SectionEditorType.Rectangle;
    public string EditorShapeGroupLabel => Editor?.Type is { } type ? ShapeLabel(type) : "";
    public bool EditorGroupIsUser(SectionLibraryGroup group) => Editor?.GroupTarget is SectionGroupTarget.Existing { Group: var current } && ReferenceEquals(current, group);

    public void ChooseEditorGroup(SectionGroupTarget target) { Editor?.SetGroupTarget(target); NotifyDetail(); }

    public async Task ChooseNewEditorGroupAsync()
    {
        if (Editor is not { } editor || _owner.IsBusy) return;
        var name = await _owner.PromptGroupNameAsync(Strings.NewGroupTitle, "");
        if (name is null || Editor != editor) return;
        if (GroupNameError(name) is { } error) { editor.ReportLibraryError(error); return; }
        ChooseEditorGroup(new SectionGroupTarget.New(name));
    }

    public void ToggleDetailFavorite()
    {
        if (Editor is { } editor) { editor.SetFavorite(!editor.IsFavorite); NotifyDetail(); }
    }
}
