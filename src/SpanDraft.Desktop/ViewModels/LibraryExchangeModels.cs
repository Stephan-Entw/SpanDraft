using System.Globalization;
using Avalonia.Collections;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>A decision for an entry of an import in the words of the user.</summary>
public sealed record LibraryImportChoice(LibraryImportAction Action, string Label);

/// <summary>One entry of an import: what it is called, how it relates to the library and what happens to it.</summary>
public sealed class LibraryImportRow : ObservableObject
{
    private readonly Action<LibraryImportAction> _decide;
    private readonly Action<string> _rename;
    private LibraryImportChoice? _choice;
    private string _newName;
    private string? _problem;

    internal LibraryImportRow(string name, string state, bool isConflict, IReadOnlyList<LibraryImportChoice> choices, LibraryImportAction action,
        string newName, Action<LibraryImportAction> decide, Action<string> rename)
    {
        (Name, State, IsConflict, Choices, _newName, _decide, _rename) = (name, state, isConflict, choices, newName, decide, rename);
        _choice = choices.FirstOrDefault(c => c.Action == action);
    }

    public string Name { get; }
    /// <summary>The form of a section and the short category of a material, which mark the entry in the list; none for an unreadable one.</summary>
    public SectionEditorType? Form { get; init; }
    public string? Code { get; init; }
    public string State { get; }
    /// <summary>The entry waits, or waited, for a decision of the user.</summary>
    public bool IsConflict { get; }
    public IReadOnlyList<LibraryImportChoice> Choices { get; }
    public bool HasChoices => Choices.Count > 1;

    public LibraryImportChoice? Choice
    {
        get => _choice;
        set
        {
            // The control clears its selection while it is recycled; that is no decision.
            if (value is null || !Set(ref _choice, value)) return;
            _decide(value.Action);
            Notify(nameof(IsRenaming)); Notify(nameof(ShowsProblem));
        }
    }

    public bool IsRenaming => _choice?.Action == LibraryImportAction.Rename;
    public string NewName { get => _newName; set { if (value is not null && Set(ref _newName, value)) _rename(value); } }
    public string? Problem { get => _problem; private set { if (Set(ref _problem, value)) { Notify(nameof(HasProblem)); Notify(nameof(ShowsProblem)); } } }
    public bool HasProblem => Problem is not null;
    /// <summary>The problem belongs to the new name, so it stands beside it.</summary>
    public bool ShowsProblem => IsRenaming && HasProblem;

    internal void Show(string? problem, string newName)
    {
        if (_newName != newName) { _newName = newName; Notify(nameof(NewName)); }
        Problem = problem;
    }
}

/// <summary>
/// The preview of an import, the same for both libraries, for library files and for drawings. It shows every entry with its
/// conflict, conflicts first, and can be confirmed only when no decision is open. Nothing is written before.
/// </summary>
public sealed class LibraryImportModel : ObservableObject
{
    private readonly Func<IReadOnlyList<LibraryImportProblem>> _problems;
    private readonly Func<IEnumerable<LibraryImportAction>> _actions;
    private readonly Func<IReadOnlyList<string>> _names;
    private IReadOnlyList<int> _order = [];
    private bool _withGroups = true, _updating;
    private int _changes;

    private LibraryImportModel(string title, string source, string? notice, int groups, Func<IReadOnlyList<LibraryImportProblem>> problems,
        Func<IEnumerable<LibraryImportAction>> actions, Func<IReadOnlyList<string>> names)
    {
        (Title, Source, Notice, GroupCount) = (title, source, notice, groups);
        (_problems, _actions, _names) = (problems, actions, names);
    }

    /// <param name="notice">Why the preview is shown again, or null.</param>
    /// <param name="groups">The number of groups the source has; with none the choice is not shown.</param>
    internal static LibraryImportModel Of<T>(LibraryImportPlan<T> plan, string title, string source, string? notice, int groups) where T : class
    {
        var model = new LibraryImportModel(title, source, notice, groups, plan.Problems, () => plan.Items.Select(i => i.Action), () => plan.Items.Select(i => i.NewName).ToArray());
        var rows = plan.Items.Select((item, index) => (index, row: new LibraryImportRow(item.Candidate.Name, StateText(item), IsQuestion(item.State),
            item.Actions.Select(a => new LibraryImportChoice(a, Label(a))).ToArray(), item.Action, item.NewName,
            action => { plan.Decide(item, action); model.Update(); }, name => { plan.Rename(item, name); model.Update(); })
            {
                Form = item.Candidate.Entry is SectionLibraryEntry section ? SectionForms.Of(section.Section) : null,
                Code = item.Candidate.Entry is Core.Materials.Material material ? MaterialDisplay.CategoryCode(material.Category) : null
            }))
            .OrderBy(r => r.row.IsConflict ? 0 : 1).ToArray();
        model.Rows = rows.Select(r => r.row).ToArray();
        model._order = rows.Select(r => r.index).ToArray();
        model.Update();
        return model;
    }

    private static bool IsQuestion(LibraryImportState state) => state is LibraryImportState.NameTaken or LibraryImportState.NameRepeated or LibraryImportState.Caution;

    private static string StateText<T>(LibraryImportPlan<T>.Item item) where T : class => item.State switch
    {
        LibraryImportState.New => Strings.LibraryImportNew,
        LibraryImportState.Identical => Strings.LibraryImportIdentical,
        LibraryImportState.NameTaken => Strings.LibraryImportNameTaken,
        LibraryImportState.PossibleDuplicate => string.Format(CultureInfo.CurrentCulture, Strings.LibraryImportDuplicate, NameOf(item.Existing)),
        LibraryImportState.NameRepeated => Strings.LibraryImportNameRepeated,
        LibraryImportState.Caution => item.Candidate.Caution!,
        _ => item.Candidate.Problem ?? Strings.LibraryImportInvalid
    };

    private static string NameOf(object? entry) => entry switch
    {
        SectionLibraryEntry section => section.Name,
        Core.Materials.Material material => material.Name,
        _ => ""
    };

    private static string Label(LibraryImportAction action) => action switch
    {
        LibraryImportAction.Add => Strings.LibraryImportAdd,
        LibraryImportAction.Rename => Strings.LibraryImportRename,
        LibraryImportAction.Replace => Strings.LibraryImportReplace,
        _ => Strings.LibraryImportSkip
    };

    public string Title { get; }
    /// <summary>What is imported: the file, or the number of drawings.</summary>
    public string Source { get; }
    public string? Notice { get; }
    public bool HasNotice => Notice is not null;
    public IReadOnlyList<LibraryImportRow> Rows { get; private set; } = [];
    public int GroupCount { get; }
    public bool HasGroups => GroupCount > 0;
    public string GroupsLabel => Strings.LibraryImportGroups;
    public bool WithGroups { get => _withGroups; set => Set(ref _withGroups, value); }

    /// <summary>One decision for every conflict that allows it.</summary>
    public IReadOnlyList<LibraryImportChoice> ConflictChoices { get; } =
        new[] { LibraryImportAction.Skip, LibraryImportAction.Rename, LibraryImportAction.Replace }.Select(a => new LibraryImportChoice(a, Label(a))).ToArray();
    public bool HasConflicts => Rows.Count(r => r.IsConflict) > 1;
    public LibraryImportChoice? AllConflicts
    {
        get => null;
        set
        {
            if (value is null) return;
            _updating = true;
            foreach (var row in Rows.Where(r => r.IsConflict))
                if (row.Choices.FirstOrDefault(c => c.Action == value.Action) is { } choice) row.Choice = choice;
            _updating = false;
            Update();
        }
    }

    public string Summary { get; private set; } = "";
    /// <summary>No decision is open and at least one entry is added or replaced.</summary>
    public bool CanImport { get; private set; }

    private void Update()
    {
        if (_updating) return;
        var problems = _problems(); var names = _names();
        int open = 0;
        for (int i = 0; i < Rows.Count; i++)
        {
            var problem = problems[_order[i]];
            if (problem != LibraryImportProblem.None) open++;
            Rows[i].Show(problem switch
            {
                LibraryImportProblem.InvalidName => Strings.LibraryImportNameMissing,
                LibraryImportProblem.NameTaken => Strings.LibraryImportNameExists,
                LibraryImportProblem.NameUsedTwice => Strings.LibraryImportNameTwice,
                _ => null
            }, names[_order[i]]);
        }
        var actions = _actions().ToArray();
        int added = actions.Count(a => a is LibraryImportAction.Add or LibraryImportAction.Rename), replaced = actions.Count(a => a == LibraryImportAction.Replace);
        _changes = added + replaced;
        Summary = string.Format(CultureInfo.CurrentCulture, Strings.LibraryImportSummary, added, replaced, actions.Count(a => a == LibraryImportAction.Skip))
            + (open > 0 ? " · " + string.Format(CultureInfo.CurrentCulture, Strings.LibraryImportOpen, open) : "");
        CanImport = open == 0 && _changes > 0;
        Notify(nameof(Summary)); Notify(nameof(CanImport));
    }
}

/// <summary>An entry the export offers: its name, what the search looks through, and how the page of the library marks it.</summary>
/// <param name="Form">The form of a section, shown as its icon.</param>
/// <param name="Code">The short category of a material.</param>
internal sealed record LibraryExportEntry(string Name, string SearchText, SectionEditorType? Form = null, string? Code = null);

/// <summary>One line of the export choice: a group with everything in it, or an entry.</summary>
public sealed class LibraryExportRow : ObservableObject
{
    private readonly LibraryExportModel _owner;
    private readonly LibraryExportEntry? _entry;

    /// <summary>A group line.</summary>
    internal LibraryExportRow(LibraryExportModel owner, string title) => (_owner, Title) = (owner, title);

    /// <summary>An entry below its group line.</summary>
    internal LibraryExportRow(LibraryExportModel owner, LibraryExportEntry entry, LibraryExportRow group, bool isSelected)
    {
        (_owner, _entry, Title, Group, IsMarked) = (owner, entry, entry.Name, group, isSelected);
        group.Members.Add(this);
    }

    public string Title { get; }
    /// <summary>The group line above an entry; null for a group line itself.</summary>
    internal LibraryExportRow? Group { get; }
    public bool IsGroup => Group is null;
    internal List<LibraryExportRow> Members { get; } = [];

    public SectionEditorType? Form => _entry?.Form;
    public string? Code => _entry?.Code;

    /// <summary>The choice of an entry itself, whether it is listed or not.</summary>
    internal bool IsMarked { get; set; }
    /// <summary>The search lists the entry; without a search every entry is a hit.</summary>
    internal bool IsHit { get; private set; } = true;

    /// <summary>
    /// For a group: true when all, null when some of its entries are selected. While a search is active it speaks for the hits
    /// only, so that nothing the user does not see is changed.
    /// </summary>
    public bool? IsSelected
    {
        get => IsGroup ? LibraryExportModel.StateOf(Members) : IsMarked;
        set
        {
            if (!IsGroup) IsMarked = value == true;
            else foreach (var member in Members.Where(m => m.IsHit)) member.IsMarked = value == true;
            _owner.Changed(this);
        }
    }

    /// <summary>How many of all entries of the group are selected, also of those a search hides.</summary>
    public string? Count => IsGroup ? string.Format(CultureInfo.CurrentCulture, Strings.LibraryExportCount, Members.Count(m => m.IsMarked), Members.Count) : null;

    /// <summary>A group shows its entries; a search opens every group with a hit and leaves this choice alone.</summary>
    public bool IsExpanded => IsGroup && (_owner.IsSearching || IsOpen);
    internal bool IsOpen { get; set; }
    public bool CanCollapse => IsGroup && !_owner.IsSearching;

    internal void Search(string text) => IsHit = text.Length == 0 || _entry!.SearchText.Contains(text, StringComparison.CurrentCultureIgnoreCase);

    internal void Refresh() { Notify(nameof(IsSelected)); Notify(nameof(Count)); }
    internal void RefreshExpansion() { Notify(nameof(IsExpanded)); Notify(nameof(CanCollapse)); }
}

/// <summary>
/// What of a library is written to a file of its own: everything, whole groups or single entries. The search only changes
/// what is listed; a selected entry stays selected when the search hides it.
/// </summary>
public sealed class LibraryExportModel : ObservableObject
{
    private readonly Func<int, int, string> _summary;
    private readonly LibraryExportRow[] _groups, _entries;
    private string _search = "";

    /// <param name="groups">The groups in the order of the page, each with its entries.</param>
    /// <param name="chosen">The entry the user chose on the page, selected alone at first; null, or one that is not offered, selects everything.</param>
    /// <param name="summary">The number of selected entries and of all entries in words.</param>
    internal LibraryExportModel(string title, IEnumerable<(string Title, IReadOnlyList<LibraryExportEntry> Entries)> groups, string? chosen, Func<int, int, string> summary)
    {
        (Title, _summary) = (title, summary);
        var offered = groups.Where(g => g.Entries.Count > 0).ToArray();
        bool all = chosen is null || !offered.Any(g => g.Entries.Any(e => e.Name == chosen));
        var rows = new List<LibraryExportRow>();
        foreach (var (name, entries) in offered)
        {
            var group = new LibraryExportRow(this, name);
            rows.Add(group);
            foreach (var entry in entries) rows.Add(new(this, entry, group, all || entry.Name == chosen));
            // What is selected in part must be seen; everything else starts as an overview of the groups.
            group.IsOpen = offered.Length == 1 || !all && group.Members.Any(m => m.IsMarked);
        }
        Rows = rows;
        _groups = rows.Where(r => r.IsGroup).ToArray();
        _entries = rows.Where(r => !r.IsGroup).ToArray();
        List();
    }

    public string Title { get; }
    /// <summary>Every group and entry, listed or not.</summary>
    public IReadOnlyList<LibraryExportRow> Rows { get; }
    /// <summary>The lines as shown: the groups, and the entries of the expanded ones.</summary>
    public AvaloniaList<LibraryExportRow> VisibleRows { get; } = [];
    public IReadOnlySet<string> Selected => _entries.Where(r => r.IsMarked).Select(r => r.Title).ToHashSet(StringComparer.Ordinal);

    public string Search
    {
        get => _search;
        set
        {
            if (!Set(ref _search, value ?? "")) return;
            string text = _search.Trim();
            foreach (var entry in _entries) entry.Search(text);
            List();
            foreach (var group in _groups) { group.Refresh(); group.RefreshExpansion(); }
            foreach (string name in new[] { nameof(AllLabel), nameof(AllSelected), nameof(HasHits) }) Notify(name);
        }
    }
    internal bool IsSearching => _search.Trim().Length > 0;
    public bool HasHits => _entries.Any(e => e.IsHit);

    public string AllLabel => IsSearching ? Strings.LibraryExportAllHits : Strings.LibraryExportAll;

    /// <summary>Everything, or while a search is active every hit.</summary>
    public bool? AllSelected
    {
        get => StateOf(_entries);
        set
        {
            foreach (var entry in _entries.Where(e => e.IsHit)) entry.IsMarked = value == true;
            foreach (var row in Rows) row.Refresh();
            Changed();
        }
    }

    public bool CanExport => _entries.Any(r => r.IsMarked);
    public string Summary => _summary(_entries.Count(r => r.IsMarked), _entries.Length);

    internal static bool? StateOf(IEnumerable<LibraryExportRow> entries)
    {
        bool some = false, every = true;
        foreach (var entry in entries.Where(e => e.IsHit)) { some |= entry.IsMarked; every &= entry.IsMarked; }
        return some ? every ? true : null : false;
    }

    /// <summary>Opens or closes a group. The other lines keep their place, so the current one stays the current one.</summary>
    internal void SetExpanded(LibraryExportRow group, bool expanded)
    {
        if (!group.CanCollapse || group.IsOpen == expanded) return;
        group.IsOpen = expanded;
        int first = VisibleRows.IndexOf(group) + 1;
        if (expanded) VisibleRows.InsertRange(first, group.Members);
        else VisibleRows.RemoveRange(first, group.Members.Count);
        group.RefreshExpansion();
    }

    private void List()
    {
        VisibleRows.Clear();
        VisibleRows.AddRange(_groups.Where(g => g.Members.Any(m => m.IsHit))
            .SelectMany(g => g.IsExpanded ? g.Members.Where(m => m.IsHit).Prepend(g) : [g]));
    }

    internal void Changed(LibraryExportRow row)
    {
        (row.Group ?? row).Refresh();
        foreach (var member in row.IsGroup ? row.Members : [row]) member.Refresh();
        Changed();
    }

    private void Changed() { Notify(nameof(AllSelected)); Notify(nameof(CanExport)); Notify(nameof(Summary)); }
}
