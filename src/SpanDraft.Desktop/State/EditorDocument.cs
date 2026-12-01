using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Core.Validation;
using System.Globalization;
using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop.State;

/// <summary>The sole committed UI document. Input buffers are held separately.</summary>
public sealed record EditorDocument
{
    public EditorDocument(Length length, Material material, Section section,
        IEnumerable<EditorSupport>? supports = null, IEnumerable<EditorPointLoad>? loads = null, NamingState? namingState = null,
        IEnumerable<EditorDistributedLoad>? distributedLoads = null, string? sectionDisplayName = null,
        EditorSelfWeight? selfWeight = null)
        : this(length, material, section, SectionAxisDesignation.Y, supports, loads, namingState, distributedLoads, sectionDisplayName, selfWeight)
    {
    }

    public EditorDocument(Length length, Material material, ISectionDefinition section, SectionAxisDesignation bendingAxis,
        IEnumerable<EditorSupport>? supports = null, IEnumerable<EditorPointLoad>? loads = null, NamingState? namingState = null,
        IEnumerable<EditorDistributedLoad>? distributedLoads = null, string? sectionDisplayName = null,
        EditorSelfWeight? selfWeight = null)
        : this(length, [], [new EditorSegment(material, section, bendingAxis, sectionDisplayName)], supports, loads,
            namingState, distributedLoads, selfWeight)
    {
    }

    /// <summary>
    /// A beam of several segments given by their boundaries (the legacy shape). <paramref name="segmentBoundaries"/> are
    /// the positions between consecutive segments: strictly ascending and strictly inside the beam, so the segments
    /// tile it by construction. The segments' lengths follow from the boundaries.
    /// </summary>
    public EditorDocument(Length length, IEnumerable<Length> segmentBoundaries, IEnumerable<EditorSegment> segments,
        IEnumerable<EditorSupport>? supports = null, IEnumerable<EditorPointLoad>? loads = null, NamingState? namingState = null,
        IEnumerable<EditorDistributedLoad>? distributedLoads = null, EditorSelfWeight? selfWeight = null,
        IEnumerable<EditorMomentRelease>? momentReleases = null, BeamMechanics? mechanics = null)
        : this(SegmentsFromBoundaries(length, segmentBoundaries, segments), supports, loads, namingState, distributedLoads,
            selfWeight, momentReleases, mechanics)
    {
    }

    /// <summary>
    /// A beam as the ordered chain of its segments. Every segment has a positive length; the beam length is their
    /// sum and the boundaries are the running sums. Segments without an identity get one.
    /// <paramref name="mechanics"/> is the contract of the beam. Without it, axis-only chains are legacy planar and
    /// installed-only chains are global bending; a mixed chain needs the explicit contract.
    /// </summary>
    public EditorDocument(IEnumerable<EditorSegment> segments,
        IEnumerable<EditorSupport>? supports = null, IEnumerable<EditorPointLoad>? loads = null, NamingState? namingState = null,
        IEnumerable<EditorDistributedLoad>? distributedLoads = null, EditorSelfWeight? selfWeight = null,
        IEnumerable<EditorMomentRelease>? momentReleases = null, BeamMechanics? mechanics = null)
    {
        ArgumentNullException.ThrowIfNull(segments);
        _segments = NormalizeSegments(segments);
        Mechanics = mechanics ?? InferMechanics(_segments);
        if (!BendingCompatibility.Evaluate(Mechanics, Descriptions(_segments)).IsValid)
            throw new ArgumentException("The sections do not form a compatible beam.", nameof(segments));
        (_boundaries, _length) = Accumulate(_segments);
        _supports = Array.AsReadOnly((supports ?? []).ToArray());
        // Every spring is a support of its own; a translational and a rotational spring are joined only for Core.
        if (_supports.Any(s => s.Type == SupportType.Spring && s.Spring is { Translational: not null, Rotational: not null }))
            throw new ArgumentException("An editor spring support carries one spring.", nameof(supports));
        _loads = Array.AsReadOnly((loads ?? []).ToArray());
        _distributedLoads = Array.AsReadOnly((distributedLoads ?? []).ToArray());
        _momentReleases = Array.AsReadOnly((momentReleases ?? []).ToArray());
        SettlePositions();
        NamingState = namingState ?? new();
        SelfWeight = selfWeight;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entity in NamedEntities)
            if (!names.Add(EntityNaming.Normalize(entity.Name)))
                throw new ArgumentException("Entity names must be unique across the project.", nameof(supports));
    }

    // The synthesized record equality would compare the segment and entity arrays by reference.
    public bool Equals(EditorDocument? other) => other is not null && (ReferenceEquals(this, other)
        || ProjectState.DocumentContentEquals(this, other));

    public override int GetHashCode() => HashCode.Combine(Mechanics, Length, _segments.Length, _supports.Count, _loads.Count,
        _distributedLoads.Count, _momentReleases.Count);

    private static EditorSegment[] SegmentsFromBoundaries(Length length, IEnumerable<Length> segmentBoundaries,
        IEnumerable<EditorSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(segmentBoundaries);
        ArgumentNullException.ThrowIfNull(segments);
        var boundaryArray = segmentBoundaries.ToArray();
        var segmentArray = segments.ToArray();
        if (segmentArray.Length != boundaryArray.Length + 1 || segmentArray.Any(segment => segment is null))
            throw new ArgumentException("A document has one more segment than segment boundaries.", nameof(segments));
        double previous = 0;
        foreach (var boundary in boundaryArray)
        {
            if (!(boundary.Meters > previous) || !(boundary.Meters < length.Meters))
                throw new ArgumentException("Segment boundaries must ascend strictly inside the beam.", nameof(segmentBoundaries));
            previous = boundary.Meters;
        }
        double start = 0;
        var seen = new HashSet<Guid>();
        for (int i = 0; i < segmentArray.Length; i++)
        {
            double end = i < boundaryArray.Length ? boundaryArray[i].Meters : length.Meters;
            // The legacy shape may use one segment object for several segments; later copies become new segments.
            var id = segmentArray[i].Id != Guid.Empty && seen.Add(segmentArray[i].Id) ? segmentArray[i].Id : Guid.Empty;
            segmentArray[i] = segmentArray[i] with { Id = id, Length = Length.FromMeters(end - start) };
            start = end;
        }
        return segmentArray;
    }

    private static EditorSegment[] NormalizeSegments(IEnumerable<EditorSegment> segments)
    {
        var array = segments.ToArray();
        if (array.Length == 0 || array.Any(segment => segment is null))
            throw new ArgumentException("A beam has at least one segment.", nameof(segments));
        for (int i = 0; i < array.Length; i++)
        {
            // A lone segment may still have no extent (such a beam is rejected by the length checks of the editor,
            // as before); the segments of a chain must all have one.
            if (array.Length > 1 && !(array[i].Length.Meters > 0))
                throw new ArgumentException("Segment lengths must be positive.", nameof(segments));
        }
        var used = array.Where(segment => segment.Id != Guid.Empty).Select(segment => segment.Id).ToList();
        if (used.Distinct().Count() != used.Count)
            throw new ArgumentException("Segment identities must be unique.", nameof(segments));
        // Segments built without an identity get the next free deterministic one, so equal documents stay equal.
        int next = 1;
        for (int i = 0; i < array.Length; i++)
        {
            if (array[i].Id != Guid.Empty) continue;
            Guid id;
            do id = new Guid(next++, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0); while (used.Contains(id));
            used.Add(id);
            array[i] = array[i] with { Id = id };
        }
        return array;
    }

    // Only a homogeneous chain names its contract by itself.
    private static BeamMechanics InferMechanics(EditorSegment[] segments) =>
        segments.All(segment => segment.Bending is SegmentBending.PlanarAxis) ? BeamMechanics.LegacyPlanar
        : segments.All(segment => segment.Bending is SegmentBending.InstalledGeometry) ? BeamMechanics.GlobalBending
        : throw new ArgumentException("All segments of a beam must use the same bending mode.", nameof(segments));

    private static IEnumerable<SectionDescription> Descriptions(IEnumerable<EditorSegment> segments) =>
        segments.Select(segment => new SectionDescription(segment.Section, segment.Bending));

    internal static bool TryNextBoundary(double start, Length length, out double end)
    {
        end = LengthSums.Add(start, length.Meters);
        return double.IsFinite(end) && end > start;
    }

    // The running sums of the lengths: the boundaries between consecutive segments and the beam length.
    private static (Length[] Boundaries, Length Length) Accumulate(EditorSegment[] segments)
    {
        var boundaries = new Length[segments.Length - 1];
        double end = 0;
        for (int i = 0; i < segments.Length; i++)
        {
            if (!TryNextBoundary(end, segments[i].Length, out end) && segments.Length > 1)
                throw new ArgumentException("Segment boundaries must be finite and strictly increasing.", nameof(segments));
            if (i < boundaries.Length) boundaries[i] = Length.FromMeters(end);
        }
        return (boundaries, Length.FromMeters(end));
    }

    private readonly Length[] _boundaries;
    private readonly EditorSegment[] _segments;
    private readonly Length _length;

    /// <summary>
    /// The beam length, the sum of the segment lengths. Setting it resizes the last segment, but never to
    /// nothing; the length of a beam of several segments is otherwise changed through its segments.
    /// </summary>
    public Length Length
    {
        get => _length;
        init
        {
            double before = _boundaries.Length == 0 ? 0 : _boundaries[^1].Meters;
            if (!(value.Meters > before))
                throw new ArgumentException("The beam must extend beyond its last segment boundary.", nameof(Length));
            var segments = _segments.ToArray();
            segments[^1] = segments[^1] with { Length = Length.FromMeters(value.Meters - before) };
            _segments = segments;
            _length = value;
            SettlePositions();
        }
    }

    /// <summary>The positions between consecutive segments, strictly ascending inside the beam; empty for one segment.</summary>
    public IReadOnlyList<Length> SegmentBoundaries => Array.AsReadOnly(_boundaries);
    public IReadOnlyList<EditorSegment> Segments => Array.AsReadOnly(_segments);
    public bool HasSeveralSegments => _segments.Length > 1;

    public (Length Start, Length End) SegmentRange(int index)
    {
        if ((uint)index >= (uint)_segments.Length) throw new ArgumentOutOfRangeException(nameof(index));
        return (index == 0 ? default : _boundaries[index - 1], index == _segments.Length - 1 ? Length : _boundaries[index]);
    }

    /// <summary>The order of the segment with this identity, or -1.</summary>
    public int IndexOfSegment(Guid id) => Array.FindIndex(_segments, segment => segment.Id == id);

    /// <summary>
    /// The global x of a position: the distance itself from the beam start, the segment start plus the distance, or
    /// the segment end. Throws <see cref="ArgumentException"/> when the segment is missing or the distance exceeds it.
    /// </summary>
    public Length ResolvePosition(PositionRef reference) =>
        TryResolve(reference, out var position, out var conflict) ? position
            : throw new ArgumentException(conflict == GeometryConflictKind.SegmentMissing
                ? "The position refers to a segment that is not in the beam."
                : "The distance from the segment start exceeds the segment.", nameof(reference));

    /// <summary>Resolves a position against this chain of segments; false names the conflict.</summary>
    public bool TryResolve(PositionRef reference, out Length position, out GeometryConflictKind conflict)
    {
        ArgumentNullException.ThrowIfNull(reference);
        conflict = default;
        position = default;
        switch (reference)
        {
            case PositionRef.FromBeamStart beam:
                position = beam.Distance;
                return true;
            case PositionRef.FromSegmentStart from:
            {
                int index = IndexOfSegment(from.Segment);
                if (index < 0) { conflict = GeometryConflictKind.SegmentMissing; return false; }
                var (start, _) = SegmentRange(index);
                if (from.Offset.Meters > _segments[index].Length.Meters) { conflict = GeometryConflictKind.BeyondSegment; return false; }
                // The full length of the segment is its end itself; start + length can be an ulp beside it where the
                // beam length was set directly.
                position = from.Offset.Meters == _segments[index].Length.Meters
                    ? SegmentRange(index).End : Length.FromMeters(LengthSums.Add(start.Meters, from.Offset.Meters));
                return true;
            }
            case PositionRef.AtSegmentEnd end:
            {
                int index = IndexOfSegment(end.Segment);
                if (index < 0) { conflict = GeometryConflictKind.SegmentMissing; return false; }
                position = SegmentRange(index).End;
                return true;
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(reference));
        }
    }

    // Brings every cached global position in line with its reference. A fixed distance from the beam start is its
    // own truth and is never touched; a segment reference that cannot be resolved is a programming error here, the
    // checked operations below report it as a conflict before a document is built.
    private void SettlePositions()
    {
        Length Settle(Length current, PositionRef? reference) => reference switch
        {
            null => current,
            PositionRef.FromBeamStart beam => beam.Distance,
            _ => ResolvePosition(reference)
        };
        _supports = Array.AsReadOnly(_supports.Select(s => s.Reference is null ? s
            : s with { Position = Settle(s.Position, s.Reference), Reference = Canonical(s.Reference) }).ToArray());
        _loads = Array.AsReadOnly(_loads.Select(l => l.Reference is null ? l
            : l with { Position = Settle(l.Position, l.Reference), Reference = Canonical(l.Reference) }).ToArray());
        _momentReleases = Array.AsReadOnly(_momentReleases.Select(r => r.Reference is null ? r
            : r with { Position = Settle(r.Position, r.Reference), Reference = Canonical(r.Reference) }).ToArray());
        _distributedLoads = Array.AsReadOnly(_distributedLoads.Select(l => l.StartReference is null && l.EndReference is null ? l
            : l with
            {
                StartPosition = Settle(l.StartPosition, l.StartReference), StartReference = Canonical(l.StartReference),
                EndPosition = Settle(l.EndPosition, l.EndReference), EndReference = Canonical(l.EndReference)
            }).ToArray());
    }

    // A fixed distance from the beam start is stored as no reference, so equal positions are equal records.
    private static PositionRef? Canonical(PositionRef? reference) => reference is PositionRef.FromBeamStart ? null : reference;

    /// <summary>The index of the segment that contains x; a boundary belongs to the segment that starts there.</summary>
    public int SegmentIndexAt(Length position)
    {
        int index = 0;
        while (index < _boundaries.Length && _boundaries[index].Meters <= position.Meters) index++;
        return index;
    }

    // The single-segment view of the document: material, section, axis and display name of the one segment.
    // Reading them on a document with several segments is a programming error, never a silent first-segment fallback.
    private EditorSegment Only => _segments.Length == 1 ? _segments[0]
        : throw new InvalidOperationException("The document has several segments; read them from Segments.");

    public Material Material { get => Only.Material; init => _segments = [Only.WithMaterial(value)]; }
    public ISectionDefinition Section => Only.Section;
    public SectionAxisDesignation BendingAxis => Only.BendingAxis;

    /// <summary>The mechanical contract of the beam; kept by every change of the document.</summary>
    public BeamMechanics Mechanics { get; }

    /// <summary>Derived from <see cref="Mechanics"/>: installed geometry stands for global bending.</summary>
    public BendingMode BendingMode => Mechanics == BeamMechanics.GlobalBending ? BendingMode.InstalledGeometry : BendingMode.PlanarAxis;

    /// <summary>Null selects a generated name; explicit names are desktop metadata.</summary>
    public string? SectionDisplayName
    {
        get => Only.SectionDisplayName;
        init => _segments = [Only.WithSection(Only.Section, Only.Bending, value)];
    }
    private IReadOnlyList<EditorSupport> _supports = [];
    private IReadOnlyList<EditorPointLoad> _loads = [];
    private IReadOnlyList<EditorDistributedLoad> _distributedLoads = [];
    private IReadOnlyList<EditorMomentRelease> _momentReleases = [];

    /// <summary>The supports; every position is the resolved global x, see <see cref="EditorSupport.Reference"/>.</summary>
    public IReadOnlyList<EditorSupport> Supports => _supports;
    public IReadOnlyList<EditorPointLoad> Loads => _loads;
    public IReadOnlyList<EditorDistributedLoad> DistributedLoads => _distributedLoads;

    /// <summary>The internal moment releases (hinges), in creation order; empty for a beam without any.</summary>
    public IReadOnlyList<EditorMomentRelease> MomentReleases => _momentReleases;
    public NamingState NamingState { get; }
    public EditorSelfWeight? SelfWeight { get; init; }
    public IEnumerable<Guid> EntityIds => NamedEntities.Select(e => e.Id)
        .Concat(SelfWeight is { } weight ? [weight.Id] : []);
    /// <summary>
    /// Self-weight needs the density of every segment's material, and no entity may use the reserved name. For
    /// several segments the message names the first segment without a density.
    /// </summary>
    public string? SelfWeightActivationError
    {
        // Only the bare symbol conflicts physically. The numbered reservation (g1, g2, …) is an editor naming policy that
        // is enforced when a project is opened or restored, so historical files with such names stay readable.
        get => MissingDensityError
            ?? (NamedEntities.Any(e => StringComparer.OrdinalIgnoreCase.Equals(e.Name.Trim(), EditorSelfWeight.Symbol))
                ? Strings.SelfWeightNameConflict : null);
    }

    // The part of the activation error that depends on the segments, so that a change of the chain can check it alone.
    private string? MissingDensityError
    {
        get
        {
            int missing = Array.FindIndex(_segments, segment => segment.Material.Density is null);
            if (missing < 0) return null;
            return _segments.Length == 1 ? Strings.SelfWeightMissingDensity
                : string.Format(CultureInfo.CurrentCulture, Strings.SelfWeightMissingDensitySegment, missing + 1);
        }
    }

    /// <summary>The constant self-weight load of each segment over its own range, in segment order; empty when off.</summary>
    public IReadOnlyList<DistributedLoad> SelfWeightLoads
    {
        get
        {
            if (SelfWeight?.Enabled != true) return [];
            if (SelfWeightActivationError is { } error) throw new ArgumentException(error);
            return Array.AsReadOnly(_segments.Select((segment, index) =>
            {
                var (start, end) = SegmentRange(index);
                return DistributedLoad.FromSelfWeight(start, end, segment.Material.Density!.Value, segment.Section.Area);
            }).ToArray());
        }
    }

    /// <summary>The self-weight load of a document with exactly one segment; use <see cref="SelfWeightLoads"/> otherwise.</summary>
    public DistributedLoad? SelfWeightLoad => SelfWeightLoads is [var load] ? load
        : SelfWeightLoads.Count == 0 ? null : throw new InvalidOperationException("The document has several segments.");

    public IEnumerable<(Guid Id, string Name)> NamedEntities =>
        Supports.Select(s => (s.Id, s.Name)).Concat(Loads.Select(l => (l.Id, l.Name)))
            .Concat(DistributedLoads.Select(l => (l.Id, l.Name))).Concat(MomentReleases.Select(r => (r.Id, r.Name)));

    public EditorDocument WithSupports(IEnumerable<EditorSupport> supports, NamingState? namingState = null) =>
        new(_segments, supports, Loads, NextNamingState(namingState), DistributedLoads, SelfWeight, MomentReleases, Mechanics);

    public EditorDocument WithLoads(IEnumerable<EditorPointLoad> loads, NamingState? namingState = null) =>
        new(_segments, Supports, loads, NextNamingState(namingState), DistributedLoads, SelfWeight, MomentReleases, Mechanics);

    public EditorDocument WithDistributedLoads(IEnumerable<EditorDistributedLoad> loads, NamingState? namingState = null) =>
        new(_segments, Supports, Loads, NextNamingState(namingState), loads, SelfWeight, MomentReleases, Mechanics);

    public EditorDocument WithMomentReleases(IEnumerable<EditorMomentRelease> releases, NamingState? namingState = null) =>
        new(_segments, Supports, Loads, NextNamingState(namingState), DistributedLoads, SelfWeight, releases, Mechanics);

    /// <summary>
    /// The display name belongs to the section it was given for: it is kept for the same section and dropped for another
    /// one, which then gets a generated name.
    /// </summary>
    public EditorDocument WithSection(ISectionDefinition section, SectionAxisDesignation bendingAxis) =>
        WithSection(section, bendingAxis, ProjectState.SectionContentEquals(Section, section) ? SectionDisplayName : null);

    public EditorDocument WithSection(ISectionDefinition section, SectionAxisDesignation bendingAxis, string? sectionDisplayName) =>
        new([Only.WithSection(section, bendingAxis, sectionDisplayName)],
            Supports, Loads, NamingState, DistributedLoads, SelfWeight, MomentReleases, Mechanics);

    public EditorDocument WithBendingAxis(SectionAxisDesignation bendingAxis) => WithSection(Section, bendingAxis, SectionDisplayName);

    // ---- Checked changes of the segment chain ----
    // Each returns the changed document or a rejection. The beam really gains or loses geometry: positions that
    // refer to a later segment move with it, a fixed distance from the beam start stays where it is. Nothing is ever
    // corrected, limited, re-attached or deleted to make a change valid.

    /// <summary>
    /// Replaces the whole chain, with the identities, order and lengths of <paramref name="segments"/>.
    /// <paramref name="mechanics"/> is given only by the explicit upgrade of a legacy planar project to global bending;
    /// there is no way back. A coupled section next to a manual one rejects the change; any other representation that
    /// does not belong to the contract is a programming error.
    /// </summary>
    public GeometryChange WithSegmentChain(IEnumerable<EditorSegment> segments, BeamMechanics? mechanics = null)
    {
        var target = mechanics ?? Mechanics;
        if (Mechanics == BeamMechanics.GlobalBending && target != Mechanics)
            throw new ArgumentException("A global-bending beam does not become legacy planar.", nameof(mechanics));
        var chain = NormalizeSegments(segments);
        var issues = BendingCompatibility.Evaluate(target, Descriptions(chain)).Issues;
        if (issues.Count > 0 && issues.All(issue => issue.Reason == BendingIncompatibility.CoupledWithManual))
            return GeometryChange.IncompatibleBlocked(Strings.CoupledWithManualBlocked);
        var probe = new EditorDocument(chain, mechanics: target);
        var conflicts = new List<GeometryConflict>();
        void Check(Guid id, string name, PositionRef? reference, DistributedLoadEndpoint? role = null)
        {
            if (reference is null or PositionRef.FromBeamStart) return;
            if (!probe.TryResolve(reference, out _, out var kind)) conflicts.Add(new(id, name, kind, role));
        }
        foreach (var s in Supports) Check(s.Id, s.Name, s.Reference);
        foreach (var l in Loads) Check(l.Id, l.Name, l.Reference);
        foreach (var l in DistributedLoads)
        {
            Check(l.Id, l.Name, l.StartReference, DistributedLoadEndpoint.Start);
            Check(l.Id, l.Name, l.EndReference, DistributedLoadEndpoint.End);
        }
        foreach (var r in MomentReleases) Check(r.Id, r.Name, r.Reference);
        if (conflicts.Count > 0)
        {
            // The elements that do resolve are checked too: one attempt names everything that stands in the way.
            var unresolved = conflicts.Select(c => c.EntityId).ToHashSet();
            conflicts.AddRange(Without(chain, unresolved, target).PositionRuleConflicts());
            return GeometryChange.Blocked(conflicts);
        }

        var changed = new EditorDocument(chain, Supports, Loads, NamingState, DistributedLoads, SelfWeight, MomentReleases, target);
        var broken = changed.PositionRuleConflicts();
        if (broken.Count > 0) return GeometryChange.Blocked(broken);
        // A document with the self-weight on must be able to build its beam model: every segment needs a density.
        return SelfWeight?.Enabled == true && changed.MissingDensityError is { } densityError
            ? GeometryChange.SelfWeightBlocked(densityError) : GeometryChange.Accepted(changed);
    }

    /// <summary>Inserts a new segment so that it gets this place in the chain; 0 is in front of the first segment.</summary>
    public GeometryChange InsertSegment(int index, EditorSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        if ((uint)index > (uint)_segments.Length) throw new ArgumentOutOfRangeException(nameof(index));
        if (!(segment.Length.Meters > 0)) throw new ArgumentException("A new segment needs a length.", nameof(segment));
        var chain = _segments.ToList();
        chain.Insert(index, segment.Id == Guid.Empty ? segment with { Id = Guid.NewGuid() } : segment);
        return WithSegmentChain(chain);
    }

    /// <summary>Appends a new segment behind the last one.</summary>
    public GeometryChange AddSegment(EditorSegment segment) => InsertSegment(_segments.Length, segment);

    /// <summary>Inserts the copy of a segment, with a new identity, directly after the original.</summary>
    public GeometryChange DuplicateSegment(Guid id)
    {
        int index = IndexOfSegment(id);
        return index < 0 ? GeometryChange.Rejected(GeometryRejection.UnknownSegment)
            : InsertSegment(index + 1, _segments[index] with { Id = Guid.NewGuid() });
    }

    /// <summary>Removes a segment; the last remaining segment cannot be removed.</summary>
    public GeometryChange RemoveSegment(Guid id)
    {
        int index = IndexOfSegment(id);
        if (index < 0) return GeometryChange.Rejected(GeometryRejection.UnknownSegment);
        if (_segments.Length == 1) return GeometryChange.Rejected(GeometryRejection.LastSegment);
        return WithSegmentChain(_segments.Where((_, i) => i != index));
    }

    /// <summary>
    /// Removes a segment together with every element that would become invalid by it. Only for an explicit request:
    /// no other change of the geometry deletes anything.
    /// </summary>
    public GeometryChange RemoveSegmentWithBlockers(Guid id)
    {
        var change = RemoveSegment(id);
        return change.Rejection != GeometryRejection.Conflicts ? change
            : Without(_segments, change.Conflicts.Select(c => c.EntityId).ToHashSet(), Mechanics).RemoveSegment(id);
    }

    /// <summary>Gives a segment another length; everything behind it moves by the difference.</summary>
    public GeometryChange ResizeSegment(Guid id, Length length)
    {
        int index = IndexOfSegment(id);
        if (index < 0) return GeometryChange.Rejected(GeometryRejection.UnknownSegment);
        if (!(length.Meters > 0)) throw new ArgumentException("A segment needs a length.", nameof(length));
        var chain = _segments.ToArray();
        chain[index] = chain[index] with { Length = length };
        return WithSegmentChain(chain);
    }

    /// <summary>
    /// The elements whose resolved positions break a position rule: outside the beam, a line load that no longer
    /// has a positive extent, coincident desktop supports, and the exact coincidence rules of the Core validator.
    /// The self-weight is not a position and is left out; a beam without supports is not an error here.
    /// </summary>
    private IReadOnlyList<GeometryConflict> PositionRuleConflicts()
    {
        var conflicts = new List<GeometryConflict>();
        foreach (var l in DistributedLoads)
            if (!(l.StartPosition.Meters < l.EndPosition.Meters))
                conflicts.Add(new(l.Id, l.Name, GeometryConflictKind.RuleViolation, DistributedLoadEndpoint.End));
        if (conflicts.Count > 0)
        {
            // Such a load has no beam model; everything else is still checked.
            var degenerate = conflicts.Select(c => c.EntityId).ToHashSet();
            conflicts.AddRange(Without(_segments, degenerate, Mechanics).PositionRuleConflicts());
            return conflicts;
        }

        // Several supports share a station only as one translational and one rotational spring; the rest is for Core.
        foreach (var support in SupportStations.Violations(Supports))
            conflicts.Add(new(support.Id, support.Name, GeometryConflictKind.RuleViolation));

        var pointLoads = Loads.Count;
        var core = SupportStations.ToCore(Supports);
        foreach (var error in BeamModelValidator.Validate(ToBeamModel(includeSelfWeight: false, core)))
        {
            if (error.Code == ValidationErrorCode.MissingSupports) continue;
            var match = System.Text.RegularExpressions.Regex.Match(error.Path ?? "", @"^(Supports|Loads|MomentReleases)\[(\d+)\]");
            if (!match.Success) continue;
            int i = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            if (match.Groups[1].Value == "Supports")
            {
                // A Core support may stand for two editor supports: both are the conflict.
                foreach (var id in core[i].EditorIds)
                {
                    var editorSupport = Supports.First(x => x.Id == id);
                    if (!conflicts.Any(c => c.EntityId == id)) conflicts.Add(new(id, editorSupport.Name, GeometryConflictKind.RuleViolation));
                }
                continue;
            }
            (Guid Id, string Name)? entity = match.Groups[1].Value switch
            {
                "MomentReleases" => (MomentReleases[i].Id, MomentReleases[i].Name),
                _ when i < pointLoads => (Loads[i].Id, Loads[i].Name),
                _ when i - pointLoads < DistributedLoads.Count => (DistributedLoads[i - pointLoads].Id, DistributedLoads[i - pointLoads].Name),
                _ => null
            };
            if (entity is { } e && !conflicts.Any(c => c.EntityId == e.Id))
                conflicts.Add(new(e.Id, e.Name, GeometryConflictKind.RuleViolation));
        }
        return conflicts;
    }

    /// <summary>The same beam without some elements.</summary>
    private EditorDocument Without(IEnumerable<EditorSegment> chain, HashSet<Guid> excluded, BeamMechanics mechanics) =>
        new(chain, Supports.Where(x => !excluded.Contains(x.Id)), Loads.Where(x => !excluded.Contains(x.Id)), NamingState,
            DistributedLoads.Where(x => !excluded.Contains(x.Id)), SelfWeight,
            MomentReleases.Where(x => !excluded.Contains(x.Id)), mechanics);

    private NamingState NextNamingState(NamingState? requested)
    {
        var next = requested ?? NamingState;
        if (!next.IsNotBehind(NamingState))
            throw new ArgumentException("Project naming counters cannot move backwards.", nameof(requested));
        return next;
    }

    public BeamModel ToBeamModel() => ToBeamModel(includeSelfWeight: true);

    private BeamModel ToBeamModel(bool includeSelfWeight, IReadOnlyList<SupportStations.CoreSupport>? core = null) => new(Mechanics, Length, _segments.Select((segment, index) =>
        {
            var (start, end) = SegmentRange(index);
            return new BeamSegment(start, end, segment.Material, segment.Section, segment.Bending);
        }),
        (core ?? SupportStations.ToCore(Supports)).Select(c => c.Support),
        Loads.Select(l => l.ToCore()).Concat(DistributedLoads.Select(l => l.ToCore()))
            .Concat(includeSelfWeight ? SelfWeightLoads : []), MomentReleases.Select(r => r.ToCore()));
}
