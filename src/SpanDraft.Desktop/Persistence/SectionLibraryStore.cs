using SpanDraft.Desktop.Libraries;

namespace SpanDraft.Desktop.Persistence;

public sealed class SectionLibraryStore : ILibraryStore<UserSectionLibrary>
{
    public SectionLibraryStore(IProjectFileStore files, string path, Action? ensureDirectory = null, Func<DateTime>? clock = null,
        TimeZoneInfo? zone = null) =>
        File = new(files, path, ensureDirectory, clock, Check, zone);

    /// <summary>The complete check of section library content, for versions and for the file a write replaces.</summary>
    public static LibraryContentCheck Check(byte[] bytes) => LibraryContent.Check(bytes, b => SectionLibraryCodec.Read(b), r => (r.Library.All.Count, r.Review is not null));

    public LibraryFile File { get; }
    public string FilePath => File.Path;

    public static SectionLibraryStore Local(IProjectFileStore files)
    {
        string directory = LocalDataArea.Directory;
        return new(files, Path.Combine(directory, "section-library.json"), () => Directory.CreateDirectory(directory));
    }

    public async Task<UserSectionLibrary> LoadAsync()
    {
        var bytes = await File.ReadAsync();
        return bytes is null ? new() : SectionLibraryCodec.Deserialize(bytes);
    }

    /// <summary>Writes the library if the file still holds <paramref name="expected"/> (null: no file); returns the bytes written.</summary>
    public async Task<byte[]> SaveAsync(UserSectionLibrary library, byte[]? expected, CancellationToken cancellationToken = default)
    {
        byte[] bytes = Serialize(library, expected);
        await File.WriteAsync(new(LibraryWriteKind.Save, expected, bytes), cancellationToken);
        return bytes;
    }

    LibraryRead<UserSectionLibrary> ILibraryStore<UserSectionLibrary>.Read(byte[] bytes)
    {
        var read = SectionLibraryCodec.Read(bytes);
        File.Remember(bytes, new(read.Review is null ? LibraryContentKind.Intact : LibraryContentKind.NeedsReview, read.Library.All.Count));
        return read;
    }

    /// <summary>The previous content must be a readable section library: an unreadable file is only ever replaced by a
    /// restore or an empty start, which keep it as a version first.</summary>
    public byte[] Serialize(UserSectionLibrary library, byte[]? previous)
    {
        ArgumentNullException.ThrowIfNull(library);
        // Reading again only gives the reason of a refusal; the check knows the content the library read or wrote last.
        if (previous is not null && !File.Check(previous).IsReadable) SectionLibraryCodec.Read(previous);
        return SectionLibraryCodec.Serialize(library);
    }
}
