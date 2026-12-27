namespace SpanDraft.Desktop.Libraries;

/// <summary>One entry a file or a drawing offers: the entry as it would be stored, or why there is none.</summary>
/// <param name="Name">The name of the entry, or what stands in for one that cannot be read.</param>
/// <param name="Entry">Null for an entry that cannot be imported.</param>
/// <param name="Problem">Why the entry cannot be imported, for the user; null when the general reason says enough.</param>
/// <param name="Caution">What the user should check before adding it; such an entry is never added without a decision.</param>
public sealed record LibraryImportCandidate<T>(string Name, T? Entry, string? Problem = null, string? Caution = null) where T : class;

/// <summary>How an offered entry relates to the library and to the other offered ones.</summary>
public enum LibraryImportState
{
    New,
    /// <summary>The library has an entry of this name with the same content.</summary>
    Identical,
    /// <summary>The library has an entry of this name with other content.</summary>
    NameTaken,
    /// <summary>The name is new, but another entry of the library has the same content.</summary>
    PossibleDuplicate,
    /// <summary>An earlier entry of the same import has this name.</summary>
    NameRepeated,
    /// <summary>New, with something to check first.</summary>
    Caution,
    Invalid
}

public enum LibraryImportAction { Undecided, Add, Rename, Replace, Skip }

/// <summary>Why the decision for an entry cannot be carried out.</summary>
public enum LibraryImportProblem { None, Undecided, InvalidName, NameTaken, NameUsedTwice }

/// <summary>One change of a confirmed import. With an original it replaces exactly this entry, otherwise it adds a new one.</summary>
public sealed record LibraryImportChange<T>(T? ExpectedOriginal, T Entry) where T : class;

/// <summary>
/// The decisions of one import, the same for both libraries. Nothing is overwritten or left out silently: a new name is added,
/// an identical entry is skipped, and every other conflict waits for the user. Pure logic without file or service.
/// </summary>
public sealed class LibraryImportPlan<T> where T : class
{
    private readonly Func<T, string> _nameOf;
    private readonly Func<T, T, bool> _sameContent;
    private readonly Func<T, string, T> _withName;
    private Dictionary<string, T> _library = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="sameContent">Whether two entries are the same apart from their names and personal properties.</param>
    internal LibraryImportPlan(IEnumerable<LibraryImportCandidate<T>> candidates, IReadOnlyList<T> library, Func<T, string> nameOf,
        Func<T, T, bool> sameContent, Func<T, string, T> withName)
    {
        (_nameOf, _sameContent, _withName) = (nameOf, sameContent, withName);
        Items = candidates.Select(c => new Item(c)).ToArray();
        Compare(library);
    }

    public IReadOnlyList<Item> Items { get; }

    public sealed class Item
    {
        internal Item(LibraryImportCandidate<T> candidate) => Candidate = candidate;
        public LibraryImportCandidate<T> Candidate { get; }
        public LibraryImportState State { get; internal set; }
        /// <summary>The entry of the library this one conflicts with, equals or duplicates.</summary>
        public T? Existing { get; internal set; }
        public LibraryImportAction Action { get; internal set; }
        /// <summary>The name after a rename.</summary>
        public string NewName { get; internal set; } = "";
        internal bool Decided { get; set; }

        /// <summary>The decisions that make sense for the state.</summary>
        public IReadOnlyList<LibraryImportAction> Actions => State switch
        {
            LibraryImportState.Invalid => [LibraryImportAction.Skip],
            LibraryImportState.NameTaken => [LibraryImportAction.Skip, LibraryImportAction.Rename, LibraryImportAction.Replace],
            LibraryImportState.Identical or LibraryImportState.NameRepeated => [LibraryImportAction.Skip, LibraryImportAction.Rename],
            _ => [LibraryImportAction.Add, LibraryImportAction.Rename, LibraryImportAction.Skip]
        };
    }

    /// <summary>
    /// Compares every entry with the library as it is now. A decision of the user stays while the situation it was made for
    /// is the same; after a change of the library the entry waits for a new one.
    /// </summary>
    public void Compare(IReadOnlyList<T> library)
    {
        _library = library.ToDictionary(_nameOf, StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in Items)
        {
            var (state, existing) = StateOf(item, names, library);
            if (item.Decided && item.State == state && ReferenceEquals(item.Existing, existing)) continue;
            (item.State, item.Existing, item.Decided) = (state, existing, false);
            item.Action = state switch
            {
                LibraryImportState.New or LibraryImportState.PossibleDuplicate => LibraryImportAction.Add,
                LibraryImportState.Identical or LibraryImportState.Invalid => LibraryImportAction.Skip,
                _ => LibraryImportAction.Undecided
            };
        }
    }

    private (LibraryImportState, T?) StateOf(Item item, Dictionary<string, Item> names, IReadOnlyList<T> library)
    {
        if (item.Candidate.Entry is not { } entry) return (LibraryImportState.Invalid, null);
        if (!names.TryAdd(item.Candidate.Name, item))
            // The very same entry twice is no question; a different one of the same name is.
            return names[item.Candidate.Name].Candidate.Entry is { } earlier && _sameContent(earlier, entry)
                ? (LibraryImportState.Identical, null) : (LibraryImportState.NameRepeated, null);
        if (_library.TryGetValue(item.Candidate.Name, out var existing))
            return (_sameContent(existing, entry) ? LibraryImportState.Identical : LibraryImportState.NameTaken, existing);
        if (item.Candidate.Caution is not null) return (LibraryImportState.Caution, null);
        return library.FirstOrDefault(other => _sameContent(other, entry)) is { } twin ? (LibraryImportState.PossibleDuplicate, twin) : (LibraryImportState.New, null);
    }

    public void Decide(Item item, LibraryImportAction action)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!item.Actions.Contains(action)) throw new ArgumentException("This decision is not possible for the entry.", nameof(action));
        (item.Action, item.Decided) = (action, true);
        if (action == LibraryImportAction.Rename && item.NewName.Length == 0) item.NewName = FreeName(item);
    }

    public void Rename(Item item, string name)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(name);
        item.NewName = name;
    }

    private string FreeName(Item item)
    {
        var used = Items.Where(i => i != item).Select(TargetName).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int number = 2; ; number++)
        {
            string name = $"{item.Candidate.Name} ({number})";
            if (!used.Contains(name) && !_library.ContainsKey(name)) return name;
        }
    }

    /// <summary>The name the entry gets in the library; null when it adds none.</summary>
    private static string? TargetName(Item item) => item.Action switch
    {
        LibraryImportAction.Add => item.Candidate.Name,
        LibraryImportAction.Rename => item.NewName.Trim(),
        _ => null
    };

    /// <summary>The problems of all entries, in their order.</summary>
    public IReadOnlyList<LibraryImportProblem> Problems()
    {
        var count = Items.Select(TargetName).OfType<string>().GroupBy(n => n, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        return Items.Select(item => item.Action switch
        {
            LibraryImportAction.Undecided => LibraryImportProblem.Undecided,
            LibraryImportAction.Add or LibraryImportAction.Rename => TargetName(item) is not { Length: > 0 } name ? LibraryImportProblem.InvalidName
                : _library.ContainsKey(name) ? LibraryImportProblem.NameTaken
                : count[name] > 1 ? LibraryImportProblem.NameUsedTwice : LibraryImportProblem.None,
            _ => LibraryImportProblem.None
        }).ToArray();
    }

    /// <summary>The changes to carry out together, in the order of the source.</summary>
    /// <exception cref="InvalidOperationException">A problem is still open.</exception>
    public IReadOnlyList<LibraryImportChange<T>> Changes()
    {
        if (Problems().Any(p => p != LibraryImportProblem.None)) throw new InvalidOperationException("The import has open decisions.");
        return Items.Where(i => i.Action is LibraryImportAction.Add or LibraryImportAction.Rename or LibraryImportAction.Replace)
            .Select(i => i.Action == LibraryImportAction.Replace
                ? new LibraryImportChange<T>(i.Existing, _withName(i.Candidate.Entry!, _nameOf(i.Existing!)))
                : new(null, i.Action == LibraryImportAction.Add ? i.Candidate.Entry! : _withName(i.Candidate.Entry!, TargetName(i)!))).ToArray();
    }
}

/// <summary>The import rules and exported contents of each library.</summary>
public static class LibraryExchange
{
    public static LibraryImportPlan<SectionLibraryEntry> Plan(IEnumerable<LibraryImportCandidate<SectionLibraryEntry>> candidates, UserSectionLibrary library) =>
        new(candidates, library.All, e => e.Name, (a, b) => SectionLibraryEntry.SameDefinition(a.Section, b.Section), (e, name) =>
            // A name the user gave is no generated one any more.
            name == e.Name ? e : new(name, e.Section, e.GroupName, e.IsFavorite));

    public static LibraryImportPlan<Core.Materials.Material> Plan(IEnumerable<LibraryImportCandidate<Core.Materials.Material>> candidates, UserMaterialLibrary library) =>
        new(candidates, library.All, e => e.Name, (a, b) => a.StrengthType is not null && b.StrengthType is not null
            && MaterialSnapshotComparison.SameValues(a, b), WithName);

    /// <summary>The same material under another name; the material must have a strength type.</summary>
    internal static Core.Materials.Material WithName(Core.Materials.Material material, string name) => material.StrengthType is { } strength
        ? new(name, material.YoungsModulus, material.YieldStrength, strength, material.Density, material.PoissonRatio, material.Category,
            material.MaterialNumber, material.OtherStandards, material.Note)
        : throw new ArgumentException("A strength type is required.", nameof(material));

    /// <summary>
    /// The chosen sections with the groups they belong to, in the order of the library. Favorites are personal and stay out;
    /// a group without a chosen section is exported only with the complete library.
    /// </summary>
    public static UserSectionLibrary Export(UserSectionLibrary library, IReadOnlySet<string> names)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(names);
        var entries = library.All.Where(e => names.Contains(e.Name)).Select(e => e.WithFavorite(false)).ToArray();
        var used = entries.Select(e => e.GroupName).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return new(entries, library.Groups.Where(g => entries.Length == library.All.Count || used.Contains(g.Name)));
    }

    /// <summary>The chosen materials, also historical ones without a strength type, exactly as they are stored.</summary>
    public static UserMaterialLibrary Export(UserMaterialLibrary library, IReadOnlySet<string> names)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(names);
        return new(library.All.Where(e => names.Contains(e.Name)));
    }
}
