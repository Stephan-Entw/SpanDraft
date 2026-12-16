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
    private string _draftSignature = "";
    private ISectionDefinition? _lastValidSection;
    private SectionPreviewGeometry? _lastValidPreview;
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
        page.AttachEditor(editor, new SectionEditSession(null, false, null, null));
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

    private void EditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (Editor is { DraftSection: { } valid, Preview: { } preview } && (!ReferenceEquals(valid, _lastValidSection) || !ReferenceEquals(preview, _lastValidPreview)))
        { _lastValidSection = valid; _lastValidPreview = preview; }
        switch (e.PropertyName)
        {
            case nameof(SectionDefinitionViewModel.DisplayName) or nameof(SectionDefinitionViewModel.GroupTarget)
                or nameof(SectionDefinitionViewModel.IsFavorite) or nameof(SectionDefinitionViewModel.Type):
                if (_draftSignature != DraftSignature())
                {
                    _draftSignature = DraftSignature();
                    if (Session?.Original is null) _expanded.Add(DraftBlockKey());
                    Refresh();
                }
                break;
        }
        // The editor's write flag belongs to the workspace state: without this the page stays disabled after a failed save.
        if (e.PropertyName is nameof(SectionDefinitionViewModel.IsBusy) && Editor is { } writing && writing.IsWriting != _announcedWriting)
        { _announcedWriting = writing.IsWriting; _owner.NotifyWorkspaceState(); }
        if (e.PropertyName is nameof(SectionDefinitionViewModel.Preview) or nameof(SectionDefinitionViewModel.DraftSection)
            or nameof(SectionDefinitionViewModel.DisplayName) or nameof(SectionDefinitionViewModel.IsManual) or nameof(SectionDefinitionViewModel.HasDefinition)
            or nameof(SectionDefinitionViewModel.IsFavorite) or nameof(SectionDefinitionViewModel.GroupTarget) or nameof(SectionDefinitionViewModel.LibraryError)
            or nameof(SectionDefinitionViewModel.IsBusy) or nameof(SectionDefinitionViewModel.CanConfirm))
            NotifyDetail();
    }

    private string DraftSignature() => Editor is { } e ? $"{e.DisplayName}|{DraftBlockKey()}|{e.Type}|{e.IsFavorite}" : "";

    /// <summary>The group block the draft row is listed in: its own group, otherwise the shape group.</summary>
    private string DraftBlockKey() => Editor is { } e && e.GroupTarget is SectionGroupTarget.Existing { Group: var group }
        ? $"user:{group.Name}" : $"shape:{Editor?.Type ?? SectionEditorType.Rectangle}";

    private SectionListResult WithDraft(SectionListResult result)
    {
        if (Editor is not { } editor || Session is not { } session || IsProjectEdit) return result;
        var rows = result.Rows.ToList();
        if (session.Original is { } original && !session.IsDuplicate)
        {
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].Choice is { IsProject: false } c && c.Entry.Name == original.Name) rows[i] = rows[i] with { Marker = Strings.EditingInProgress };
            return result with { Rows = rows };
        }
        string key = DraftBlockKey();
        var type = editor.Type ?? SectionEditorType.Rectangle;
        var draft = new SectionListRow
        {
            GroupKind = key.StartsWith("user:", StringComparison.Ordinal) ? SectionGroupKind.User : SectionGroupKind.Shape, BlockKey = key, IsDraft = true, Expanded = true,
            DraftName = editor.DisplayName, DraftType = type, DraftFavorite = editor.IsFavorite, Marker = Strings.NewNotSaved
        };
        int header = rows.FindIndex(r => r.IsHeader && r.BlockKey == key);
        if (header < 0)
        {
            var group = (editor.GroupTarget as SectionGroupTarget.Existing)?.Group;
            rows.Add(new SectionListRow { GroupKind = draft.GroupKind, BlockKey = key, Title = group?.Name ?? ShapeLabel(type), UserGroup = group, Count = 1, Expanded = true });
            rows.Add(draft);
        }
        else
        {
            int end = header + 1;
            while (end < rows.Count && !rows[end].IsHeader) end++;
            rows.Insert(end, draft);
            rows[header] = rows[header] with { Count = rows[header].Count + 1, Expanded = true };
        }
        return result with { Rows = rows };
    }

    private void NotifyEditing()
    {
        foreach (var name in new[] { nameof(Editor), nameof(IsEditing), nameof(IsProjectEdit), nameof(IsLibraryDraft), nameof(ShowUse), nameof(CanMutate), nameof(CanStartNew), nameof(IsEditingParametric), nameof(IsEditingManual), nameof(DetailWidth), nameof(ShowDetailBody) })
            Notify(name);
        NotifyDetail();
    }

    private void NotifyDetail()
    {
        foreach (var name in new[] { nameof(HasDetail), nameof(DetailTitle), nameof(DetailGeometry), nameof(ShowDetailValues), nameof(ShowDrawing), nameof(DetailProperties), nameof(DetailShape),
            nameof(ShowDetailFavorite), nameof(DetailIsFavorite), nameof(ShowDetailStorage), nameof(EditorGroupText), nameof(EditorGroupType),
            nameof(EditorGroupIsShape), nameof(IsEditingParametric), nameof(IsEditingManual), nameof(ShowMask), nameof(DetailWidth), nameof(ShowDetailBody), nameof(EditCaption), nameof(CanSaveDraft), nameof(ShowManagementActions), nameof(ShowNewLabel), nameof(ShowOrigin), nameof(ShowLastValidCaption), nameof(ShowValueColumns) })
            Notify(name);
    }

    public bool ShowOrigin => !IsEditing && Selected is { IsProject: true };
    public bool HasDetail => IsEditing || HasSelection;
    public string? DetailTitle => IsEditing ? SectionDisplay.NonBreaking(Editor!.DisplayName) : SelectedTitle;
    /// <summary>The sketch of the draft: the current valid one, otherwise the last valid one; nothing before a first valid state.</summary>
    // While editing, the project editor's own preview is shown unchanged (template of the form before any value, pending values, last valid state).
    public SectionPreviewGeometry? DetailGeometry => IsEditing ? Editor?.Preview ?? _lastValidPreview : Selected?.Profile;
    /// <summary>The value table has nothing to show before a first valid state: no empty heading.</summary>
    public bool ShowDetailValues => DetailProperties is not null;
    public bool ShowDrawing => IsEditing ? IsEditingParametric && DetailGeometry is not null : Selected?.HasGeometry == true;
    /// <summary>Sketch and values show the last valid state while the typed values are not valid: one quiet caption says so.</summary>
    public bool ShowLastValidCaption => IsEditing && IsEditingParametric && Editor!.DraftSection is null && _lastValidSection is not null;
    public Sections.SectionPropertiesView? DetailProperties => IsEditing
        ? (Editor!.DraftSection ?? _lastValidSection) is { } draft ? SectionPropertyPresenter.Present(SectionPropertyModel.Of(draft), _owner.ResultPresentation) : null
        : Properties;
    public string? DetailShape => IsEditing ? Editor!.Type is { } type ? ShapeLabel(type) : null : ShapeName;
    public bool ShowDetailFavorite => IsEditing ? IsLibraryDraft : CanFavorite;
    public bool DetailIsFavorite => IsEditing ? Editor!.IsFavorite : IsFavorite;
    public bool ShowDetailStorage => !IsEditing && ShowStorage;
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
        SectionGroupTarget.Existing { Group: var group } => group.Name,
        SectionGroupTarget.New { Name: var name } => name,
        _ => Editor?.Type is { } type ? ShapeLabel(type) : ""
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
