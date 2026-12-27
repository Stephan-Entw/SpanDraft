using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace SpanDraft.Desktop.Persistence;

/// <summary>How a version came about; it is part of the version's name and never changes.</summary>
public enum LibraryVersionReason
{
    /// <summary>A library that existed before its first change was versioned.</summary>
    Existing,
    Saved,
    /// <summary>A review repair was saved.</summary>
    Repaired,
    /// <summary>An earlier version or another file was restored.</summary>
    Restored,
    /// <summary>An empty library replaced a damaged file.</summary>
    Empty,
    /// <summary>A damaged library file, kept verbatim when it was replaced; never restored and never removed automatically.</summary>
    Damaged
}

/// <summary>What a library file holds after a complete check by its format.</summary>
public enum LibraryContentKind
{
    Intact,
    /// <summary>Readable, but with findings that need a repair the user reviews (see <see cref="ILibraryReview"/>).</summary>
    NeedsReview,
    Damaged,
    ForeignFormat,
    NewerVersion
}

/// <summary>The result of a complete check of library content: its kind and, when it is readable, its number of entries.</summary>
public readonly record struct LibraryContentCheck(LibraryContentKind Kind, int Entries)
{
    public bool IsReadable => Kind is LibraryContentKind.Intact or LibraryContentKind.NeedsReview;
}

/// <summary>What a version is after a complete check of its file.</summary>
public enum LibraryVersionStatus
{
    Intact,
    NeedsReview,
    Damaged,
    ForeignFormat,
    NewerVersion,
    /// <summary>The content no longer matches the checksum in the name: the file was changed after it was kept.</summary>
    Altered,
    /// <summary>The file could not be read: permissions, a lock or another I/O failure.</summary>
    Inaccessible,
    /// <summary>Only the name is known; the content was not read yet. Such a version is neither offered nor removed.</summary>
    Unchecked
}

/// <summary>
/// One kept state of a library file. Its name holds the order, the time, a checksum and the reason; the file itself is a
/// verbatim copy of the library file, compressed or (from SpanDraft 2.0.0) uncompressed. A pending version was written before the library file was replaced; it is
/// confirmed once the replacement is known to have happened.
/// </summary>
public sealed record LibraryVersion(string Path, long Sequence, DateTime SavedUtc, LibraryVersionReason Reason, bool IsPending,
    LibraryVersionStatus Status, int Entries)
{
    internal string Checksum { get; init; } = "";
    /// <summary>The version with the highest number, the only pending one that can hold the library file.</summary>
    internal bool IsNewest { get; init; }
    /// <summary>The content is that of the library file the versions were compared with.</summary>
    internal bool IsCurrent { get; init; }
    public Exception? Error { get; init; }

    /// <summary>
    /// The state was the library file: a final version, or the newest pending version whose content is the library file
    /// now (the rename that confirms it did not happen yet). Every other pending version is an unconfirmed save.
    /// </summary>
    public bool IsConfirmed { get; init; }

    public bool IsDamagedOriginal => Reason == LibraryVersionReason.Damaged;

    /// <summary>A version that can be restored: completely readable, also when it needs a review afterwards.</summary>
    public bool CanRestore => !IsDamagedOriginal && Status is LibraryVersionStatus.Intact or LibraryVersionStatus.NeedsReview;

    /// <summary>A version that is offered as the restore of a damaged or missing library: completely readable without findings.</summary>
    public bool IsIntact => !IsDamagedOriginal && Status == LibraryVersionStatus.Intact;
}

/// <summary>
/// The versions of one library, newest first, after a complete check of each file. A folder that could not be listed
/// has no versions and a <see cref="FolderError"/>; that is told apart from a folder without versions.
/// </summary>
public sealed record LibraryVersionInventory(IReadOnlyList<LibraryVersion> Versions, Exception? FolderError = null)
{
    public static readonly LibraryVersionInventory None = new([]);

    public bool IsAccessible => FolderError is null;
    /// <summary>Every version could be read and checked: only then may versions be removed or an empty library be started.</summary>
    public bool IsComplete => IsAccessible && Versions.All(v => v.Status is not (LibraryVersionStatus.Inaccessible or LibraryVersionStatus.Unchecked));
    public bool HasInaccessibleVersions => Versions.Any(v => v.Status == LibraryVersionStatus.Inaccessible);

    /// <summary>The newest confirmed intact version: the one offered to restore a damaged or missing library.</summary>
    public LibraryVersion? LatestConfirmedIntact => Versions.FirstOrDefault(v => v.IsConfirmed && v.IsIntact);

    /// <summary>The newest unconfirmed intact save; offered only when no confirmed intact version exists.</summary>
    public LibraryVersion? LatestUnconfirmedIntact => Versions.FirstOrDefault(v => !v.IsConfirmed && v.IsIntact);

    /// <summary>What a damaged or missing library offers to restore: a confirmed intact version, else an unconfirmed one.</summary>
    public LibraryVersion? Offered => LatestConfirmedIntact ?? LatestUnconfirmedIntact;

    public bool HasIntact => Versions.Any(v => v.IsIntact);

    /// <summary>Versions that are no damaged original kept for evidence.</summary>
    public int StateCount => Versions.Count(v => !v.IsDamagedOriginal);
}

/// <summary>
/// The file form of a version: new versions are compressed on their own (GZip), versions of SpanDraft 2.0.0 are plain copies.
/// Name, checksum and content always mean the uncompressed library file.
/// </summary>
internal static class LibraryVersionPacking
{
    internal const string Suffix = ".gz";
    /// <summary>More than any library holds; content beyond it is not read, so a small file can never fill the memory.</summary>
    internal const int MaximumContent = 512 * 1024 * 1024;

    internal static bool IsPacked(string path) => path.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase);

    // .NET writes nothing at all for no content, but a library file damaged to zero bytes is kept as well.
    private static readonly byte[] Empty = [0x1f, 0x8b, 8, 0, 0, 0, 0, 0, 0, 0xff, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    internal static byte[] Pack(byte[] content)
    {
        if (content.Length == 0) return Empty.ToArray();
        using var packed = new MemoryStream();
        using (var gzip = new GZipStream(packed, CompressionLevel.Fastest, leaveOpen: true)) gzip.Write(content);
        return packed.ToArray();
    }

    /// <summary>The library content of a stored file; null when a compressed file is broken, incomplete or too large.</summary>
    internal static byte[]? Unpack(string path, byte[] stored, int maximum = MaximumContent)
    {
        if (!IsPacked(path)) return stored;
        // The last four bytes tell the length (modulo 2^32); it is only a hint, the limit and the checksum decide.
        if (stored.Length < 18) return null;
        uint length = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(stored.AsSpan(stored.Length - 4));
        if (length > maximum) return null;
        try
        {
            using var gzip = new GZipStream(new MemoryStream(stored, writable: false), CompressionMode.Decompress);
            // Deflate shrinks at most about 1000 to 1; a larger claim is no reason to allocate.
            var content = new byte[Math.Min(length, 1032L * stored.Length)];
            int read = gzip.ReadAtLeast(content, content.Length, throwOnEndOfStream: false);
            return read == length && gzip.ReadByte() < 0 ? content : null;
        }
        catch (InvalidDataException) { return null; }
    }
}

/// <summary>The names of the versions of one library file and their order.</summary>
internal sealed class LibraryVersionNames
{
    private const string PendingSuffix = ".pending";
    private readonly string _extension;
    private readonly Regex _pattern;

    internal LibraryVersionNames(string libraryPath)
    {
        string directory = System.IO.Path.GetDirectoryName(libraryPath) ?? "";
        string stem = System.IO.Path.GetFileNameWithoutExtension(libraryPath);
        _extension = System.IO.Path.GetExtension(libraryPath);
        Directory = System.IO.Path.Combine(directory, "Backups", stem);
        _pattern = new Regex(@"^(?<seq>\d{1,18})_(?<time>\d{8}T\d{9}Z)_(?<sum>[0-9a-f]{16})_(?<reason>existing|saved|repaired|restored|empty|damaged)(?<pending>"
            + Regex.Escape(PendingSuffix) + ")?" + Regex.Escape(_extension) + "(?<packed>" + Regex.Escape(LibraryVersionPacking.Suffix) + ")?$", RegexOptions.CultureInvariant);
    }

    /// <summary>The folder of the versions: <c>Backups/&lt;library name&gt;</c> next to the library file.</summary>
    internal string Directory { get; }

    internal string Name(long sequence, DateTime savedUtc, string checksum, LibraryVersionReason reason, bool pending, bool packed = true) =>
        sequence.ToString("D8", CultureInfo.InvariantCulture) + "_"
        + savedUtc.ToString("yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture) + "_" + checksum + "_"
        + Token(reason) + (pending ? PendingSuffix : "") + _extension + (packed ? LibraryVersionPacking.Suffix : "");

    internal string PathOf(string name) => Directory.Length == 0 ? name : System.IO.Path.Combine(Directory, name);

    /// <summary>The final name of a pending version: the same order, time, checksum and reason.</summary>
    internal string Confirmed(string pendingPath)
    {
        string name = System.IO.Path.GetFileName(pendingPath);
        string end = _extension + (LibraryVersionPacking.IsPacked(name) ? LibraryVersionPacking.Suffix : "");
        return PathOf(name[..^(PendingSuffix.Length + end.Length)] + end);
    }

    internal readonly record struct Parsed(string Name, long Sequence, DateTime SavedUtc, string Checksum, LibraryVersionReason Reason, bool IsPending, bool IsPacked);

    internal bool TryParse(string name, out Parsed parsed)
    {
        parsed = default;
        var match = _pattern.Match(name);
        if (!match.Success
            || !long.TryParse(match.Groups["seq"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out long sequence)
            || !DateTime.TryParseExact(match.Groups["time"].Value, "yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var saved))
            return false;
        parsed = new(name, sequence, saved, match.Groups["sum"].Value, Parse(match.Groups["reason"].Value), match.Groups["pending"].Success, match.Groups["packed"].Success);
        return true;
    }

    /// <summary>The first 16 hexadecimal digits of the SHA-256 checksum of the exact bytes.</summary>
    internal static string Checksum(byte[] content) => ChecksumOf(Hash(content));
    internal static string ChecksumOf(string hash) => hash[..16];
    /// <summary>The complete SHA-256 of the exact bytes in hexadecimal digits.</summary>
    internal static string Hash(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    private static string Token(LibraryVersionReason reason) => reason switch
    {
        LibraryVersionReason.Existing => "existing",
        LibraryVersionReason.Saved => "saved",
        LibraryVersionReason.Repaired => "repaired",
        LibraryVersionReason.Restored => "restored",
        LibraryVersionReason.Empty => "empty",
        LibraryVersionReason.Damaged => "damaged",
        _ => throw new ArgumentOutOfRangeException(nameof(reason))
    };

    private static LibraryVersionReason Parse(string token) => token switch
    {
        "existing" => LibraryVersionReason.Existing,
        "saved" => LibraryVersionReason.Saved,
        "repaired" => LibraryVersionReason.Repaired,
        "restored" => LibraryVersionReason.Restored,
        "empty" => LibraryVersionReason.Empty,
        _ => LibraryVersionReason.Damaged
    };
}

/// <summary>
/// Which versions the automatic cleanup removes: of the confirmed, completely validated intact versions the ten newest
/// and the newest of each of the last 30 local calendar days are kept. Every other version (pending, damaged
/// originals, versions with findings, invalid or inaccessible files) is neither counted nor removed.
/// </summary>
internal static class LibraryVersionRetention
{
    internal const int Recent = 10;
    internal const int Days = 30;

    /// <summary>The versions to remove; empty when the inventory is incomplete.</summary>
    internal static IReadOnlyList<LibraryVersion> ToRemove(LibraryVersionInventory inventory, DateTime nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(zone);
        if (!inventory.IsComplete) return [];
        // Two versions with the same number have no known order (someone copied files into the folder): nothing is removed.
        if (inventory.Versions.DistinctBy(v => v.Sequence).Count() != inventory.Versions.Count) return [];
        var counted = inventory.Versions.Where(v => !v.IsPending && v.IsIntact).OrderByDescending(v => v.Sequence).ToArray();
        var keep = new HashSet<LibraryVersion>(counted.Take(Recent), ReferenceEqualityComparer.Instance);
        DateOnly today = LocalDay(nowUtc, zone);
        DateOnly first = today.AddDays(-(Days - 1));
        // A day in the future (the clock was set back since) is kept as well: nothing is removed for a wrong clock.
        foreach (var day in counted.GroupBy(v => LocalDay(v.SavedUtc, zone)).Where(g => g.Key >= first))
            keep.Add(day.First());
        return counted.Where(v => !keep.Contains(v)).ToArray();
    }

    /// <summary>
    /// Whether the cleanup could remove anything, judged by the names alone: every version that could count is taken as
    /// intact. A version that turns out not to count only moves the others up, so false is certain and true a maybe.
    /// </summary>
    internal static bool MayRemove(IReadOnlyList<LibraryVersionNames.Parsed> names, DateTime nowUtc, TimeZoneInfo zone) =>
        ToRemove(new(names.OrderByDescending(n => n.Sequence).Select(n => new LibraryVersion(n.Name, n.Sequence, n.SavedUtc, n.Reason,
            n.IsPending, LibraryVersionStatus.Intact, 0)).ToArray()), nowUtc, zone).Count > 0;

    internal static DateOnly LocalDay(DateTime utc, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone));
}
