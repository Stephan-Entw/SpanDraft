using System.Collections.Immutable;

namespace SpanDraft.Import;

public abstract record RawGeometry
{
    private protected RawGeometry() { }
}

public sealed record RawLine(RawPoint Start, RawPoint End, RawVector Normal, double Thickness) : RawGeometry;
public sealed record RawArc(RawPoint Center, double Radius, RawAngle Start, RawAngle End, RawVector Normal, double Thickness) : RawGeometry
{
    internal (double Start, double End)? DxfDegrees { get; init; }
}
public sealed record RawCircle(RawPoint Center, double Radius, RawVector Normal, double Thickness) : RawGeometry;
public sealed record RawEllipse(RawPoint Center, RawVector MajorAxis, double Ratio, double StartParameter,
    double EndParameter, RawVector Normal, RawField<double> Thickness) : RawGeometry;

public enum RawPolylineKind { Lightweight, TwoDimensional, ThreeDimensional, PolygonMesh, PolyfaceMesh }

public sealed record RawVertex(RawPoint Point, RawOrigin? Origin, int Flags, RawField<int> Identifier,
    RawField<double> Bulge, RawField<double> StartWidth, RawField<double> EndWidth, RawField<RawAngle> Tangent);

public readonly record struct RawFace(RawOrigin Origin, short First, short Second, short Third, short Fourth);
public readonly record struct RawPolygonMesh(int MCount, int NCount, int MSmoothDensity, int NSmoothDensity);

public sealed record RawPolyline(
    RawPolylineKind Kind, RawFrame Frame, int Flags, RawField<double> Elevation, RawField<RawVector> Normal,
    RawField<double> Thickness, RawField<double> StartWidth, RawField<double> EndWidth, RawField<double> ConstantWidth,
    RawField<int> SmoothSurface, ImmutableArray<RawVertex> Vertices, ImmutableArray<RawFace> Faces,
    RawPolygonMesh? PolygonMesh, bool OrderReliable = true) : RawGeometry;

public sealed record RawSpline(
    int Degree, RawField<int> Flags, RawField<int> AdditionalFlags, RawField<int> KnotParameterization,
    RawField<RawVector> Normal, ImmutableArray<RawPoint> ControlPoints, ImmutableArray<RawPoint> FitPoints,
    ImmutableArray<double> Knots, RawField<ImmutableArray<double>> Weights, RawField<RawVector> StartTangent,
    RawField<RawVector> EndTangent, RawField<double> KnotTolerance, RawField<double> ControlPointTolerance,
    RawField<double> FitTolerance) : RawGeometry;

public sealed record RawClip(
    ImmutableArray<RawPlanePoint> Boundary, RawPoint Origin, RawVector Normal, bool DisplayBoundary,
    bool ClipFrontPlane, bool ClipBackPlane, RawField<double> FrontDistance, RawField<double> BackDistance,
    RawField<ImmutableArray<double>> InverseOriginalTransform, RawField<ImmutableArray<double>> BoundaryTransform,
    RawField<bool> IsInverted, ImmutableArray<RawPoint> InvertedClip = default,
    ImmutableArray<RawPoint> InvertedClipComparison = default);

public enum RawClipRole { ExtensionDictionary, FilterDictionary, SpatialFilter }

public sealed record RawClipDependency(RawClipRole Role, RawField<ulong> ParentHandle,
    RawField<ulong> TargetHandle, RawReferenceStatus Status);

public sealed record RawInsert(
    RawBlockReference Reference, RawPoint InsertionPoint, RawAngle Rotation, RawVector Scale, RawVector Normal,
    int Rows, int Columns, double RowSpacing, double ColumnSpacing, ImmutableArray<RawEntityId> Attributes,
    RawField<RawClip> Clip) : RawGeometry
{
    public ImmutableArray<RawClipDependency> ClipDependencies { get; init; } = [];
}

public sealed record RawAttribute(string? Tag, string? Text, int Flags, bool IsLocked, RawPoint InsertionPoint,
    RawPoint AlignmentPoint, RawVector Normal, RawAngle Rotation, string? Prompt, string? MultilineText) : RawGeometry;

public enum RawDimensionKind { Linear, Aligned, AngularTwoLine, AngularThreePoint, Radius, Diameter, Ordinate, ArcLength, Unknown }
public enum RawDimensionPointRole { First, Second, Vertex, DimensionArc, Center, LeaderFirst, LeaderSecond, Feature, LeaderEndpoint }

public readonly record struct RawDimensionPoint(RawDimensionPointRole Role, RawLocation Location);

public sealed record RawDimensionStyle(string? Name, RawField<double> LinearFactor, RawField<double> Scale,
    RawField<int> LinearUnitFormat, RawField<double> Rounding, RawField<double> AlternateFactor,
    bool HasOverrides);

public sealed record RawDimension(
    RawDimensionKind Kind, int Flags, RawPoint DefinitionPoint, RawPoint TextPoint, RawPoint CloneInsertionPoint,
    RawVector Normal, ImmutableArray<RawDimensionPoint> ReferencePoints, RawField<string> TextOverride,
    RawField<double> StoredMeasurement, RawDimensionStyle Style, RawBlockReference? Picture,
    RawField<RawAngle> Rotation, RawField<RawAngle> ExtensionRotation, RawAngle TextRotation,
    RawAngle HorizontalDirection, RawField<RawAngle> Start, RawField<RawAngle> End, RawField<double> LeaderLength) : RawGeometry;

public abstract record RawHatchEdge
{
    private protected RawHatchEdge() { }
}

public sealed record RawHatchLine(RawPlanePoint Start, RawPlanePoint End) : RawHatchEdge;
public sealed record RawHatchArc(RawPlanePoint Center, double Radius, RawAngle Start, RawAngle End, bool CounterClockwise) : RawHatchEdge;
public sealed record RawHatchEllipse(RawPlanePoint Center, RawPlanePoint MajorAxis, double Ratio,
    RawAngle Start, RawAngle End, bool CounterClockwise) : RawHatchEdge;
public readonly record struct RawHatchVertex(RawPlanePoint Point, double Bulge);
public sealed record RawHatchPolyline(bool Closed, ImmutableArray<RawHatchVertex> Vertices) : RawHatchEdge;
public sealed record RawHatchSpline(
    int Degree, bool Periodic, bool Rational, ImmutableArray<RawPlanePoint> ControlPoints,
    ImmutableArray<double> Knots, ImmutableArray<double> Weights, ImmutableArray<RawPlanePoint> FitPoints,
    RawField<RawPlanePoint> StartTangent, RawField<RawPlanePoint> EndTangent) : RawHatchEdge;
public sealed record RawHatchUnknownEdge(string SourceType) : RawHatchEdge;

public sealed record RawHatchPath(int Flags, ImmutableArray<RawHatchEdge> Edges, ImmutableArray<RawEntityId> Sources);
public sealed record RawHatch(double Elevation, RawVector Normal, bool Associative, bool Solid, int Style,
    ImmutableArray<RawHatchPath> Paths) : RawGeometry;

public sealed record RawViewport(ImmutableArray<RawLayerId> FrozenLayers) : RawGeometry;
public sealed record RawUnsupported(string SourceType) : RawGeometry
{
    internal bool IdentifiedSolid { get; init; }
}
