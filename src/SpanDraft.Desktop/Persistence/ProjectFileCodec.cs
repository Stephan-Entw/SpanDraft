using System.Text.Json;
using System.Text.Json.Serialization;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Core.Validation;
using SpanDraft.Desktop.State;

namespace SpanDraft.Desktop.Persistence;

/// <param name="isNewerVersion">The file names a format version newer than this application reads.</param>
public sealed class ProjectFormatException(string message, Exception? inner = null, bool isNewerVersion = false) : Exception(message, inner)
{
    public bool IsNewerVersion { get; } = isNewerVersion;
}

public static class ProjectFileCodec
{
    public const string Format = "SpanDraft.Project";
    public const int Version = 11;
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        // Fixed line breaks: the same project gives the same bytes on every platform (committed examples are compared byte for byte).
        NewLine = "\n",
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false
    };

    public static byte[] Serialize(ProjectState state) => JsonSerializer.SerializeToUtf8Bytes(ToDto(state), JsonOptions);

    public static ProjectState Deserialize(ReadOnlySpan<byte> json)
    {
        try
        {
            var (root, number) = ReadHeader(json);
            return number switch
            {
                >= 1 and <= 7 => MigrateToCurrent(ReadHistorical(root, number)),
                8 => FromDto(root.Deserialize<ProjectFileV8>(JsonOptions)!),
                9 => FromDto(root.Deserialize<ProjectFileV9>(JsonOptions)!),
                10 => FromDto(root.Deserialize<ProjectFileV10>(JsonOptions)!),
                11 => FromDto(root.Deserialize<ProjectFileV11>(JsonOptions)!),
                _ => throw new ProjectFormatException("Unsupported project format version.", isNewerVersion: number > Version)
            };
        }
        catch (Exception e) when (e is JsonException or ArgumentException or OverflowException)
        {
            throw new ProjectFormatException("Invalid project data: " + e.Message, e);
        }
    }

    internal static ProjectState ReadHistorical(ReadOnlySpan<byte> json)
    {
        var (root, version) = ReadHeader(json);
        return ReadHistorical(root, version);
    }

    private static ProjectState ReadHistorical(JsonElement root, int version) => version switch
    {
        1 => ReadHistorical(ProjectFileV1Reader.Migrate(root.Deserialize<ProjectFileV1>(JsonOptions)!)),
        2 => ReadHistorical(root.Deserialize<ProjectFileV2>(JsonOptions)!),
        3 => ReadHistorical(root.Deserialize<ProjectFileV3>(JsonOptions)!),
        4 => ReadHistorical(root.Deserialize<ProjectFileV4>(JsonOptions)!),
        5 => ReadHistorical(root.Deserialize<ProjectFileV5>(JsonOptions)!),
        6 => ReadHistorical(root.Deserialize<ProjectFileV6>(JsonOptions)!),
        7 => ReadHistorical(root.Deserialize<ProjectFileV7>(JsonOptions)!),
        _ => throw new ProjectFormatException("Expected a historical project format.")
    };

    // The only place that reads JsonElement values by hand: invalid UTF-8 or a lone surrogate surfaces here as an
    // InvalidOperationException, while the serializer reports the same defect as a JsonException.
    private static (JsonElement Root, int Version) ReadHeader(ReadOnlySpan<byte> json)
    {
        try
        {
            var root = JsonElement.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
            if (root.ValueKind != JsonValueKind.Object)
                throw new ProjectFormatException("Project root must be an object.");
            if (!root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.String
                || format.GetString() != Format)
                throw new ProjectFormatException("Not a SpanDraft project.");
            if (!root.TryGetProperty("formatVersion", out var version) || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out var number))
                throw new ProjectFormatException("Missing or invalid project format version.");
            return (root, number);
        }
        catch (InvalidOperationException e)
        {
            throw new ProjectFormatException("Invalid project data: " + e.Message, e);
        }
    }

    public static ProjectState FromDto(ProjectFileV1 file) => FromDto(ProjectFileV1Reader.Migrate(file));

    public static ProjectFileV11 ToDto(ProjectState state)
    {
        if (state.Document.Supports.Any(s => s.Spring is { Translational: not null, Rotational: not null }))
            throw new ProjectFormatException("Translational and rotational springs must be separate support entities.");
        return ToDto(state, allowLegacy: false);
    }

    internal static byte[] SerializeRecovery(ProjectState state) =>
        JsonSerializer.SerializeToUtf8Bytes(ToDto(state, allowLegacy: true), JsonOptions);

    // Embedded in the recovery envelope as it is, without a detour through bytes.
    internal static JsonElement RecoveryElement(ProjectState state) =>
        JsonSerializer.SerializeToElement(ToDto(state, allowLegacy: true), JsonOptions);

    private static ProjectFileV11 ToDto(ProjectState state, bool allowLegacy)
    {
        if (state.Document.Mechanics != BeamMechanics.GlobalBending)
            state = MigrateToCurrent(state);
        var d = state.Document;
        if (!allowLegacy && d.Segments.Any(segment => segment.Material.StrengthType is null))
            throw new ProjectFormatException("The material strength type must be confirmed before saving.");
        if (d.SelfWeight?.Enabled == true && d.SelfWeightActivationError is { } error)
            throw new ProjectFormatException(error);
        var n = d.NamingState;
        return new()
        {
            Format = Format, FormatVersion = Version,
            Info = state.Info is { } info ? new() { CalculationTitle = info.CalculationTitle,
                ProjectTitle = info.ProjectTitle, Reference = info.Reference, Author = info.Author } : null,
            Document = new()
            {
                Length = d.Segments[0].Length.Meters, SegmentId = d.Segments[0].Id,
                BendingAxis = AxisToWire(d.Segments[0].Bending),
                Installation = InstallationToWire(d.Segments[0].Bending),
                SectionDisplayName = d.Segments[0].SectionDisplayName,
                Material = MaterialToDto(d.Segments[0].Material),
                Section = SectionToDto(d.Segments[0].Section),
                FurtherSegments = d.HasSeveralSegments ? d.Segments.Skip(1).Select(segment => new SegmentV8
                {
                    Id = segment.Id, Length = segment.Length.Meters, Material = MaterialToDto(segment.Material),
                    Section = SectionToDto(segment.Section), BendingAxis = AxisToWire(segment.Bending),
                    Installation = InstallationToWire(segment.Bending),
                    SectionDisplayName = segment.SectionDisplayName
                }).ToArray() : null,
                SelfWeight = d.SelfWeight is { } weight ? new() { Id = weight.Id, Enabled = weight.Enabled } : null,
                Supports = d.Supports.Select(s => new SupportV9 { Id = s.Id, Name = s.Name, Note = s.Note,
                    Type = s.Type switch { SupportType.Fixed => "fixed", SupportType.Pinned => "pinned",
                        SupportType.Roller => "roller", SupportType.Spring => "spring",
                        _ => throw new ProjectFormatException("Unknown support type.") },
                    Position = PositionToWire(s.Position, s.Reference), PositionRef = ReferenceToWire(s.Reference),
                    TranslationalStiffness = s.Spring?.Translational?.NewtonsPerMeter,
                    RotationalStiffness = s.Spring?.Rotational?.NewtonMetersPerRadian,
                    RigidTranslation = s.Spring?.RigidTranslation == true ? true : null }).ToArray(),
                PointLoads = d.Loads.Select(l => new PointLoadV9 { Id = l.Id, Name = l.Name, Note = l.Note,
                    Type = l.Kind switch { PointLoadKind.Force => "force", PointLoadKind.Moment => "moment",
                        _ => throw new ProjectFormatException("Unknown point load type.") },
                    Position = PositionToWire(l.Position, l.Reference), PositionRef = ReferenceToWire(l.Reference),
                    Value = l.Value }).ToArray(),
                DistributedLoads = d.DistributedLoads.Select(l => new DistributedLoadV9 { Id = l.Id, Name = l.Name, Note = l.Note,
                    StartPosition = PositionToWire(l.StartPosition, l.StartReference),
                    StartPositionRef = ReferenceToWire(l.StartReference),
                    EndPosition = PositionToWire(l.EndPosition, l.EndReference),
                    EndPositionRef = ReferenceToWire(l.EndReference),
                    StartIntensity = l.StartIntensity.NewtonsPerMeter, EndIntensity = l.EndIntensity.NewtonsPerMeter }).ToArray(),
                MomentReleases = d.MomentReleases.Count == 0 ? null : d.MomentReleases.Select(r => new MomentReleaseV9
                    { Id = r.Id, Name = r.Name, Note = r.Note, Position = PositionToWire(r.Position, r.Reference),
                        PositionRef = ReferenceToWire(r.Reference) }).ToArray(),
                NamingState = new() { NextSupportOrdinal = n.NextSupportOrdinal, NextForceNumber = n.NextForceNumber,
                    NextMomentNumber = n.NextMomentNumber, NextDistributedLoadNumber = n.NextDistributedLoadNumber,
                    NextMomentReleaseNumber = n.NextMomentReleaseNumber > 1 ? n.NextMomentReleaseNumber : null }
            },
            Presentation = new() { SelfWeightVisible = state.Presentation.SelfWeightVisible,
                AnnotationOffsets = state.Presentation.AnnotationOffsets.Select(o =>
                new OffsetV2 { EntityId = o.Key, Dx = o.Value.Dx, Dy = o.Value.Dy }).ToArray() }
        };
    }

    internal static BeamMechanics MechanicsFromWire(string? value) => value switch
    {
        "legacyPlanar" => BeamMechanics.LegacyPlanar,
        "globalBending" => BeamMechanics.GlobalBending,
        _ => throw new ProjectFormatException("Missing or unknown beam mechanics.")
    };

    // A segment's bending is written in exactly one form: the planar axis or the installation angle.
    internal static string? AxisToWire(SegmentBending bending) =>
        bending is SegmentBending.PlanarAxis planar ? SectionAxisWire.Write(planar.Axis) : null;

    // A position is written in exactly one form: the distance from the beam start, or the segment reference. A
    // referenced position stores no global x, which is derived and would be a second truth.
    private static double? PositionToWire(Length position, PositionRef? reference) =>
        reference is null ? position.Meters : null;

    private static PositionRefV5? ReferenceToWire(PositionRef? reference) => reference switch
    {
        null => null,
        PositionRef.FromSegmentStart from => new() { Segment = from.Segment, Offset = from.Offset.Meters },
        PositionRef.AtSegmentEnd end => new() { Segment = end.Segment, AtEnd = true },
        _ => throw new ProjectFormatException("Unknown position reference.")
    };

    // Exactly one of the plain distance and the segment reference. A referenced position gets its global x from the
    // document, so the placeholder it carries here is never read.
    private static (Length Position, PositionRef? Reference) PositionFromWire(double? position, PositionRefV5? reference, string field)
    {
        if (position is not null && reference is not null)
            throw new ProjectFormatException($"A position is given either as {field} or as a segment reference, not both.");
        if (reference is null) return (L(position, field), null);
        if (reference.Segment == Guid.Empty) throw new ProjectFormatException("A position reference needs a segment ID.");
        // atEnd is written only as true; an explicit false is a second spelling of "not at the end" next to an offset.
        if (reference.AtEnd == false || (reference.Offset is null) == (reference.AtEnd is null))
            throw new ProjectFormatException("A position reference has either an offset or atEnd, not both and not neither.");
        if (reference.Offset is not { } offset)
            return (default, new PositionRef.AtSegmentEnd(reference.Segment));
        // A negative distance would resolve into the previous segment while still naming this one.
        if (Number(offset, "offset") < 0)
            throw new ProjectFormatException("A position reference offset must not be negative.");
        return (default, new PositionRef.FromSegmentStart(reference.Segment, L(offset, "offset")));
    }

    internal static MaterialV2 MaterialToDto(Material material) => new()
    {
        Note = material.Note is { } note ? new() { Default = note.DefaultText,
            Translations = note.Translations.Count == 0 ? null : note.Translations.ToDictionary() } : null,
        Name = material.Name, YoungsModulus = material.YoungsModulus.Pascals,
        YieldStrength = material.YieldStrength.Pascals, StrengthType = MaterialStrengthWire.Write(material.StrengthType),
        Density = material.Density?.KilogramsPerCubicMeter,
        PoissonRatio = material.PoissonRatio?.Value,
        Category = MaterialCategoryWire.Write(material.Category), MaterialNumber = material.MaterialNumber,
        OtherStandards = material.OtherStandards.Count == 0 ? null : material.OtherStandards.ToArray()
    };

    internal static Material MaterialFromDto(MaterialV2 material) => MaterialStrengthWire.Read(
        Required(material.Name, "material.name"), Pressure.FromPascals(Number(material.YoungsModulus, "youngsModulus")),
        Pressure.FromPascals(Number(material.YieldStrength, "yieldStrength")), material.StrengthType,
        material.Density is { } rho ? MassDensity.FromKilogramsPerCubicMeter(Number(rho, "density")) : null,
        material.PoissonRatio is { } nu ? PoissonRatio.FromValue(Number(nu, "poissonRatio")) : null,
        material.Category is null ? MaterialCategory.Other : MaterialCategoryWire.Read(material.Category),
        material.MaterialNumber, material.OtherStandards,
        material.Note is { } note ? new MaterialNote(Required(note.Default, "note.default"), note.Translations) : null);

    internal static SectionV2 SectionToDto(ISectionDefinition section) =>
        SectionDefinitionCompatibility.Normalize(section) switch
        {
            RectangleSectionGeometry s => new RectangleSectionV2
            { Width = s.Width.Meters, Height = s.Height.Meters },
            RectangularHollowSectionGeometry s => new RectangularHollowSectionV2
            { Width = s.Width.Meters, Height = s.Height.Meters, WallThickness = s.WallThickness.Meters, OuterRadius = s.OuterRadius.Meters },
            CircleSectionGeometry s => new CircleSectionV2
            { Diameter = s.Diameter.Meters },
            CircularHollowSectionGeometry s => new CircularHollowSectionV2
            { OuterDiameter = s.OuterDiameter.Meters, WallThickness = s.WallThickness.Meters },
            ISectionGeometry s => new ISectionV2
            { Height = s.Height.Meters, Width = s.Width.Meters, WebThickness = s.WebThickness.Meters, FlangeThickness = s.FlangeThickness.Meters, Radius = s.Radius.Meters },
            USectionGeometry s => new USectionV2
            { Height = s.Height.Meters, Width = s.Width.Meters, WebThickness = s.WebThickness.Meters, FlangeThickness = s.FlangeThickness.Meters, Radius = s.Radius.Meters },
            TSectionGeometry s => new TSectionV2
            { Height = s.Height.Meters, Width = s.Width.Meters, WebThickness = s.WebThickness.Meters, FlangeThickness = s.FlangeThickness.Meters, Radius = s.Radius.Meters },
            AngleSectionGeometry s => new AngleSectionV2
            { Width = s.Width.Meters, Height = s.Height.Meters, Thickness = s.Thickness.Meters, InnerRadius = s.InnerRadius.Meters },
            ContourSectionDefinition s => new ContourSectionV11 { Geometry = ContourGeometryWire.Write(s) },
            ManualSectionDefinition s => new ManualSectionV2
            {
                Area = s.Area.SquareMeters,
                Axes = s.Axes.Select(a => new ManualAxisV2 { Designation = SectionAxisWire.Write(a.AxisDesignation),
                    SecondMomentOfArea = a.SecondMomentOfArea.MetersToTheFourth,
                    SectionModulus = a.PositiveSectionModulus.CubicMeters }).ToArray()
            },
            _ => throw new ProjectFormatException("Unknown section type.")
        };

    /// <param name="contours">Whether the version read can contain contours. No file of an earlier version was ever written with one.</param>
    internal static ISectionDefinition SectionFromDto(SectionV2 section, bool contours = false) => section switch
    {
        RectangleSectionV2 s => new RectangleSectionGeometry(L(s.Width, "width"), L(s.Height, "height")),
        RectangularHollowSectionV2 s => new RectangularHollowSectionGeometry(L(s.Width, "width"), L(s.Height, "height"), L(s.WallThickness, "wallThickness"), L(s.OuterRadius, "outerRadius")),
        CircleSectionV2 s => new CircleSectionGeometry(L(s.Diameter, "diameter")),
        CircularHollowSectionV2 s => new CircularHollowSectionGeometry(L(s.OuterDiameter, "outerDiameter"), L(s.WallThickness, "wallThickness")),
        ISectionV2 s => new ISectionGeometry(L(s.Height, "height"), L(s.Width, "width"), L(s.WebThickness, "webThickness"), L(s.FlangeThickness, "flangeThickness"), L(s.Radius, "radius")),
        USectionV2 s => new USectionGeometry(L(s.Height, "height"), L(s.Width, "width"), L(s.WebThickness, "webThickness"), L(s.FlangeThickness, "flangeThickness"), L(s.Radius, "radius")),
        TSectionV2 s => new TSectionGeometry(L(s.Height, "height"), L(s.Width, "width"), L(s.WebThickness, "webThickness"), L(s.FlangeThickness, "flangeThickness"), L(s.Radius, "radius")),
        AngleSectionV2 s => new AngleSectionGeometry(L(s.Width, "width"), L(s.Height, "height"), L(s.Thickness, "thickness"), L(s.InnerRadius, "innerRadius")),
        ContourSectionV11 s when contours => Required(s.Geometry, "geometry").Read(),
        ManualSectionV2 s => ManualFromDto(s),
        _ => throw new ProjectFormatException("Unknown section type.")
    };

    private static ManualSectionDefinition ManualFromDto(ManualSectionV2 section)
    {
        var axes = Required(section.Axes, "axes");
        if (axes.Length is < 1 or > 2) throw new ProjectFormatException("Manual sections require one or two axes.");
        ManualSectionAxis Map(ManualAxisV2 entry)
        {
            var a = Required(entry, "axis");
            return new(SectionAxisWire.Read(a.Designation),
                SecondMomentOfArea.FromMetersToTheFourth(Number(a.SecondMomentOfArea, "secondMomentOfArea")),
                SectionModulus.FromCubicMeters(Number(a.SectionModulus, "sectionModulus")));
        }
        return new(Area.FromSquareMeters(Number(section.Area, "area")), Map(axes[0]), axes.Length == 2 ? Map(axes[1]) : null);
    }

    public static ProjectState FromDto(ProjectFileV2 file) => MigrateToCurrent(ReadHistorical(file));

    internal static ProjectState ReadHistorical(ProjectFileV2 file)
    {
        try
        {
            Required(file, "project");
            if (file.Format != Format || file.FormatVersion != 2)
                throw new ProjectFormatException("Invalid V2 project format or version.");
            return MapValidated(ToV6(ToV5(Required(file.Document, "document"))), file.Presentation, BeamMechanics.LegacyPlanar);
        }
        catch (Exception e) when (e is ArgumentException or OverflowException)
        { throw new ProjectFormatException("Invalid project data: " + e.Message, e); }
    }

    public static ProjectState FromDto(ProjectFileV3 file) => MigrateToCurrent(ReadHistorical(file));

    private static ProjectState ReadHistorical(ProjectFileV3 file)
    {
        Required(file, "project");
        if (file.Format != Format || file.FormatVersion != 3)
            throw new ProjectFormatException("Invalid V3 project format or version.");
        if (file.Info is { } info && ProjectInfo.Optional(info.Author) is null)
            throw new ProjectFormatException("A non-empty V3 author is required.");
        return ReadHistorical(new ProjectFileV4
        {
            Format = file.Format, FormatVersion = 4,
            Document = file.Document, Presentation = file.Presentation,
            Info = file.Info is { } i ? new() { CalculationTitle = i.CalculationTitle,
                ProjectTitle = i.ProjectTitle, Reference = i.Reference, Author = i.Author } : null
        });
    }

    public static ProjectState FromDto(ProjectFileV4 file) => MigrateToCurrent(ReadHistorical(file));

    internal static ProjectState ReadHistorical(ProjectFileV4 file)
    {
        try
        {
            Required(file, "project");
            if (file.Format != Format || file.FormatVersion != 4)
                throw new ProjectFormatException("Invalid V4 project format or version.");
            var info = file.Info is { } i ? ProjectInfo.Historical(i.CalculationTitle, i.ProjectTitle, i.Reference, i.Author) : null;
            return MapValidated(ToV6(ToV5(Required(file.Document, "document"))), file.Presentation, BeamMechanics.LegacyPlanar) with { Info = info };
        }
        catch (Exception e) when (e is ArgumentException or OverflowException)
        { throw new ProjectFormatException("Invalid project data: " + e.Message, e); }
    }

    public static ProjectState FromDto(ProjectFileV5 file) => MigrateToCurrent(ReadHistorical(file));

    internal static ProjectState ReadHistorical(ProjectFileV5 file)
    {
        try
        {
            Required(file, "project");
            // Historical version 5, never the current Version constant.
            if (file.Format != Format || file.FormatVersion != 5)
                throw new ProjectFormatException("Invalid V5 project format or version.");
            var info = file.Info is { } i ? ProjectInfo.Historical(i.CalculationTitle, i.ProjectTitle, i.Reference, i.Author) : null;
            return MapValidated(ToV6(Required(file.Document, "document")), file.Presentation, BeamMechanics.LegacyPlanar) with { Info = info };
        }
        catch (Exception e) when (e is ArgumentException or OverflowException)
        { throw new ProjectFormatException("Invalid project data: " + e.Message, e); }
    }

    public static ProjectState FromDto(ProjectFileV6 file) => MigrateToCurrent(ReadHistorical(file));

    internal static ProjectState ReadHistorical(ProjectFileV6 file)
    {
        try
        {
            Required(file, "project");
            if (file.Format != Format || file.FormatVersion != 6)
                throw new ProjectFormatException("Invalid V6 project format or version.");
            var info = file.Info is { } i ? ProjectInfo.Historical(i.CalculationTitle, i.ProjectTitle, i.Reference, i.Author) : null;
            // V6 has no contract field: a homogeneous chain names it, a mixed chain stays invalid.
            return MapValidated(Required(file.Document, "document"), file.Presentation, mechanics: null) with { Info = info };
        }
        catch (Exception e) when (e is ArgumentException or OverflowException)
        { throw new ProjectFormatException("Invalid project data: " + e.Message, e); }
    }

    public static ProjectState FromDto(ProjectFileV7 file) => MigrateToCurrent(ReadHistorical(file));

    internal static ProjectState ReadHistorical(ProjectFileV7 file)
    {
        try
        {
            Required(file, "project");
            if (file.Format != Format || file.FormatVersion != 7)
                throw new ProjectFormatException("Invalid V7 project format or version.");
            var info = file.Info is { } i ? ProjectInfo.Historical(i.CalculationTitle, i.ProjectTitle, i.Reference, i.Author) : null;
            var document = Required(file.Document, "document");
            return MapValidated(document, file.Presentation, MechanicsFromWire(document.Mechanics)) with { Info = info };
        }
        catch (Exception e) when (e is ArgumentException or OverflowException)
        { throw new ProjectFormatException("Invalid project data: " + e.Message, e); }
    }

    public static ProjectState FromDto(ProjectFileV8 file)
    {
        try
        {
            Required(file, "project");
            if (file.Format != Format || file.FormatVersion != 8)
                throw new ProjectFormatException("Invalid V8 project format or version.");
            var d = Required(file.Document, "document");
            var segments = SegmentsFromV8Wire(d.Extensions, d.SegmentId, d.Length, d.Material, d.Section, d.BendingAxis,
                d.Installation, d.SectionDisplayName, d.FurtherSegments);
            return MapValidated(segments, d.Supports, d.PointLoads, d.NamingState, d.DistributedLoads, d.SelfWeight,
                d.MomentReleases, file.Presentation, BeamMechanics.GlobalBending) with { Info = InfoFromWire(file.Info) };
        }
        catch (Exception e) when (e is ArgumentException or OverflowException)
        { throw new ProjectFormatException("Invalid project data: " + e.Message, e); }
    }

    /// <summary>
    /// Reads the current format: the V8 contract plus optional entity notes. The entities are adapted to the shared
    /// mechanical mapping, and the notes are attached by entity ID.
    /// </summary>
    public static ProjectState FromDto(ProjectFileV9 file)
    {
        try
        {
            Required(file, "project");
            if (file.Format != Format || file.FormatVersion != 9)
                throw new ProjectFormatException("Invalid V9 project format or version.");
            return ReadDocument(file.Document, file.Presentation, InfoFromWire(file.Info));
        }
        catch (ArgumentException e) { throw new ProjectFormatException("Invalid project data: " + e.Message, e); }
    }

    public static ProjectState FromDto(ProjectFileV10 file)
    {
        Required(file, "project");
        if (file.Format != Format || file.FormatVersion != 10)
            throw new ProjectFormatException("Invalid V10 project format or version.");
        return ReadDocument(file.Document, file.Presentation, InfoFromWire(file.Info));
    }

    public static ProjectState FromDto(ProjectFileV11 file)
    {
        Required(file, "project");
        if (file.Format != Format || file.FormatVersion != 11)
            throw new ProjectFormatException("Invalid V11 project format or version.");
        return ReadDocument(file.Document, file.Presentation, InfoFromWire(file.Info), contours: true);
    }

    private static ProjectInfo? InfoFromWire(ProjectInfoV10? info) =>
        info is { } i ? new ProjectInfo(i.CalculationTitle, i.ProjectTitle, i.Reference, i.Author) : null;

    private static ProjectState ReadDocument(DocumentV9 document, PresentationV2 presentation, ProjectInfo? info, bool contours = false)
    {
        try
        {
            var d = Required(document, "document");
            var segments = SegmentsFromV8Wire(d.Extensions, d.SegmentId, d.Length, d.Material, d.Section, d.BendingAxis,
                d.Installation, d.SectionDisplayName, d.FurtherSegments, contours);
            var notes = new Dictionary<Guid, string?>();
            void Note(Guid id, string? note) { if (note is not null) notes.TryAdd(id, note); }
            var supports = Required(d.Supports, "supports").Select(entry =>
            {
                var x = Required(entry, "support");
                Note(x.Id, x.Note);
                return new SupportV5 { Id = x.Id, Name = x.Name, Type = x.Type, Position = x.Position,
                    PositionRef = x.PositionRef, TranslationalStiffness = x.TranslationalStiffness,
                    RotationalStiffness = x.RotationalStiffness, RigidTranslation = x.RigidTranslation };
            }).ToArray();
            var pointLoads = Required(d.PointLoads, "pointLoads").Select(entry =>
            {
                var x = Required(entry, "pointLoad");
                Note(x.Id, x.Note);
                return new PointLoadV5 { Id = x.Id, Name = x.Name, Type = x.Type, Position = x.Position,
                    PositionRef = x.PositionRef, Value = x.Value };
            }).ToArray();
            var distributedLoads = Required(d.DistributedLoads, "distributedLoads").Select(entry =>
            {
                var x = Required(entry, "distributedLoad");
                Note(x.Id, x.Note);
                return new DistributedLoadV5 { Id = x.Id, Name = x.Name, StartPosition = x.StartPosition,
                    StartPositionRef = x.StartPositionRef, EndPosition = x.EndPosition, EndPositionRef = x.EndPositionRef,
                    StartIntensity = x.StartIntensity, EndIntensity = x.EndIntensity };
            }).ToArray();
            var releases = d.MomentReleases?.Select(entry =>
            {
                var x = Required(entry, "momentRelease");
                Note(x.Id, x.Note);
                return new MomentReleaseV5 { Id = x.Id, Name = x.Name, Position = x.Position, PositionRef = x.PositionRef };
            }).ToArray();
            return MapValidated(segments, supports, pointLoads, d.NamingState, distributedLoads, d.SelfWeight,
                releases, presentation, BeamMechanics.GlobalBending, notes) with { Info = info };
        }
        catch (Exception e) when (e is ArgumentException or OverflowException)
        { throw new ProjectFormatException("Invalid project data: " + e.Message, e); }
    }

    private static ProjectInfo? InfoFromWire(ProjectInfoV5? info) =>
        info is { } i ? ProjectInfo.Historical(i.CalculationTitle, i.ProjectTitle, i.Reference, i.Author) : null;

    /// <summary>V8 and later reject obsolete bending fields in the segment chain.</summary>
    private static List<EditorSegment> SegmentsFromV8Wire(Dictionary<string, JsonElement>? extensions, Guid? segmentId,
        double length, MaterialV2 material, SectionV2 section, string? axis, InstallationV8? installation,
        string? displayName, SegmentV8[]? further, bool contours = false)
    {
        RejectOldBendingFields(extensions);
        var segments = new List<EditorSegment> { MakeSegment(segmentId, length, material, section, axis, installation, displayName, contours) };
        foreach (var entry in further ?? [])
        {
            var x = Required(entry, "segment");
            RejectOldBendingFields(x.Extensions);
            segments.Add(MakeSegment(x.Id, x.Length, x.Material, x.Section, x.BendingAxis, x.Installation, x.SectionDisplayName, contours));
        }
        return segments;
    }

    private static EditorSegment MakeSegment(Guid? id, double length, MaterialV2 material, SectionV2 section,
        string? axis, InstallationV8? installation, string? displayName, bool contours) =>
        new(MaterialFromDto(Required(material, "material")), SectionFromDto(Required(section, "section"), contours),
            BendingFromWire(axis, installation), displayName)
        {
            Id = id == Guid.Empty ? throw new ProjectFormatException("Segment IDs must be non-empty.") : id ?? Guid.Empty,
            Length = L(length, "length")
        };

    private static void RejectOldBendingFields(Dictionary<string, JsonElement>? extensions)
    {
        if (extensions is not null && (extensions.ContainsKey("installationAngleRadians") || extensions.ContainsKey("mechanics")))
            throw new ProjectFormatException("Historical bending fields are not valid in V8 or later.");
    }

    internal static InstallationV8? InstallationToWire(SegmentBending bending) =>
        bending is SegmentBending.InstalledGeometry installed
            ? new() { QuarterTurns = installed.Installation.QuarterTurns, OffsetRadians = installed.Installation.OffsetRadians }
            : null;

    internal static SegmentBending BendingFromWire(string? axis, InstallationV8? installation)
    {
        if ((axis is null) == (installation is null))
            throw new ProjectFormatException("A segment states exactly one of bendingAxis and installation.");
        return installation is not null
            ? new SegmentBending.InstalledGeometry(SectionInstallation.FromParts(installation.QuarterTurns, installation.OffsetRadians))
            : new SegmentBending.PlanarAxis(SectionAxisWire.Read(axis!));
    }

    internal static ProjectState MigrateToCurrent(ProjectState state)
    {
        try
        {
            var d = state.Document;
            var segments = d.Segments.Select(segment =>
            {
                var (section, bending) = ConvertSegment(segment.Section, segment.Bending);
                return segment.WithSection(section, bending, segment.SectionDisplayName);
            }).ToArray();
            var migrated = new EditorDocument(segments, d.Supports, d.Loads, d.NamingState, d.DistributedLoads,
                d.SelfWeight, d.MomentReleases, BeamMechanics.GlobalBending);
            ValidateDocument(migrated);
            return state with { Document = migrated };
        }
        catch (Exception e) when (e is ArgumentException or OverflowException)
        { throw new ProjectFormatException("Invalid migrated project data: " + e.Message, e); }
    }

    internal static (ISectionDefinition Section, SegmentBending Bending) ConvertSegment(
        ISectionDefinition section, SegmentBending bending)
    {
        var normalized = SectionDefinitionCompatibility.Normalize(section);
        if (BendingCompatibility.IsManual(normalized) && bending is SegmentBending.PlanarAxis)
            return (normalized, bending);
        if (normalized is IGeometricSectionDefinition geometry)
        {
            if (bending is SegmentBending.InstalledGeometry)
                return (geometry, bending);
            if (bending is SegmentBending.PlanarAxis planar)
            {
                var orientation = SectionInstallation.FromPlanarAxis(geometry, planar.Axis);
                var tensor = InstalledSectionTensor.For(geometry, orientation);
                // Legacy profile normalization creates the existing rounded contour representation.
                // Preserve the selected inertia bit for bit within that representation.
                double selected = geometry.GetAxis(planar.Axis).SecondMomentOfArea.MetersToTheFourth;
                if (!tensor.IsDecoupled || BitConverter.DoubleToInt64Bits(tensor.VerticalSecondMoment.MetersToTheFourth)
                    != BitConverter.DoubleToInt64Bits(selected))
                    throw new ProjectFormatException($"Migration cannot preserve the selected inertia of axis {planar.Axis}.");
                return (geometry, new SegmentBending.InstalledGeometry(orientation));
            }
        }
        throw new ProjectFormatException("The section and bending representation cannot be migrated.");
    }

    /// <summary>
    /// Every historical segment keeps its selected axis and stays planar, including geometric sections: V1-V5 never
    /// become installed geometry. Earlier V5 drafts stated further segments by their start; their lengths follow from
    /// the starts and the beam length. Combined spring entries of earlier V5 files are split first.
    /// </summary>
    private static DocumentV6 ToV6(DocumentV5 document)
    {
        var d = SpringSupportSplit.Apply(document);
        var further = d.FurtherSegments ?? [];
        foreach (var entry in further) Required(entry, "segment");
        bool starts = further.Any(x => x.Start is not null);
        if (starts && further.Any(x => x.Start is null || x.Length is not null))
            throw new ProjectFormatException("A segment has either a length or a start, never both, and not both kinds in one project.");
        if (!starts && further.Any(x => x.Length is null))
            throw new ProjectFormatException("Missing or non-finite number: length");

        var lengths = new List<double>();
        if (starts)
        {
            // The draft shape: the first length is the beam length and the segments end where the next one starts.
            double beam = Number(d.Length, "length"), previous = 0;
            foreach (var x in further)
            {
                double start = Number(x.Start, "start");
                if (!(start > previous) || !(start < beam))
                    throw new ProjectFormatException("Segment boundaries must ascend strictly inside the beam.");
                lengths.Add(start - previous);
                previous = start;
            }
            lengths.Add(beam - previous);
        }
        else
        {
            lengths.Add(d.Length);
            lengths.AddRange(further.Select(x => x.Length!.Value));
        }
        var settle = BoundarySettlement(lengths);

        return new()
        {
            Length = lengths[0], SegmentId = d.SegmentId, BendingAxis = Required(d.BendingAxis, "bendingAxis"),
            SectionDisplayName = d.SectionDisplayName, Material = d.Material, Section = d.Section,
            // Missing lists and entries are reported by the shared mapping.
            Supports = d.Supports?.Select(x => x is null ? x! : x with { Position = settle(x.Position) }).ToArray()!,
            PointLoads = d.PointLoads?.Select(x => x is null ? x! : x with { Position = settle(x.Position) }).ToArray()!,
            DistributedLoads = d.DistributedLoads?.Select(x => x is null ? x! : x with
                { StartPosition = settle(x.StartPosition), EndPosition = settle(x.EndPosition) }).ToArray()!,
            NamingState = d.NamingState, SelfWeight = d.SelfWeight,
            MomentReleases = d.MomentReleases?.Select(x => x is null ? x! : x with { Position = settle(x.Position) }).ToArray(),
            FurtherSegments = further.Length == 0 ? null : further.Select((x, i) => new SegmentV6
            {
                Id = x.Id, Length = lengths[i + 1], Material = x.Material, Section = x.Section,
                BendingAxis = Required(x.BendingAxis, "segment.bendingAxis"), SectionDisplayName = x.SectionDisplayName
            }).ToArray()
        };
    }

    /// <summary>
    /// SpanDraft 1.2.0 added segment lengths in binary and could store such a sum as a distance from the beam start:
    /// 1.1 + 2.2 m ends at 3.3000000000000003 m, outside the decimal 3.3 m of <see cref="LengthSums"/>. A distance that is
    /// exactly a former boundary stays on that boundary. Every other distance is kept, so nothing is tolerated or clamped.
    /// </summary>
    private static Func<double?, double?> BoundarySettlement(IReadOnlyList<double> lengths)
    {
        var moved = new Dictionary<double, double>();
        double binary = 0, current = 0;
        foreach (double length in lengths)
        {
            binary += length;
            current = LengthSums.Add(current, length);
            if (binary != current) moved[binary] = current;
        }
        return position => position is { } value && moved.TryGetValue(value, out double boundary) ? boundary : position;
    }

    /// <summary>Historical distributed loads had one intensity, which is both end intensities of a constant load.</summary>
    private static DocumentV5 ToV5(DocumentV2 d) => new()
    {
        Length = d.Length, BendingAxis = d.BendingAxis, SectionDisplayName = d.SectionDisplayName,
        Material = d.Material, Section = d.Section,
        Supports = Required(d.Supports, "supports").Select(entry =>
        {
            var x = Required(entry, "support");
            // Spring supports first exist in V5.
            if (x.Type == "spring") throw new ProjectFormatException("Unknown support type.");
            return new SupportV5 { Id = x.Id, Name = x.Name, Type = x.Type, Position = x.Position };
        }).ToArray(),
        PointLoads = Required(d.PointLoads, "pointLoads").Select(entry =>
        {
            var x = Required(entry, "pointLoad");
            return new PointLoadV5 { Id = x.Id, Name = x.Name, Type = x.Type, Position = x.Position, Value = x.Value };
        }).ToArray(),
        DistributedLoads = Required(d.DistributedLoads, "distributedLoads").Select(entry =>
        {
            var x = Required(entry, "distributedLoad");
            return new DistributedLoadV5 { Id = x.Id, Name = x.Name, StartPosition = x.StartPosition,
                EndPosition = x.EndPosition, StartIntensity = x.Intensity, EndIntensity = x.Intensity };
        }).ToArray(),
        NamingState = new() { NextSupportOrdinal = d.NamingState.NextSupportOrdinal, NextForceNumber = d.NamingState.NextForceNumber,
            NextMomentNumber = d.NamingState.NextMomentNumber, NextDistributedLoadNumber = d.NamingState.NextDistributedLoadNumber },
        SelfWeight = d.SelfWeight
    };

    private static ProjectState MapValidated(DocumentV6 documentDto, PresentationV2 presentationDto, BeamMechanics? mechanics)
    {
        var d = Required(documentDto, "document");
        var segments = SegmentsFromDto(d, Required(d.Material, "material"), Required(d.Section, "section"));
        return MapValidated(segments, d.Supports, d.PointLoads, d.NamingState, d.DistributedLoads, d.SelfWeight,
            d.MomentReleases, presentationDto, mechanics);
    }

    private static ProjectState MapValidated(IEnumerable<EditorSegment> segments, SupportV5[] supports,
        PointLoadV5[] pointLoads, NamingV5 naming, DistributedLoadV5[] distributedLoads, SelfWeightV2? selfWeight,
        MomentReleaseV5[]? releases, PresentationV2 presentationDto, BeamMechanics? mechanics,
        IReadOnlyDictionary<Guid, string?>? notes = null)
    {
        string? NoteOf(Guid id) => notes is not null && notes.TryGetValue(id, out var note) ? note : null;
        var n = Required(naming, "namingState");
        var p = Required(presentationDto, "presentation");
        var ids = new HashSet<Guid>();
        Guid EntityId(Guid id)
        {
            if (id == Guid.Empty || !ids.Add(id)) throw new ProjectFormatException("Entity IDs must be non-empty and unique.");
            return id;
        }
        var document = new EditorDocument(segments,
            Required(supports, "supports").Select(entry =>
            {
                var x = Required(entry, "support");
                var type = x.Type switch
                { "fixed" => SupportType.Fixed, "pinned" => SupportType.Pinned, "roller" => SupportType.Roller,
                    "spring" => SupportType.Spring, _ => throw new ProjectFormatException("Unknown support type.") };
                var (position, reference) = PositionFromWire(x.Position, x.PositionRef, "position");
                return new EditorSupport(EntityId(x.Id), position, type, Name(x.Name), SpringFromDto(type, x))
                    { Reference = reference, Note = NoteOf(x.Id) };
            }),
            Required(pointLoads, "pointLoads").Select(entry =>
            {
                var x = Required(entry, "pointLoad");
                var (position, reference) = PositionFromWire(x.Position, x.PositionRef, "position");
                return EditorPointLoad.Create(EntityId(x.Id), position, x.Type switch
                { "force" => PointLoadKind.Force, "moment" => PointLoadKind.Moment,
                    _ => throw new ProjectFormatException("Unknown point load type.") }, Number(x.Value, "value"), Name(x.Name),
                    NoteOf(x.Id))
                    with { Reference = reference };
            }),
            new NamingState(n.NextSupportOrdinal, n.NextForceNumber, n.NextMomentNumber, n.NextDistributedLoadNumber,
                n.NextMomentReleaseNumber ?? 1),
            Required(distributedLoads, "distributedLoads").Select(entry =>
            {
                var x = Required(entry, "distributedLoad");
                var (start, startReference) = PositionFromWire(x.StartPosition, x.StartPositionRef, "startPosition");
                var (end, endReference) = PositionFromWire(x.EndPosition, x.EndPositionRef, "endPosition");
                return new EditorDistributedLoad(EntityId(x.Id), start, end,
                    ForcePerLength.FromNewtonsPerMeter(Number(x.StartIntensity, "startIntensity")),
                    ForcePerLength.FromNewtonsPerMeter(Number(x.EndIntensity, "endIntensity")), Name(x.Name))
                    { StartReference = startReference, EndReference = endReference, Note = NoteOf(x.Id) };
            }),
            selfWeight is { } weight ? new EditorSelfWeight(EntityId(weight.Id), weight.Enabled) : null,
            (releases ?? []).Select(entry =>
            {
                var x = Required(entry, "momentRelease");
                var (position, reference) = PositionFromWire(x.Position, x.PositionRef, "position");
                return new EditorMomentRelease(EntityId(x.Id), position, Name(x.Name)) { Reference = reference, Note = NoteOf(x.Id) };
            }), mechanics);
        ValidateDocument(document);
        var offsets = new Dictionary<Guid, AnnotationOffset>();
        foreach (var entry in Required(p.AnnotationOffsets, "annotationOffsets"))
        {
            var x = Required(entry, "annotationOffset");
            if (!ids.Contains(x.EntityId) || !offsets.TryAdd(x.EntityId, new(Number(x.Dx, "dx"), Number(x.Dy, "dy"))))
                throw new ProjectFormatException("Annotation offsets must reference existing, unique entities.");
        }
        return new(document, new(offsets, p.SelfWeightVisible));
    }

    private static void ValidateDocument(EditorDocument document)
    {
        var errors = BeamModelValidator.Validate(document.ToBeamModel()).Where(e => e.Code != ValidationErrorCode.MissingSupports).ToArray();
        if (errors.Length > 0) throw new ProjectFormatException(errors[0].Message);
        if (SupportStations.Violations(document.Supports).Any())
            throw new ProjectFormatException("Invalid support combination at a shared station.");
    }

    /// <summary>The chain of segments: the first one from the document fields, the others from <c>furtherSegments</c>.</summary>
    private static EditorSegment[] SegmentsFromDto(DocumentV6 d, MaterialV2 material, SectionV2 section)
    {
        var further = d.FurtherSegments ?? [];
        foreach (var entry in further) Required(entry, "segment");
        Guid Id(Guid? id) => id is { } value
            ? value != Guid.Empty ? value : throw new ProjectFormatException("Segment IDs must be non-empty.")
            : Guid.Empty;

        var segments = new List<EditorSegment>
        {
            new EditorSegment(MaterialFromDto(material), SectionFromDto(section),
                BendingFromWire(d.BendingAxis, d.InstallationAngleRadians), d.SectionDisplayName)
                { Id = Id(d.SegmentId), Length = L(d.Length, "length") }
        };
        foreach (var x in further)
        {
            segments.Add(new EditorSegment(MaterialFromDto(Required(x.Material, "segment.material")),
                SectionFromDto(Required(x.Section, "segment.section")),
                BendingFromWire(x.BendingAxis, x.InstallationAngleRadians), x.SectionDisplayName)
                { Id = Id(x.Id), Length = L(x.Length, "length") });
        }
        return [.. segments];
    }

    /// <summary>
    /// Exactly one non-null bending representation. An installation angle must be finite and already canonical; the
    /// reader never normalizes or converts it. Whether the section supports the representation is checked by the
    /// segment.
    /// </summary>
    internal static SegmentBending BendingFromWire(string? axis, double? angle)
    {
        if ((axis is null) == (angle is null))
            throw new ProjectFormatException("A segment states exactly one of bendingAxis and installationAngleRadians.");
        if (axis is not null)
            return new SegmentBending.PlanarAxis(SectionAxisWire.Read(axis));
        double radians = Number(angle, "installationAngleRadians");
        var installation = SectionInstallation.FromRadians(radians);
        if (BitConverter.DoubleToInt64Bits(installation.Radians) != BitConverter.DoubleToInt64Bits(radians))
            throw new ProjectFormatException("The installation angle must be canonical in (-pi, pi].");
        return new SegmentBending.InstalledGeometry(installation);
    }

    /// <summary>Springs exist only on <c>spring</c> supports; their values and combination are checked by Core.</summary>
    private static SpringData? SpringFromDto(SupportType type, SupportV5 x)
    {
        if (type != SupportType.Spring)
        {
            if (x.TranslationalStiffness is not null || x.RotationalStiffness is not null || x.RigidTranslation is not null)
                throw new ProjectFormatException("Only spring supports carry stiffness fields.");
            return null;
        }
        var spring = new SpringData(
            x.TranslationalStiffness is { } w ? TranslationalStiffness.FromNewtonsPerMeter(Number(w, "translationalStiffness")) : null,
            x.RotationalStiffness is { } t ? RotationalStiffness.FromNewtonMetersPerRadian(Number(t, "rotationalStiffness")) : null,
            x.RigidTranslation ?? false);
        // The spring combination does not depend on where the support stands.
        spring.ToCore(default);
        return spring;
    }

    internal static T Required<T>(T? value, string field) where T : class => value
        ?? throw new ProjectFormatException("Missing or null field: " + field);
    internal static double Number(double? value, string field) => value is { } v && double.IsFinite(v) ? v
        : throw new ProjectFormatException("Missing or non-finite number: " + field);
    private static Length L(double? value, string field) => Length.FromMeters(Number(value, field));
    private static string Name(string? value)
    {
        var name = Required(value, "name");
        if (EntityNaming.Normalize(name) != name) throw new ProjectFormatException("Entity names must be trimmed.");
        return name;
    }
}
