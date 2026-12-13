using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop.ViewModels;

public sealed class SectionLibraryViewModel : ObservableObject
{
    private readonly MainWindowViewModel _owner;
    private readonly ProjectSetupViewModel? _setup;
    private readonly Guid? _target;
    private readonly SectionChoice[] _snapshots;
    private SectionChoice? _selected;
    private string _search = "";
    private string? _error;

    internal SectionLibraryViewModel(MainWindowViewModel owner, ProjectSetupViewModel? setup = null)
    {
        _owner = owner;
        _setup = setup;
        _target = setup?.Cards[setup.SelectedSegmentIndex].Id;
        var definitions = ProjectDefinitions.From(owner);
        _snapshots = definitions?.SectionSnapshots().Select(snapshot =>
        {
            string label = snapshot.Name ?? SectionDisplay.Name(snapshot.Value, owner.ResultPresentation);
            return new SectionChoice(new(label, snapshot.Value), ProjectSetupViewModel.SectionTypeOf(snapshot.Value),
                Strings.PickerProject, definitions.Usage(snapshot.Segments)) { Snapshot = snapshot, IsCurrent = _target is { } target && snapshot.Segments.Contains(target), Metrics = SectionDisplay.SectionMetrics(snapshot.Value, owner.ResultPresentation) };
        }).ToArray() ?? [];
        BackCommand = new(owner.CloseLibrary, () => !owner.IsBusy);
        CreateCommand = new(() => { if (_setup is null) owner.EditTemplate(null); else { owner.CloseLibrary(); _setup.ConfigureNewSection(() => owner.ResumeLibrary(this)); } }, () => !owner.IsWorkspaceBusy && (HasTarget || !IsSelection && owner.CanSaveSections));
        NewCommand = new(() => owner.EditTemplate(null), () => !owner.IsBusy && owner.CanSaveSections);
        EditCommand = new(() => owner.EditTemplate(Selected!.Entry), CanChange);
        DeleteCommand = new(DeleteAsync, CanChange);
        CopyCommand = new(() => owner.EditTemplate(Selected!.Entry, copy: true),
            () => !owner.IsBusy && owner.CanSaveSections && Selected is not null);
        UseCommand = new(Use, () => !owner.IsWorkspaceBusy && Selected is not null && HasTarget &&
            (Rejection is null || CanConfigure));
        if (_target is { } id) _selected = _snapshots.FirstOrDefault(e => e.Snapshot!.Segments.Contains(id));
        Refresh();
    }

    public bool IsSelection => _setup is not null;
    public string Title => IsSelection ? Strings.SectionSelection : Strings.SectionCatalog;
    public string BackLabel => IsSelection ? Strings.Cancel : Strings.Back;
    private bool HasTarget => _target is { } id && _setup!.Cards[_setup.SelectedSegmentIndex].Id == id;
    private string? Rejection => Selected is { } item ? _setup?.SectionRejection(item.Entry.Section) : null;
    private bool CanConfigure => Rejection is not null && Selected is { } item &&
        !Core.Beams.BendingCompatibility.IsManual(item.Entry.Section);
    public string? TargetTitle => _setup?.Cards[_setup.SelectedSegmentIndex].Title;
    public string UseLabel => CanConfigure ? Strings.Customize : Strings.UseFor(TargetTitle);
    public bool HasSelection => Selected is not null;
    public bool CanManageEntry => Selected is { IsProject: false };
    public bool ShowManagementActions => !IsSelection && HasSelection;
    public string? Metrics => Selected?.Metrics;
    public string? Geometry
    {
        get
        {
            if (Selected is not { } item) return null;
            var text = SectionDisplay.Name(item.Entry.Section, _owner.ResultPresentation);
            return text == item.Entry.Name ? null : text;
        }
    }
    public string CreateLabel => IsSelection ? Strings.NewSection : Strings.NewLibrarySection;
    public ActionCommand CreateCommand { get; }
    private void ConfigureIncompatibleSection()
    {
        if (!HasTarget || Selected is not { } item || _owner.CurrentViewModel != this) return;
        _owner.CloseLibrary();
        _setup!.ConfigureSection(item.Entry.Section, item.IsProject ? item.Snapshot!.Name : item.Entry.Name, () => _owner.ResumeLibrary(this));
    }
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
        if (CanConfigure)
        {
            ConfigureIncompatibleSection();
        }
        else if (_setup!.PickSection(item.Entry.Section, name)) _owner.CloseLibrary();
    }

    public ActionCommand BackCommand { get; }
    public ActionCommand NewCommand { get; }
    public ActionCommand EditCommand { get; }
    public AsyncActionCommand DeleteCommand { get; }
    public IReadOnlyList<SectionChoice> Entries { get; private set; } = [];
    public string Search
    {
        get => _search;
        set { if (Set(ref _search, value ?? "")) Refresh(); }
    }
    public SectionChoice? Selected
    {
        get => _selected;
        set { if (Set(ref _selected, value))
            {
                EditCommand.Refresh(); DeleteCommand.Refresh(); CopyCommand.Refresh(); UseCommand.Refresh();
                Notify(nameof(Metrics)); Notify(nameof(Geometry)); Notify(nameof(HasSelection)); Notify(nameof(CanManageEntry)); Notify(nameof(ShowManagementActions));
                Notify(nameof(Message)); Notify(nameof(UseLabel)); Notify(nameof(CopyLabel));
            } }
    }
    public string? Message => Rejection ?? _error ?? _owner.SectionLibraryError ?? (Entries.Count == 0 ? Strings.PickerEmpty : null);
    private bool CanChange() => !_owner.IsBusy && _owner.CanSaveSections && Selected is { IsProject: false };

    internal void Refresh(string? preferred = null)
    {
        var previous = Selected;
        var entries = _snapshots.Where(e => $"{e.Group} {e.Entry.Name} {e.Summary}".Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase))
            .Concat(SectionChoice.List(_owner, Search).Select(item => item with { Metrics = SectionDisplay.SectionMetrics(item.Entry.Section, _owner.ResultPresentation) })).ToArray();
        if (!Entries.SequenceEqual(entries))
        {
            Entries = entries;
            Notify(nameof(Entries));
        }
        Selected = preferred is null && previous?.IsProject == true && Entries.Contains(previous) ? previous :
            Entries.FirstOrDefault(e => !e.IsProject && e.Entry.Name == (preferred ?? previous?.Entry.Name)) ?? Entries.FirstOrDefault();
        Notify(nameof(Message));
        CreateCommand.Refresh(); CopyCommand.Refresh(); UseCommand.Refresh(); BackCommand.Refresh(); NewCommand.Refresh(); EditCommand.Refresh(); DeleteCommand.Refresh();
    }

    private async Task<bool> DeleteAsync()
    {
        if (!CanChange()) return false;
        _error = await _owner.DeleteSectionAsync(Selected!.Entry);
        Refresh();
        return _error is null;
    }
}
