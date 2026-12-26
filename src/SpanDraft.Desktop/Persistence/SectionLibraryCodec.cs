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
            : FromV2(ReadFile<SectionLibraryV2>(root), contours: version >= ContoursVersion));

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
    private static LibraryRead<UserSectionLibrary> FromV2(SectionLibraryV2 file, bool contours)
    {
        var groups = Required(file.Groups, "groups").Select(group => new SectionLibraryGroup(Required(Required(group, "group").Name, "name"))).ToArray();
        var canonical = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
            if (!canonical.TryAdd(group.Name, group.Name)) throw new LibraryFormatException("Group names must be unique.");
        var missing = new List<(string Name, List<string> Members, List<string> Spellings)>();
        var library = new UserSectionLibrary(Required(file.Entries, "entries").Select(entry =>
        {
            Required(entry, "entry");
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
            return new SectionLibraryEntry(name, SectionFromDto(Required(entry.Section, "section"), contours), group, entry.Favorite, entry.IsAutomaticName);
        }), groups);
        return new(library, missing.Count == 0 ? null
            : new SectionLibraryReview(missing.Select(m => new MissingSectionGroup(m.Name, m.Members, m.Spellings)).ToArray()));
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

    private static ISectionDefinition SectionFromDto(LibrarySectionV1 section, bool contours = false) => section switch
    {
        RectangleSectionLibraryV1 s => new RectangleSectionGeometry(L(s.Width, "width"), L(s.Height, "height")),
        RectangularHollowSectionLibraryV1 s => new RectangularHollowSectionGeometry(L(s.Width, "width"), L(s.Height, "height"), L(s.WallThickness, "wallThickness"), L(s.OuterRadius, "outerRadius")),
        CircleSectionLibraryV1 s => new CircleSectionGeometry(L(s.Diameter, "diameter")),
        CircularHollowSectionLibraryV1 s => new CircularHollowSectionGeometry(L(s.OuterDiameter, "outerDiameter"), L(s.WallThickness, "wallThickness")),
        ISectionLibraryV1 s => new ISectionGeometry(L(s.Height, "height"), L(s.Width, "width"), L(s.WebThickness, "webThickness"), L(s.FlangeThickness, "flangeThickness"), L(s.Radius, "radius")),
        USectionLibraryV1 s => new USectionGeometry(L(s.Height, "height"), L(s.Width, "width"), L(s.WebThickness, "webThickness"), L(s.FlangeThickness, "flangeThickness"), L(s.Radius, "radius")),
        TSectionLibraryV1 s => new TSectionGeometry(L(s.Height, "height"), L(s.Width, "width"), L(s.WebThickness, "webThickness"), L(s.FlangeThickness, "flangeThickness"), L(s.Radius, "radius")),
        AngleSectionLibraryV1 s => new AngleSectionGeometry(L(s.Width, "width"), L(s.Height, "height"), L(s.Thickness, "thickness"), L(s.InnerRadius, "innerRadius")),
        ContourSectionLibraryV3 s when contours => Required(s.Geometry, "geometry").Read(),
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
