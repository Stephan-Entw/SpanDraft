using System.Globalization;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;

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
            Notify(nameof(IsRenaming));
        }
    }

    public bool IsRenaming => _choice?.Action == LibraryImportAction.Rename;
    public string NewName { get => _newName; set { if (value is not null && Set(ref _newName, value)) _rename(value); } }
    public string? Problem { get => _problem; private set { if (Set(ref _problem, value)) Notify(nameof(HasProblem)); } }
    public bool HasProblem => Problem is not null;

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
            action => { plan.Decide(item, action); model.Update(); }, name => { plan.Rename(item, name); model.Update(); })))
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

/// <summary>One line of the export choice: a group with everything in it, or an entry.</summary>
public sealed class LibraryExportRow : ObservableObject
{
    private readonly LibraryExportModel _owner;
    private bool _isSelected;

    internal LibraryExportRow(LibraryExportModel owner, string title, LibraryExportRow? group, bool isSelected)
    {
        (_owner, Title, Group, _isSelected) = (owner, title, group, isSelected);
    }

    public string Title { get; }
    /// <summary>The group line above an entry; null for a group line itself.</summary>
    internal LibraryExportRow? Group { get; }
    public bool IsGroup => Group is null;
    internal List<LibraryExportRow> Members { get; } = [];

    /// <summary>For a group: true when all, null when some of its entries are selected.</summary>
    public bool? IsSelected
    {
        get => !IsGroup ? _isSelected : Members.All(m => m._isSelected) ? true : Members.Any(m => m._isSelected) ? null : false;
        set
        {
            if (IsGroup) foreach (var member in Members) member._isSelected = value == true;
            else _isSelected = value == true;
            _owner.Changed(this);
        }
    }

    internal void Refresh() => Notify(nameof(IsSelected));
}

/// <summary>What of a library is written to a file of its own: everything, whole groups or single entries.</summary>
public sealed class LibraryExportModel : ObservableObject
{
    private readonly Func<int, string> _count;

    /// <param name="groups">The groups in the order of the page, each with the names of its entries.</param>
    /// <param name="selected">The entries selected at first; null selects everything.</param>
    internal LibraryExportModel(string title, IEnumerable<(string Title, IReadOnlyList<string> Names)> groups, IReadOnlySet<string>? selected, Func<int, string> count)
    {
        (Title, _count) = (title, count);
        var rows = new List<LibraryExportRow>();
        foreach (var (group, names) in groups)
        {
            if (names.Count == 0) continue;
            var header = new LibraryExportRow(this, group, null, false);
            rows.Add(header);
            foreach (string name in names)
            {
                var row = new LibraryExportRow(this, name, header, selected?.Contains(name) ?? true);
                header.Members.Add(row); rows.Add(row);
            }
        }
        Rows = rows;
    }

    public string Title { get; }
    public string AllLabel => Strings.LibraryExportAll;
    public IReadOnlyList<LibraryExportRow> Rows { get; }
    private IEnumerable<LibraryExportRow> Entries => Rows.Where(r => !r.IsGroup);
    public IReadOnlySet<string> Selected => Entries.Where(r => r.IsSelected == true).Select(r => r.Title).ToHashSet(StringComparer.Ordinal);

    public bool? AllSelected
    {
        get => Entries.All(r => r.IsSelected == true) ? true : Entries.Any(r => r.IsSelected == true) ? null : false;
        set
        {
            foreach (var group in Rows.Where(r => r.IsGroup)) group.IsSelected = value == true;
        }
    }

    public bool CanExport => Entries.Any(r => r.IsSelected == true);
    public string Summary => _count(Entries.Count(r => r.IsSelected == true));

    internal void Changed(LibraryExportRow row)
    {
        var group = row.Group ?? row;
        group.Refresh();
        foreach (var member in row.IsGroup ? row.Members : [row]) member.Refresh();
        Notify(nameof(AllSelected)); Notify(nameof(CanExport)); Notify(nameof(Summary));
    }
}
