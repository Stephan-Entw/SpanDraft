using System.Runtime.InteropServices;
using System.Text.Json;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.State;
using static SpanDraft.Desktop.Persistence.LibraryJson;

namespace SpanDraft.Desktop.Persistence;

public static class SectionLibraryCodec
{
    public const string Format = "SpanDraft.SectionLibrary";
    /// <summary>The version this build writes. Versions 1 and 2 are still read; they are migrated by the next save.</summary>
    public const int Version = 3;
    private const int FirstVersion = 1, GroupsVersion = 2, ContoursVersion = 3;

    public static byte[] Serialize(UserSectionLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        return JsonSerializer.SerializeToUtf8Bytes(new SectionLibraryV2
        {
            Format = Format, FormatVersion = Version,
            Groups = library.Groups.Select(group => new SectionLibraryGroupV2 { Name = group.Name }).ToArray(),
            Entries = library.All.Select(entry => new SectionLibraryEntryV2
                { Name = entry.Name, Section = SectionToDto(entry.Section), Group = entry.GroupName, Favorite = entry.IsFavorite, IsAutomaticName = entry.IsAutomaticName }).ToArray()
        }, Options);
    }

    public static UserSectionLibrary Deserialize(ReadOnlySpan<byte> bytes) => Read(bytes).Library;

    /// <summary>Reads the file and reports the findings that need the user's review before the library may change.</summary>
    public static LibraryRead<UserSectionLibrary> Read(ReadOnlySpan<byte> bytes) =>
        LibraryJson.Read(bytes, Format, [FirstVersion, GroupsVersion, Version], (version, root) => version == FirstVersion
            ? new LibraryRead<UserSectionLibrary>(FromV1(ReadFile<SectionLibraryV1>(root)))
            : FromV2(root, contours: version >= ContoursVersion));

    /// <summary>
    /// Every entry of a library file on its own, for an import into another library: an invalid entry is reported and keeps
    /// no other from being imported. The header must be valid as for reading.
    /// </summary>
    internal static IReadOnlyList<LibraryImportCandidate<SectionLibraryEntry>> ReadCandidates(ReadOnlySpan<byte> bytes) =>
        LibraryJson.Read(bytes, Format, [FirstVersion, GroupsVersion, Version], (version, root) => LibraryJson.Candidates(root, element =>
        {
            var (head, section) = ReadEntry(element, contours: version >= ContoursVersion);
            // Version 1 has no groups; a group that the group list lacks is one that the import can create.
            return new SectionLibraryEntry(head.Name, section, version == FirstVersion ? null : head.Group, isAutomaticName: version > FirstVersion && head.IsAutomaticName);
        }, element => element));

    private static UserSectionLibrary FromV1(SectionLibraryV1 file) =>
        new(Required(file.Entries, "entries").Select(entry =>
        {
            Required(entry, "entry");
            return new SectionLibraryEntry(Required(entry.Name, "name"), SectionFromDto(Required(entry.Section, "section")));
        }));

    /// <summary>
    /// A reference in another letter case names the stored group. A reference to a group that the group list lacks is
    /// not resolved silently: the entry is read in its shape group, and the finding blocks changes until the user
    /// reviewed it (<see cref="SectionLibraryReview"/>). The file itself stays as it is.
    /// </summary>
    private static LibraryRead<UserSectionLibrary> FromV2(JsonElement root, bool contours)
    {
        var groups = Required(Member(root, "groups").Deserialize<SectionLibraryGroupV2[]>(Options), "groups").Select(group => new SectionLibraryGroup(Required(Required(group, "group").Name, "name"))).ToArray();
        var canonical = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
            if (!canonical.TryAdd(group.Name, group.Name)) throw new LibraryFormatException("Group names must be unique.");
        var missing = new List<(string Name, List<string> Members, List<string> Spellings)>();
        var library = new UserSectionLibrary(ReadEntries(Member(root, "entries"), contours).Select(read =>
        {
            var (entry, section) = read;
            string name = Required(entry.Name, "name");
            string? group = null;
            if (entry.Group is { } reference)
            {
                LibraryNames.Validate(reference);
                group = canonical.GetValueOrDefault(reference);
                if (group is null)
                {
                    var found = missing.FindIndex(m => StringComparer.OrdinalIgnoreCase.Equals(m.Name, reference));
                    if (found < 0) missing.Add((reference, [name], [reference]));
                    else
                    {
                        missing[found].Members.Add(name);
                        if (!missing[found].Spellings.Contains(reference, StringComparer.Ordinal)) missing[found].Spellings.Add(reference);
                    }
                }
            }
            return new SectionLibraryEntry(name, section, group, entry.Favorite, entry.IsAutomaticName);
        }), groups);
        return new(library, missing.Count == 0 ? null
            : new SectionLibraryReview(missing.Select(m => new MissingSectionGroup(m.Name, m.Members, m.Spellings)).ToArray()));
    }


    /// <summary>
    /// Reads every entry on its own, larger files on several cores. The entries keep the order of the file, and of several
    /// invalid ones the first in the file is reported, however the work was distributed.
    /// </summary>
    private static IReadOnlyList<(SectionLibraryEntryHeadV2 Head, ISectionDefinition Section)> ReadEntries(JsonElement list, bool contours)
    {
        if (list.ValueKind != JsonValueKind.Array) throw new LibraryFormatException("Missing or invalid field: entries");
        var elements = list.EnumerateArray().ToArray();
        var entries = new (SectionLibraryEntryHeadV2, ISectionDefinition)[elements.Length];
        int cores = Math.Min(Environment.ProcessorCount - 1, MaximumCores);
        if (cores < 2 || elements.Length < 2 || JsonMarshal.GetRawUtf8Value(list).Length < ParallelSize)
        {
            for (int i = 0; i < elements.Length; i++) entries[i] = ReadEntry(elements[i], contours);
            return entries;
        }
        var failures = new Exception?[elements.Length];
        Parallel.For(0, elements.Length, new ParallelOptions { MaxDegreeOfParallelism = cores }, (i, loop) =>
        {
            try { entries[i] = ReadEntry(elements[i], contours); }
            // Entries before the first failure are still read, so the failure reported is always the first of the file.
            catch (Exception e) { failures[i] = e; loop.Break(); }
        });
        if (Array.Find(failures, e => e is not null) is { } first) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(first);
        return entries;
    }

    /// <summary>Below this size (of JSON text) one core is as fast; one core always stays free for the user interface.</summary>
    internal const int ParallelSize = 64 * 1024;
    private const int MaximumCores = 8;

    private static (SectionLibraryEntryHeadV2, ISectionDefinition) ReadEntry(JsonElement element, bool contours)
    {
        var head = Required(element.Deserialize<SectionLibraryEntryHeadV2>(Options), "entry");
        var section = Member(element, "section");
        if (contours && section.ValueKind == JsonValueKind.Object && section.TryGetProperty("type", out var type)
            && type.ValueKind == JsonValueKind.String && type.ValueEquals("contour"u8))
        {
            var geometry = Member(section, "geometry");
            return (head, ContourReuse.Shared.GetOrRead(JsonMarshal.GetRawUtf8Value(geometry),
                () => Required(geometry.Deserialize<ContourGeometryWire>(Options), "geometry").Read()));
        }
        return (head, SectionFromDto(Required(section.Deserialize<LibrarySectionV1>(Options), "section")));
    }

    private static Length L(double value, string field) => Length.FromMeters(Number(value, field));

    private static LibrarySectionV1 SectionToDto(ISectionDefinition section) =>
        SectionDefinitionCompatibility.Normalize(section) switch
        {
            RectangleSectionGeometry s => new RectangleSectionLibraryV1
            { Width = s.Width.Meters, Height = s.Height.Meters },
            RectangularHollowSectionGeometry s => new RectangularHollowSectionLibraryV1
            { Width = s.Width.Meters, Height = s.Height.Meters, WallThickness = s.WallThickness.Meters, OuterRadius = s.OuterRadius.Meters },
            CircleSectionGeometry s => new CircleSectionLibraryV1
            { Diameter = s.Diameter.Meters },
            CircularHollowSectionGeometry s => new CircularHollowSectionLibraryV1
            { OuterDiameter = s.OuterDiameter.Meters, WallThickness = s.WallThickness.Meters },
            ISectionGeometry s => new ISectionLibraryV1
            { Height = s.Height.Meters, Width = s.Width.Meters, WebThickness = s.WebThickness.Meters, FlangeThickness = s.FlangeThickness.Meters, Radius = s.Radius.Meters },
            USectionGeometry s => new USectionLibraryV1
            { Height = s.Height.Meters, Width = s.Width.Meters, WebThickness = s.WebThickness.Meters, FlangeThickness = s.FlangeThickness.Meters, Radius = s.Radius.Meters },
            TSectionGeometry s => new TSectionLibraryV1
            { Height = s.Height.Meters, Width = s.Width.Meters, WebThickness = s.WebThickness.Meters, FlangeThickness = s.FlangeThickness.Meters, Radius = s.Radius.Meters },
            AngleSectionGeometry s => new AngleSectionLibraryV1
            { Width = s.Width.Meters, Height = s.Height.Meters, Thickness = s.Thickness.Meters, InnerRadius = s.InnerRadius.Meters },
            ContourSectionDefinition s => new ContourSectionLibraryV3 { Geometry = ContourGeometryWire.Write(s) },
            ManualSectionDefinition s => new ManualSectionLibraryV1
            {
                Area = s.Area.SquareMeters,
                Axes = s.Axes.Select(a => new LibraryManualAxisV1 { Designation = SectionAxisWire.Write(a.AxisDesignation),
                    SecondMomentOfArea = a.SecondMomentOfArea.MetersToTheFourth,
                    SectionModulus = a.PositiveSectionModulus.CubicMeters }).ToArray()
            },
            _ => throw new LibraryFormatException("Unknown section type.")
        };

    private static ISectionDefinition SectionFromDto(LibrarySectionV1 section) => section switch
    {
        RectangleSectionLibraryV1 s => new RectangleSectionGeometry(L(s.Width, "width"), L(s.Height, "height")),
        RectangularHollowSectionLibraryV1 s => new RectangularHollowSectionGeometry(L(s.Width, "width"), L(s.Height, "height"), L(s.WallThickness, "wallThickness"), L(s.OuterRadius, "outerRadius")),
        CircleSectionLibraryV1 s => new CircleSectionGeometry(L(s.Diameter, "diameter")),
        CircularHollowSectionLibraryV1 s => new CircularHollowSectionGeometry(L(s.OuterDiameter, "outerDiameter"), L(s.WallThickness, "wallThickness")),
        ISectionLibraryV1 s => new ISectionGeometry(L(s.Height, "height"), L(s.Width, "width"), L(s.WebThickness, "webThickness"), L(s.FlangeThickness, "flangeThickness"), L(s.Radius, "radius")),
        USectionLibraryV1 s => new USectionGeometry(L(s.Height, "height"), L(s.Width, "width"), L(s.WebThickness, "webThickness"), L(s.FlangeThickness, "flangeThickness"), L(s.Radius, "radius")),
        TSectionLibraryV1 s => new TSectionGeometry(L(s.Height, "height"), L(s.Width, "width"), L(s.WebThickness, "webThickness"), L(s.FlangeThickness, "flangeThickness"), L(s.Radius, "radius")),
        AngleSectionLibraryV1 s => new AngleSectionGeometry(L(s.Width, "width"), L(s.Height, "height"), L(s.Thickness, "thickness"), L(s.InnerRadius, "innerRadius")),
        ManualSectionLibraryV1 s => ManualFromDto(s),
        _ => throw new LibraryFormatException("Unknown section type.")
    };

    private static ManualSectionDefinition ManualFromDto(ManualSectionLibraryV1 section)
    {
        var axes = Required(section.Axes, "axes");
        if (axes.Length is < 1 or > 2) throw new LibraryFormatException("Manual sections require one or two axes.");
        ManualSectionAxis Map(LibraryManualAxisV1 entry)
        {
            var a = Required(entry, "axis");
            return new(SectionAxisWire.Read(a.Designation),
                SecondMomentOfArea.FromMetersToTheFourth(Number(a.SecondMomentOfArea, "secondMomentOfArea")),
                SectionModulus.FromCubicMeters(Number(a.SectionModulus, "sectionModulus")));
        }
        return new(Area.FromSquareMeters(Number(section.Area, "area")), Map(axes[0]), axes.Length == 2 ? Map(axes[1]) : null);
    }
}
