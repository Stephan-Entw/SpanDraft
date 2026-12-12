using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop.ViewModels;

public sealed class SectionLibraryViewModel : ObservableObject
{
    private readonly MainWindowViewModel _owner;
    private SectionChoice? _selected;
    private string _search = "";
    private string? _error;

    internal SectionLibraryViewModel(MainWindowViewModel owner)
    {
        _owner = owner;
        BackCommand = new(owner.CloseLibrary, () => !owner.IsBusy);
        NewCommand = new(() => owner.EditTemplate(null), () => !owner.IsBusy && owner.CanSaveSections);
        EditCommand = new(() => owner.EditTemplate(Selected!.Entry), CanChange);
        DeleteCommand = new(DeleteAsync, CanChange);
        Refresh();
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
        set { if (Set(ref _selected, value)) { EditCommand.Refresh(); DeleteCommand.Refresh(); } }
    }
    public string? Message => _error ?? _owner.SectionLibraryError ?? (Entries.Count == 0 ? Strings.PickerEmpty : null);
    private bool CanChange() => !_owner.IsBusy && _owner.CanSaveSections && Selected is not null;

    internal void Refresh(string? preferred = null)
    {
        preferred ??= Selected?.Entry.Name;
        var entries = SectionChoice.List(_owner, Search).ToArray();
        if (!Entries.SequenceEqual(entries))
        {
            Entries = entries;
            Notify(nameof(Entries));
        }
        Selected = Entries.FirstOrDefault(e => e.Entry.Name == preferred) ?? Entries.FirstOrDefault();
        Notify(nameof(Message));
        BackCommand.Refresh(); NewCommand.Refresh(); EditCommand.Refresh(); DeleteCommand.Refresh();
    }

    private async Task<bool> DeleteAsync()
    {
        if (!CanChange()) return false;
        _error = await _owner.DeleteSectionAsync(Selected!.Entry);
        Refresh();
        return _error is null;
    }
}
