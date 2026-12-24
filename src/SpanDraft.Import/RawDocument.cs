using System.Collections.Immutable;

namespace SpanDraft.Import;

public enum RawPresence { Missing, Stored, Default, ReaderValue, Unavailable }

public readonly record struct RawField<T>(RawPresence Presence, T? Value = default)
{
    public bool HasValue => Presence is RawPresence.Stored or RawPresence.Default or RawPresence.ReaderValue;
    public static RawField<T> Stored(T value) => new(RawPresence.Stored, value);
    public static RawField<T> Default(T value) => new(RawPresence.Default, value);
    public static RawField<T> Read(T value) => new(RawPresence.ReaderValue, value);
    public static RawField<T> Unavailable => new(RawPresence.Unavailable);
}

public readonly record struct RawPoint(double X, double Y, double Z);
public readonly record struct RawVector(double X, double Y, double Z);
public readonly record struct RawPlanePoint(double X, double Y);
public enum RawFrame { Owner, Object, Clip, Unknown }
public readonly record struct RawLocation(RawPoint Point, RawFrame Frame);

public enum RawAngleUnit { Radians, Degrees, Unknown }
public readonly record struct RawAngle(double Value, RawAngleUnit Unit = RawAngleUnit.Radians);

public sealed record RawOrigin(
    string SourceType, RawField<ulong> Handle = default, RawField<ulong> OwnerHandle = default,
    long? SourcePosition = null);

public sealed record RawHeader(
    RawField<int> InsertionUnits, RawField<int> MeasurementUnits, RawField<int> LinearUnitFormat,
    RawField<double> LineTypeScale, RawField<int> PaperSpaceLineTypeScaling, RawField<int> ModelSpaceLineTypeScaling);

public sealed record RawCadDocument(
    CadEncoding Encoding, RawField<string> Version, RawHeader Header,
    ImmutableArray<RawLayer> Layers, ImmutableArray<RawLineType> LineTypes, ImmutableArray<RawLayout> Layouts,
    ImmutableArray<RawBlock> Blocks, ImmutableArray<RawEntity> Entities, ImmutableArray<CadDiagnostic> Diagnostics);

public enum RawBlockKind { Definition, ModelSpace, PaperSpace, DimensionPicture, Unassigned }

public sealed record RawBlock(
    RawBlockId Id, string Name, RawBlockKind Kind, RawOrigin Origin, RawField<RawPoint> BasePoint,
    int Flags, RawField<int> Units, RawField<bool> IsExplodable, RawField<bool> CanScale,
    bool IsDynamic, bool IsUnloaded, string? ExternalPath, RawLayoutId? Layout,
    ImmutableArray<RawEntityId> Entities);

public sealed record RawLayout(RawLayoutId Id, string Name, RawOrigin Origin, int TabOrder, int Flags, RawBlockId? Block);

public enum RawLineTypeMode { ByLayer, ByBlock, Explicit, Unresolved }

public sealed record RawLineTypeUse(RawLineTypeMode Mode, RawLineTypeId? Id, string? Name, double Scale);

public sealed record RawLayer(
    RawLayerId Id, string Name, RawOrigin Origin, int Flags, bool IsOn, bool Plot, RawLineTypeUse LineType);

public sealed record RawLineTypeSegment(double Length, int Flags, RawPlanePoint Offset, RawAngle Rotation, double Scale,
    int ShapeNumber, string? Text, string? Style);

public sealed record RawLineType(RawLineTypeId Id, string Name, RawOrigin Origin, string? Description,
    double PatternLength, ImmutableArray<RawLineTypeSegment> Segments);

public enum RawEntityRole { Drawing, InsertAttribute, AttributeDefinition, DimensionPicture }
public enum RawSupport { Extracted, Unsupported, Incomplete }
public enum RawReferenceStatus { Resolved, Missing, Ambiguous, External, Unsupported, Cyclic }

public sealed record RawBlockReference(
    RawReferenceStatus Status, RawBlockId? Target, string? Name, RawField<ulong> TargetHandle = default);

public sealed record RawEntity(
    RawEntityId Id, RawBlockId Block, RawEntityId? Parent, RawEntityRole Role,
    RawOrigin Origin, RawSupport Support, RawLayerId? Layer, string? LayerName, RawField<bool> IsInvisible,
    RawLineTypeUse LineType, RawGeometry Geometry, RawLocation? Location = null);
