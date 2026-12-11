using SpanDraft.Core.Units;

namespace SpanDraft.Desktop.State;

/// <summary>
/// A user-defined entity whose identifier no longer meets the naming contract: it is reserved for self-weight, longer
/// than <see cref="EntityNaming.MaxNameLength"/>, or both. The positions are display information only.
/// </summary>
public sealed record EntityNameConflict(Guid Id, AutoNameKind Kind, string Name, Length Start, Length? End,
    string? Suggestion, bool IsReserved, bool IsTooLong, string? Note)
{
    /// <summary>
    /// True when the complete previous identifier is kept in the note: a long identifier carries engineering text.
    /// Short reserved identifiers such as g1 are only replaced.
    /// </summary>
    public bool TransfersNameToNote => IsTooLong;
}

/// <summary>Why a set of replacement names cannot be applied.</summary>
public enum ReplacementNameError { None, Empty, Reserved, TooLong, Duplicate }

/// <summary>
/// Finds user-defined identifiers that the current naming contract no longer accepts, suggests replacements and
/// applies the confirmed replacements as one transaction. Long identifiers are kept losslessly in the entity's note;
/// identities, positions, values, counters and all other project data are kept.
/// </summary>
public static class EntityNameResolution
{
    /// <summary>
    /// One conflict per affected entity in document order: supports, point loads, distributed loads, moment releases.
    /// </summary>
    public static IReadOnlyList<EntityNameConflict> FindConflicts(EditorDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var found = new List<(Guid Id, AutoNameKind Kind, string Name, Length Start, Length? End, string? Note)>();
        foreach (var s in document.Supports)
            if (EntityNaming.RequiresNameResolution(s.Name))
                found.Add((s.Id, AutoNameKind.Support, s.Name, s.Position, null, s.Note));
        foreach (var l in document.Loads)
            if (EntityNaming.RequiresNameResolution(l.Name))
                found.Add((l.Id, l is EditorPointMoment ? AutoNameKind.Moment : AutoNameKind.Force, l.Name, l.Position,
                    null, l.Note));
        foreach (var l in document.DistributedLoads)
            if (EntityNaming.RequiresNameResolution(l.Name))
                found.Add((l.Id, AutoNameKind.DistributedLoad, l.Name, l.StartPosition, l.EndPosition, l.Note));
        foreach (var r in document.MomentReleases)
            if (EntityNaming.RequiresNameResolution(r.Name))
                found.Add((r.Id, AutoNameKind.MomentRelease, r.Name, r.Position, null, r.Note));
        if (found.Count == 0) return [];

        // Each suggestion occupies its name, so two conflicts of one kind never receive the same proposal.
        var occupied = document.NamedEntities.Select(e => e.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new List<EntityNameConflict>(found.Count);
        foreach (var f in found)
        {
            string? suggestion = EntityNaming.Peek(document.NamingState, f.Kind, occupied)?.Name;
            if (suggestion is not null) occupied.Add(suggestion);
            result.Add(new(f.Id, f.Kind, f.Name, f.Start, f.End, suggestion, EntityNaming.IsReserved(f.Name),
                f.Name.Trim().Length > EntityNaming.MaxNameLength, f.Note));
        }
        return result.AsReadOnly();
    }

    /// <summary>
    /// Validates the complete proposed namespace. Returns one error per conflict, in conflict order; replacements are
    /// keyed by entity ID and trimmed. A missing replacement counts as empty.
    /// </summary>
    public static IReadOnlyList<ReplacementNameError> Validate(EditorDocument document,
        IReadOnlyList<EntityNameConflict> conflicts, IReadOnlyDictionary<Guid, string?> replacements)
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
            : n.Length > EntityNaming.MaxNameLength ? ReplacementNameError.TooLong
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
        // The note follows the entity ID; a long previous identifier is appended as its own paragraph, unshortened.
        var transfers = conflicts.Where(c => c.TransfersNameToNote).ToDictionary(c => c.Id, c => c.Name);
        string? Note(Guid id, string? note) =>
            transfers.TryGetValue(id, out var previous) ? EntityNote.Append(note, previous) : note;
        // One construction of the final document: consecutive With* calls would validate intermediate documents
        // whose names can collide (g1 -> G2 while g2 -> G1) although the final namespace is valid. Passing the
        // existing naming state keeps the counters; renaming creates no entity.
        var result = new EditorDocument(
            segments: document.Segments,
            supports: document.Supports.Select(s => s with { Name = Name(s.Id, s.Name), Note = Note(s.Id, s.Note) }),
            loads: document.Loads.Select(l => l switch
            {
                EditorPointForce f => (EditorPointLoad)(f with { Name = Name(f.Id, f.Name), Note = Note(f.Id, f.Note) }),
                EditorPointMoment m => m with { Name = Name(m.Id, m.Name), Note = Note(m.Id, m.Note) },
                _ => throw new InvalidOperationException("Unknown point load.")
            }),
            namingState: document.NamingState,
            distributedLoads: document.DistributedLoads.Select(l => l with { Name = Name(l.Id, l.Name), Note = Note(l.Id, l.Note) }),
            selfWeight: document.SelfWeight,
            momentReleases: document.MomentReleases.Select(r => r with { Name = Name(r.Id, r.Name), Note = Note(r.Id, r.Note) }),
            mechanics: document.Mechanics);
        if (result.NamedEntities.Any(e => EntityNaming.RequiresNameResolution(e.Name)))
            throw new InvalidOperationException("Unresolved names remain after the resolution.");
        return state with { Document = result };
    }
}
