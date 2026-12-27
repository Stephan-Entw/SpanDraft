using SpanDraft.Desktop.Libraries;

namespace SpanDraft.Desktop.Persistence;

public sealed class MaterialLibraryStore : ILibraryStore<UserMaterialLibrary>
{
    public MaterialLibraryStore(IProjectFileStore files, string path, Action? ensureDirectory = null, Func<DateTime>? clock = null,
        TimeZoneInfo? zone = null) =>
        File = new(files, path, ensureDirectory, clock, Check, zone);

    /// <summary>The complete check of material library content, for versions and for the file a write replaces.</summary>
    public static LibraryContentCheck Check(byte[] bytes) => LibraryContent.Check(bytes, b => MaterialLibraryCodec.Deserialize(b), l => (l.All.Count, false));

    public LibraryFile File { get; }
    public string FilePath => File.Path;

    public static MaterialLibraryStore Local(IProjectFileStore files)
    {
        string directory = LocalDataArea.Directory;
        return new(files, Path.Combine(directory, "material-library.json"), () => Directory.CreateDirectory(directory));
    }

    public async Task<UserMaterialLibrary> LoadAsync()
    {
        var bytes = await File.ReadAsync();
        return bytes is null ? new() : MaterialLibraryCodec.Deserialize(bytes);
    }

    /// <summary>Writes the library if the file still holds <paramref name="expected"/> (null: no file); returns the bytes written.</summary>
    public async Task<byte[]> SaveAsync(UserMaterialLibrary library, byte[]? expected, CancellationToken cancellationToken = default)
    {
        byte[] bytes = Serialize(library, expected);
        await File.WriteAsync(new(LibraryWriteKind.Save, expected, bytes), cancellationToken);
        return bytes;
    }

    LibraryRead<UserMaterialLibrary> ILibraryStore<UserMaterialLibrary>.Read(byte[] bytes)
    {
        var library = MaterialLibraryCodec.Deserialize(bytes);
        File.Remember(bytes, new(LibraryContentKind.Intact, library.All.Count));
        return new(library);
    }

    /// <summary>
    /// Historical entries may lack a strength type; a new or changed entry never does. The rule is checked against the
    /// content the write replaces, which the write itself verifies to be unchanged. That content must be a readable
    /// material library: an unreadable file is only ever replaced by a restore or an empty library.
    /// </summary>
    public byte[] Serialize(UserMaterialLibrary library, byte[]? previous)
    {
        ArgumentNullException.ThrowIfNull(library);
        var incomplete = library.All.Where(e => e.StrengthType is null).ToArray();
        // The previous entries are needed only to compare with; the check knows already that the content is readable.
        var before = previous is null ? new UserMaterialLibrary()
            : incomplete.Length == 0 && File.Check(previous).IsReadable ? null : MaterialLibraryCodec.Deserialize(previous);
        foreach (var entry in incomplete)
            if (before!.Find(entry.Name) is not { } old || !MaterialSnapshotComparison.Equals(old, entry))
                throw new LibraryFormatException("A new or changed material requires a strength type.");
        return MaterialLibraryCodec.Serialize(library);
    }
}
