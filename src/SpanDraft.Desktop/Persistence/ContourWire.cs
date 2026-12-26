using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;

namespace SpanDraft.Desktop.Persistence;

/// <summary>
/// The geometry of a contour section, the same in project files, section libraries and setup recovery. Coordinates are
/// metres in the shortest form that reads back to the same number, and nothing is derived, moved or rounded, so reading
/// gives exactly the definition that was written.
/// </summary>
public sealed record ContourGeometryWire
{
    public required ContourWire Outer { get; init; }
    /// <summary>Absent: the section has no holes.</summary>
    public ContourWire[]? Holes { get; init; }

    internal static ContourGeometryWire Write(ContourSectionDefinition section) => new()
    {
        Outer = ContourWire.Write(section.Geometry.OuterContour),
        Holes = section.Geometry.Holes.Count == 0 ? null : section.Geometry.Holes.Select(ContourWire.Write).ToArray()
    };

    /// <exception cref="ArgumentException">The data is incomplete or no valid section.</exception>
    internal ContourSectionDefinition Read() =>
        new(new SectionGeometry(ContourWire.Read(Outer), (Holes ?? []).Select(ContourWire.Read)));
}

/// <summary>A closed boundary: its first point and its elements, each of which starts where the one before it ends.</summary>
public sealed record ContourWire
{
    public required ContourPointWire Start { get; init; }
    [JsonConverter(typeof(ElementLines))]
    public required ContourElementWire[] Elements { get; init; }

    internal static ContourWire Write(SectionContour contour) => new()
    {
        Start = ContourPointWire.Write(contour.Segments[0].Start),
        Elements = contour.Segments.Select(ContourElementWire.Write).ToArray()
    };

    internal static SectionContour Read(ContourWire? contour)
    {
        if (contour?.Elements is not { } elements) throw new ArgumentException("A contour needs its elements.");
        var segments = new List<SectionSegment>(elements.Length);
        var start = contour.Start.Read();
        foreach (var element in elements)
        {
            var segment = (element ?? throw new ArgumentException("A contour element is missing.")).Read(start);
            segments.Add(segment);
            start = segment.End;
        }
        return new(segments);
    }
}

/// <summary>
/// Writes one element per line without indentation or spaces, because a contour can have thousands of them and white space
/// would be half of the file. Reading is that of the serializer, so the layout of a file never matters.
/// </summary>
internal sealed class ElementLines : JsonConverter<ContourElementWire[]>
{
    private static readonly ConditionalWeakTable<JsonSerializerOptions, JsonSerializerOptions> Compact = [];

    public override ContourElementWire[]? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize<ContourElementWire[]>(ref reader, options);

    public override void Write(Utf8JsonWriter writer, ContourElementWire[] value, JsonSerializerOptions options)
    {
        if (!writer.Options.Indented) { JsonSerializer.Serialize(writer, value, options); return; }
        var compact = Compact.GetValue(options, indented => new(indented) { WriteIndented = false });
        var lines = new ArrayBufferWriter<byte>();
        byte[] first = Encoding.UTF8.GetBytes(options.NewLine), next = Encoding.UTF8.GetBytes("," + options.NewLine);
        lines.Write("["u8);
        for (int i = 0; i < value.Length; i++)
        {
            lines.Write(i == 0 ? first : next);
            lines.Write(JsonSerializer.SerializeToUtf8Bytes(value[i], compact));
        }
        lines.Write("]"u8);
        writer.WriteRawValue(lines.WrittenSpan);
    }
}

/// <summary>A straight line to its end, or with a centre a circular arc. An arc that ends where it starts is a full circle.</summary>
public sealed record ContourElementWire
{
    private const string Clockwise = "clockwise", Counterclockwise = "counterclockwise", AtEnd = "end";

    public required ContourPointWire End { get; init; }
    public ContourPointWire? Center { get; init; }
    public string? Direction { get; init; }
    /// <summary>
    /// The end of an arc whose distance from the centre is its radius. Both distances can differ by rounding. Absent: the
    /// start, "end" for an arc that was reversed, for example by mirroring.
    /// </summary>
    public string? RadiusFrom { get; init; }

    internal static ContourElementWire Write(SectionSegment segment) => segment is not SectionArc arc
        ? new() { End = ContourPointWire.Write(segment.End) }
        : new()
        {
            End = ContourPointWire.Write(arc.End), Center = ContourPointWire.Write(arc.Center),
            Direction = arc.Direction == ArcDirection.Counterclockwise ? Counterclockwise : Clockwise,
            RadiusFrom = arc.RadiusAnchor == arc.Start ? null : AtEnd
        };

    internal SectionSegment Read(SectionPoint start)
    {
        var end = End.Read();
        if (Center is not { } center)
            return Direction is null && RadiusFrom is null ? new SectionLine(start, end)
                : throw new ArgumentException("A contour element with a direction or radius needs a centre.");
        bool counterclockwise = Direction switch
        {
            Counterclockwise => true, Clockwise => false, _ => throw new ArgumentException("Missing or unknown arc direction.")
        };
        return RadiusFrom switch
        {
            null => new SectionArc(center.Read(), start, end, Turn(counterclockwise)),
            AtEnd => new SectionArc(center.Read(), end, start, Turn(!counterclockwise)).Reversed(),
            _ => throw new ArgumentException("Unknown reference point of an arc radius.")
        };

        static ArcDirection Turn(bool counterclockwise) => counterclockwise ? ArcDirection.Counterclockwise : ArcDirection.Clockwise;
    }
}

/// <summary>A point as <c>[y, z]</c> on one line.</summary>
[JsonConverter(typeof(Converter))]
public readonly record struct ContourPointWire(double Y, double Z)
{
    internal static ContourPointWire Write(SectionPoint point) => new(point.Y.Meters, point.Z.Meters);
    internal SectionPoint Read() => SectionPoint.FromMeters(Y, Z);

    internal sealed class Converter : JsonConverter<ContourPointWire>
    {
        public override ContourPointWire Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("A contour point is an array of two numbers.");
            double y = Next(ref reader), z = Next(ref reader);
            return reader.Read() && reader.TokenType == JsonTokenType.EndArray ? new(y, z)
                : throw new JsonException("A contour point has exactly two numbers.");

            static double Next(ref Utf8JsonReader reader) => reader.Read() && reader.TokenType == JsonTokenType.Number
                && reader.GetDouble() is var value && double.IsFinite(value) ? value : throw new JsonException("A contour point needs two finite numbers.");
        }

        public override void Write(Utf8JsonWriter writer, ContourPointWire value, JsonSerializerOptions options) =>
            writer.WriteRawValue(string.Create(CultureInfo.InvariantCulture, $"[{value.Y:R},{(writer.Options.Indented ? " " : "")}{value.Z:R}]"));
    }
}
