using System.Text.Json;
using SpanDraft.Desktop.Libraries;
using static SpanDraft.Desktop.Persistence.LibraryJson;

namespace SpanDraft.Desktop.Persistence;

public static class SectionLibraryCodec
{
    public const string Format = "SpanDraft.SectionLibrary";
    public const int Version = 2;

    public static byte[] Serialize(UserSectionLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        try
        {
            return JsonSerializer.SerializeToUtf8Bytes(new SectionLibraryFile
            {
                Format = Format, FormatVersion = Version,
                Entries = library.All.Select(entry => new SectionLibraryEntryWire
                    { Name = entry.Name, Section = SectionWire.Write(entry.Section) }).ToArray()
            }, Options);
        }
        catch (ArgumentException e)
        {
            throw new LibraryFormatException("Invalid section library data: " + e.Message, e);
        }
    }

    public static UserSectionLibrary Deserialize(ReadOnlySpan<byte> bytes) =>
        Read<SectionLibraryFile, UserSectionLibrary>(bytes, Format, version => version is 1 or 2, (file, version) =>
            new(Required(file.Entries, "entries").Select(entry =>
            {
                Required(entry, "entry");
                return new SectionLibraryEntry(Required(entry.Name, "name"),
                    SectionWire.Read(Required(entry.Section, "section"), allowContour: version >= 2));
            })));
}
