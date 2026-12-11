using SpanDraft.Core.Units;

namespace SpanDraft.Desktop.State;

/// <summary>
/// A user-defined entity whose name is reserved for self-weight. The positions are display information only.
/// </summary>
public sealed record ReservedNameConflict(Guid Id, AutoNameKind Kind, string Name, Length Start, Length? End,
    string? Suggestion);

/// <summary>Why a set of replacement names cannot be applied.</summary>
public enum ReplacementNameError { None, Empty, Reserved, TooLong, Duplicate }

/// <summary>
/// Finds user-defined names that the current naming policy reserves for self-weight, suggests replacements and applies
/// the confirmed replacements as one transaction. Only names change; identities, positions, values, counters and all
/// other project data are kept.
/// </summary>
public static class ReservedEntityNameResolution
{
    /// <summary>The conflicts in document order: supports, point loads, distributed loads, moment releases.</summary>
    public static IReadOnlyList<ReservedNameConflict> FindConflicts(EditorDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var found = new List<(Guid Id, AutoNameKind Kind, string Name, Length Start, Length? End)>();
        foreach (var s in document.Supports)
            if (EntityNaming.IsReserved(s.Name)) found.Add((s.Id, AutoNameKind.Support, s.Name, s.Position, null));
        foreach (var l in document.Loads)
            if (EntityNaming.IsReserved(l.Name))
                found.Add((l.Id, l is EditorPointMoment ? AutoNameKind.Moment : AutoNameKind.Force, l.Name, l.Position, null));
        foreach (var l in document.DistributedLoads)
            if (EntityNaming.IsReserved(l.Name))
                found.Add((l.Id, AutoNameKind.DistributedLoad, l.Name, l.StartPosition, l.EndPosition));
        foreach (var r in document.MomentReleases)
            if (EntityNaming.IsReserved(r.Name)) found.Add((r.Id, AutoNameKind.MomentRelease, r.Name, r.Position, null));
        if (found.Count == 0) return [];

        // Each suggestion occupies its name, so two conflicts of one kind never receive the same proposal.
        var occupied = document.NamedEntities.Select(e => e.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new List<ReservedNameConflict>(found.Count);
        foreach (var f in found)
        {
            string? suggestion = EntityNaming.Peek(document.NamingState, f.Kind, occupied)?.Name;
            if (suggestion is not null) occupied.Add(suggestion);
            result.Add(new(f.Id, f.Kind, f.Name, f.Start, f.End, suggestion));
        }
        return result.AsReadOnly();
    }

    /// <summary>
    /// Validates the complete proposed namespace. Returns one error per conflict, in conflict order; replacements are
    /// keyed by entity ID and trimmed. A missing replacement counts as empty.
    /// </summary>
    public static IReadOnlyList<ReplacementNameError> Validate(EditorDocument document,
        IReadOnlyList<ReservedNameConflict> conflicts, IReadOnlyDictionary<Guid, string?> replacements)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(conflicts);
        ArgumentNullException.ThrowIfNull(replacements);
        var affected = conflicts.Select(c => c.Id).ToHashSet();
        var unaffected = document.NamedEntities.Where(e => !affected.Contains(e.Id)).Select(e => e.Name.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = conflicts.Select(c => replacements.TryGetValue(c.Id, out var n) ? n?.Trim() ?? "" : "").ToArray();
        var counts = names.Where(n => n.Length > 0).GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        return Array.AsReadOnly(names.Select(n =>
            n.Length == 0 ? ReplacementNameError.Empty
            : EntityNaming.IsReserved(n) ? ReplacementNameError.Reserved
            : n.Length > EntityNaming.MaxAutoNameLength ? ReplacementNameError.TooLong
            : unaffected.Contains(n) || counts[n] > 1 ? ReplacementNameError.Duplicate
            : ReplacementNameError.None).ToArray());
    }

    /// <summary>
    /// Applies a confirmed mapping. Throws when the mapping does not name exactly the conflicting entities or when any
    /// replacement is invalid; the input state is never changed.
    /// </summary>
    public static ProjectState Apply(ProjectState state, IReadOnlyDictionary<Guid, string> replacements)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(replacements);
        var document = state.Document;
        var conflicts = FindConflicts(document);
        if (replacements.Count != conflicts.Count || conflicts.Any(c => !replacements.ContainsKey(c.Id)))
            throw new ArgumentException("The replacements must name exactly the conflicting entities.", nameof(replacements));
        var nullable = replacements.ToDictionary(p => p.Key, p => (string?)p.Value);
        if (Validate(document, conflicts, nullable).Any(e => e != ReplacementNameError.None))
            throw new ArgumentException("The replacement names are invalid.", nameof(replacements));

        string Name(Guid id, string name) => replacements.TryGetValue(id, out var n) ? n.Trim() : name;
        // One construction of the final document: consecutive With* calls would validate intermediate documents
        // whose names can collide (g1 -> G2 while g2 -> G1) although the final namespace is valid. Passing the
        // existing naming state keeps the counters; renaming creates no entity.
        var result = new EditorDocument(
            segments: document.Segments,
            supports: document.Supports.Select(s => s with { Name = Name(s.Id, s.Name) }),
            loads: document.Loads.Select(l => l switch
            {
                EditorPointForce f => (EditorPointLoad)(f with { Name = Name(f.Id, f.Name) }),
                EditorPointMoment m => m with { Name = Name(m.Id, m.Name) },
                _ => throw new InvalidOperationException("Unknown point load.")
            }),
            namingState: document.NamingState,
            distributedLoads: document.DistributedLoads.Select(l => l with { Name = Name(l.Id, l.Name) }),
            selfWeight: document.SelfWeight,
            momentReleases: document.MomentReleases.Select(r => r with { Name = Name(r.Id, r.Name) }),
            mechanics: document.Mechanics);
        if (result.NamedEntities.Any(e => EntityNaming.IsReserved(e.Name)))
            throw new InvalidOperationException("Reserved names remain after the resolution.");
        return state with { Document = result };
    }
}
