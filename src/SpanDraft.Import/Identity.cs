using System.Collections.Immutable;

namespace SpanDraft.Import;

// All identifiers are local to the document read in the current import session.
public readonly record struct RawEntityId(int Value);
public readonly record struct RawBlockId(int Value);
public readonly record struct RawLayerId(int Value);
public readonly record struct RawLineTypeId(int Value);
public readonly record struct RawLayoutId(int Value);

public readonly record struct ImportInstance(RawEntityId Insert, int Row, int Column);
public enum ImportEndpoint { Start, End }

public readonly struct ImportEntityId : IEquatable<ImportEntityId>
{
    private readonly ImmutableArray<ImportInstance> path;

    public ImportEntityId(RawEntityId entity, ImmutableArray<ImportInstance> path = default, int? sourceSegment = null)
    {
        Entity = entity;
        this.path = path;
        SourceSegment = sourceSegment;
    }

    public RawEntityId Entity { get; }
    public ImmutableArray<ImportInstance> Path => path.IsDefault ? [] : path;
    public int? SourceSegment { get; }

    public bool Equals(ImportEntityId other) =>
        Entity == other.Entity && SourceSegment == other.SourceSegment && Path.AsSpan().SequenceEqual(other.Path.AsSpan());

    public override bool Equals(object? obj) => obj is ImportEntityId other && Equals(other);

    public override string ToString() =>
        $"Entity {Entity.Value}" + (Path.IsEmpty ? "" : $" / {string.Join(" / ", Path.Select(p => $"INSERT {p.Insert.Value}[{p.Row},{p.Column}]"))}") +
        (SourceSegment is { } segment ? $" / segment {segment}" : "");

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Entity);
        hash.Add(SourceSegment);
        foreach (var instance in Path)
            hash.Add(instance);
        return hash.ToHashCode();
    }

    public static bool operator ==(ImportEntityId left, ImportEntityId right) => left.Equals(right);
    public static bool operator !=(ImportEntityId left, ImportEntityId right) => !left.Equals(right);
}

public readonly record struct ImportEndpointId(ImportEntityId Segment, ImportEndpoint Endpoint);
