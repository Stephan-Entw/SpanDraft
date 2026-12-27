using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;

namespace SpanDraft.Desktop.ViewModels;

public enum SectionListColumn { Name, Iy, Wy, Iz, Wz }

public enum SectionGroupKind { Project, Favorites, User, Shape }

/// <summary>One list row: a group header or an entry shown inside a group block.</summary>
public sealed record SectionListRow
{
    public SectionGroupKind GroupKind { get; init; }
    /// <summary>Stable key of the block ("project", "favorites", "user:name", "shape:type").</summary>
    public string BlockKey { get; init; } = "";
    public bool IsHeader => Choice is null && !IsDraft;
    /// <summary>The row of the entry being created (new or duplicated): it has no stored entry yet.</summary>
    public bool IsDraft { get; init; }
    /// <summary>The row of the edited entry that is listed only because its draft is open: it is not a hit of search or filter.</summary>
    public bool IsPinned { get; init; }
    /// <summary>
    /// The row shows the open draft (name, shape, favorite, values) instead of a stored entry; an edited entry keeps its
    /// stored identity and block.
    /// </summary>
    public bool HasDraftPresentation { get; init; }
    public string? DraftName { get; init; }
    public SectionEditorType DraftType { get; init; }
    /// <summary>Second line of an entry being edited or created ("Wird bearbeitet" / "Neu · noch nicht gespeichert").</summary>
    public string? Marker { get; init; }
    /// <summary>Form of the category icon of the row; a draft row shows the form being edited, not the stored one.</summary>
    public SectionEditorType IconType => HasDraftPresentation ? DraftType : Choice?.Type ?? SectionEditorType.Rectangle;
    public string Title { get; init; } = "";
    public int Count { get; init; }
    public bool Expanded { get; init; }
    public bool Collapsible { get; init; } = true;
    /// <summary>The own group instance of a user group header (identity is used by the service operations).</summary>
    public SectionLibraryGroup? UserGroup { get; init; }
    public SectionChoice? Choice { get; init; }
    public string DisplayName => HasDraftPresentation ? Resources.SectionDisplay.NonBreaking(DraftName ?? "") : Choice is null ? Title : Resources.SectionDisplay.NonBreaking(Choice.Entry.Name);
    public bool ShowStar => Choice is { IsProject: false } || IsDraft;
    public bool DraftFavorite { get; init; }
    public bool IsFavorite => HasDraftPresentation ? DraftFavorite : Choice is { IsProject: false } c && c.Entry.IsFavorite;
    public bool IsOwnGroup => UserGroup is not null;
    /// <summary>A library entry whose name a project snapshot also carries, with another definition (selection mode only).</summary>
    public bool Differs { get; init; }
    public string? Second => Marker ?? (Choice is { IsProject: true } c ? c.Origin : Differs ? Strings.DefinitionDiffers : null);
    public bool SecondIsAccent => Marker is not null;
    public bool CanMoveUp { get; init; }
    public bool CanMoveDown { get; init; }
    public string? Iy { get; init; }
    public string? Wy { get; init; }
    public string? Iz { get; init; }
    public string? Wz { get; init; }
    /// <summary>Rows of one entry share this key (the favorite and its group row); empty for headers.</summary>
    public string EntryKey => IsDraft ? "draft" : Choice is null ? "" : Choice.IsProject ? $"project:{Choice.Snapshot!.Segments.First()}" : $"library:{Choice.Entry.Name}";
}

public sealed record SectionListResult(IReadOnlyList<SectionListRow> Rows, int VisibleEntries, int TotalEntries, IReadOnlySet<string> VisibleNames, IReadOnlyList<SectionChoice> Choices);

public sealed record SectionListQuery(string Search, string? GroupFilter, SectionListColumn Column, bool Descending, IReadOnlySet<string> Expanded);

/// <summary>Pure projection of the library (and project snapshots) into grouped, filtered and sorted list rows.</summary>
public static class SectionLibraryListBuilder
{
    public static SectionListResult Build(UserSectionLibrary library, IReadOnlyList<SectionChoice> snapshots, SectionListQuery query,
        Presentation.ResultPresentationOptions options) => Build(library, Entries(library, options), snapshots, query, options);

    /// <summary>One entry as the list shows it: its texts and values, which no search, filter or sorting changes.</summary>
    internal sealed class ListEntry(SectionChoice choice, Presentation.ResultPresentationOptions options)
    {
        private SectionListRow? _values;
        internal SectionChoice Choice { get; } = choice;
        /// <summary>What the search looks through.</summary>
        internal string SearchText { get; } = SearchTextOf(choice);
        /// <summary>A row with the formatted values only, made when the entry is first listed.</summary>
        internal SectionListRow Values => _values ??= WithValues(new(), Choice.Entry.Section, options);
    }

    private static string SearchTextOf(SectionChoice c) => $"{c.Group} {c.Entry.Name} {c.Summary} {c.Entry.GroupName}";

    /// <summary>
    /// The entries of a library for <see cref="Build(UserSectionLibrary, IReadOnlyList{ListEntry}, IReadOnlyList{SectionChoice}, SectionListQuery, Presentation.ResultPresentationOptions)"/>.
    /// They hold for this library, these options and the current language.
    /// </summary>
    internal static IReadOnlyList<ListEntry> Entries(UserSectionLibrary library, Presentation.ResultPresentationOptions options)
    {
        var labels = SectionForms.All.ToDictionary(form => form, SectionForms.GroupLabel);
        return library.All.Select(entry =>
        {
            var type = SectionForms.Of(entry.Section);
            return new ListEntry(new(entry, type, labels[type], SectionDisplay.Name(entry.Section, options)), options);
        }).ToArray();
    }

    internal static SectionListResult Build(UserSectionLibrary library, IReadOnlyList<ListEntry> entries, IReadOnlyList<SectionChoice> snapshots,
        SectionListQuery query, Presentation.ResultPresentationOptions options)
    {
        var labels = SectionForms.All.ToDictionary(form => form, SectionForms.GroupLabel);
        var known = entries.ToDictionary(e => e.Choice, ReferenceEqualityComparer.Instance as IEqualityComparer<SectionChoice>);
        string search = query.Search.Trim();
        bool searching = search.Length > 0;
        var choices = entries.Select(e => e.Choice).ToList();
        // Every entry is searched once, however many blocks list it.
        var hits = !searching ? null : entries.Where(e => e.SearchText.Contains(search, StringComparison.CurrentCultureIgnoreCase))
            .Select(e => e.Choice).ToHashSet(ReferenceEqualityComparer.Instance);
        bool Matches(SectionChoice c) => hits is null || hits.Contains(c) || c.IsProject && SearchTextOf(c).Contains(search, StringComparison.CurrentCultureIgnoreCase);
        var blocks = new List<(SectionListRow Header, List<SectionChoice> Items)>();
        if (snapshots.Count > 0)
            blocks.Add((new() { GroupKind = SectionGroupKind.Project, BlockKey = "project", Title = Strings.PickerProject, Collapsible = false }, snapshots.Where(Matches).ToList()));
        var favorites = choices.Where(c => c.Entry.IsFavorite).ToList();
        if (favorites.Count > 0)
            blocks.Add((new() { GroupKind = SectionGroupKind.Favorites, BlockKey = "favorites", Title = Strings.Favorites }, favorites.Where(Matches).ToList()));
        for (int i = 0; i < library.Groups.Count; i++)
        {
            var group = library.Groups[i];
            blocks.Add((new() { GroupKind = SectionGroupKind.User, BlockKey = $"user:{group.Name}", Title = SectionGroupLabels.Own(group), UserGroup = group, CanMoveUp = i > 0, CanMoveDown = i < library.Groups.Count - 1 },
                choices.Where(c => string.Equals(c.Entry.GroupName, group.Name, StringComparison.Ordinal) && Matches(c)).ToList()));
        }
        foreach (var type in SectionForms.All)
        {
            var members = choices.Where(c => c.Type == type && library.GroupOf(c.Entry) is null).ToList();
            if (members.Count > 0)
                blocks.Add((new() { GroupKind = SectionGroupKind.Shape, BlockKey = $"shape:{type}", Title = labels[type] }, members.Where(Matches).ToList()));
        }
        // One pass sorts each block once, for its rows as well as for the count and the choices of collapsed blocks.
        var rows = new List<SectionListRow>();
        var counted = new HashSet<string>();
        var listed = new List<SectionChoice>();
        var listedKeys = new HashSet<string>();
        foreach (var (header, items) in blocks)
        {
            if (query.GroupFilter is { } filter && header.GroupKind != SectionGroupKind.Project && header.BlockKey != filter) continue;
            var sorted = Sort(items, query, options).ToArray();
            foreach (var item in sorted)
            {
                // Unique library entries that pass search and filter, also inside collapsed groups.
                if (header.GroupKind != SectionGroupKind.Project) counted.Add(item.Entry.Name);
                if (listedKeys.Add(item.IsProject ? $"project:{item.Snapshot!.Segments.First()}" : $"library:{item.Entry.Name}")) listed.Add(item);
            }
            if (searching && items.Count == 0) continue;
            bool expanded = !header.Collapsible || searching || query.Expanded.Contains(header.BlockKey);
            rows.Add(header with { Count = items.Count, Expanded = expanded });
            if (!expanded) continue;
            foreach (var item in sorted)
            {
                var row = new SectionListRow
                {
                    GroupKind = header.GroupKind, BlockKey = header.BlockKey, Choice = item, Expanded = true,
                    Differs = !item.IsProject && snapshots.Any(s => string.Equals(s.Snapshot?.Name, item.Entry.Name, StringComparison.Ordinal) && !SpanDraft.Desktop.State.ProjectState.SectionContentEquals(s.Entry.Section, item.Entry.Section))
                };
                rows.Add(known.TryGetValue(item, out var entry)
                    ? row with { Iy = entry.Values.Iy, Wy = entry.Values.Wy, Iz = entry.Values.Iz, Wz = entry.Values.Wz }
                    : WithValues(row, item.Entry.Section, options));
            }
        }
        return new(rows, counted.Count, choices.Count, counted, listed);
    }

    /// <summary>The row with the four list values of the definition; without a definition all four stay empty.</summary>
    internal static SectionListRow WithValues(SectionListRow row, ISectionDefinition? section, Presentation.ResultPresentationOptions options)
    {
        var model = section is null ? null : SectionPropertyModel.Of(section);
        var (y, z) = model?.ListAxes ?? default;
        string? Format(double? value, Presentation.QuantityKind kind) => value is { } v
            ? model!.IsGiven ? Presentation.QuantityFormatter.FormatInputNumber(v, options.Profile[kind], options) : Presentation.QuantityFormatter.FormatResultNumber(v, kind, options)
            : null;
        return row with
        {
            Iy = Format(y?.Inertia, Presentation.QuantityKind.SecondMomentOfArea), Wy = Format(y?.ModulusMin, Presentation.QuantityKind.SectionModulus),
            Iz = Format(z?.Inertia, Presentation.QuantityKind.SecondMomentOfArea), Wz = Format(z?.ModulusMin, Presentation.QuantityKind.SectionModulus)
        };
    }

    internal static IEnumerable<SectionChoice> Sort(List<SectionChoice> items, SectionListQuery query, Presentation.ResultPresentationOptions options)
    {
        if (query.Column == SectionListColumn.Name)
        {
            var ordered = items.Select((item, index) => (item, index));
            return (query.Descending
                ? ordered.OrderByDescending(p => p.item.Entry.Name, NaturalComparer.Instance)
                : ordered.OrderBy(p => p.item.Entry.Name, NaturalComparer.Instance)).ThenBy(p => p.index).Select(p => p.item);
        }
        double? Value(SectionChoice c)
        {
            var (y, z) = SectionPropertyModel.Of(c.Entry.Section).ListAxes;
            return query.Column switch
            {
                SectionListColumn.Iy => y?.Inertia, SectionListColumn.Wy => y?.ModulusMin,
                SectionListColumn.Iz => z?.Inertia, _ => z?.ModulusMin
            };
        }
        var keyed = items.Select((item, index) => (item, index, value: Value(item))).ToList();
        var present = keyed.Where(p => p.value is not null);
        var sorted = query.Descending ? present.OrderByDescending(p => p.value).ThenBy(p => p.index) : present.OrderBy(p => p.value).ThenBy(p => p.index);
        return sorted.Concat(keyed.Where(p => p.value is null)).Select(p => p.item);
    }
}

/// <summary>Natural order: digit runs compare by numeric value (any length), the rest culture-aware and case-insensitive.</summary>
public sealed class NaturalComparer : IComparer<string>
{
    public static NaturalComparer Instance { get; } = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;
        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsAsciiDigit(x[i]) && char.IsAsciiDigit(y[j]))
            {
                int si = i, sj = j;
                while (i < x.Length && char.IsAsciiDigit(x[i])) i++;
                while (j < y.Length && char.IsAsciiDigit(y[j])) j++;
                var a = x.AsSpan(si, i - si).TrimStart('0');
                var b = y.AsSpan(sj, j - sj).TrimStart('0');
                if (a.Length != b.Length) return a.Length.CompareTo(b.Length);
                int c = a.SequenceCompareTo(b);
                if (c != 0) return c;
            }
            else
            {
                int si = i, sj = j;
                while (i < x.Length && !char.IsAsciiDigit(x[i])) i++;
                while (j < y.Length && !char.IsAsciiDigit(y[j])) j++;
                int c = string.Compare(x.AsSpan(si, i - si).ToString(), y.AsSpan(sj, j - sj).ToString(), StringComparison.CurrentCultureIgnoreCase);
                if (c != 0) return c;
            }
        }
        return (x.Length - i).CompareTo(y.Length - j);
    }
}
