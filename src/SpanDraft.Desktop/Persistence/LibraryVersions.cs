using System.Globalization;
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
    Inaccessible
}

/// <summary>
/// One kept state of a library file. Its name holds the order, the time, a checksum and the reason; the file itself is a
/// verbatim copy of the library file. A pending version was written before the library file was replaced; it is
/// confirmed once the replacement is known to have happened.
/// </summary>
public sealed record LibraryVersion(string Path, long Sequence, DateTime SavedUtc, LibraryVersionReason Reason, bool IsPending,
    LibraryVersionStatus Status, int Entries)
{
    internal string Checksum { get; init; } = "";
    /// <summary>The exact bytes as they were checked; null when the file could not be read.</summary>
    internal byte[]? Content { get; init; }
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
    /// <summary>Every version could be read and checked: only then may versions be removed.</summary>
    public bool IsComplete => IsAccessible && Versions.All(v => v.Status != LibraryVersionStatus.Inaccessible);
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
            + Regex.Escape(PendingSuffix) + ")?" + Regex.Escape(_extension) + "$", RegexOptions.CultureInvariant);
    }

    /// <summary>The folder of the versions: <c>Backups/&lt;library name&gt;</c> next to the library file.</summary>
    internal string Directory { get; }

    internal string Name(long sequence, DateTime savedUtc, string checksum, LibraryVersionReason reason, bool pending) =>
        sequence.ToString("D8", CultureInfo.InvariantCulture) + "_"
        + savedUtc.ToString("yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture) + "_" + checksum + "_"
        + Token(reason) + (pending ? PendingSuffix : "") + _extension;

    internal string PathOf(string name) => Directory.Length == 0 ? name : System.IO.Path.Combine(Directory, name);

    /// <summary>The final name of a pending version: the same order, time, checksum and reason.</summary>
    internal string Confirmed(string pendingPath)
    {
        string name = System.IO.Path.GetFileName(pendingPath);
        return PathOf(name[..^(PendingSuffix.Length + _extension.Length)] + _extension);
    }

    internal readonly record struct Parsed(string Name, long Sequence, DateTime SavedUtc, string Checksum, LibraryVersionReason Reason, bool IsPending);

    internal bool TryParse(string name, out Parsed parsed)
    {
        parsed = default;
        var match = _pattern.Match(name);
        if (!match.Success
            || !long.TryParse(match.Groups["seq"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out long sequence)
            || !DateTime.TryParseExact(match.Groups["time"].Value, "yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var saved))
            return false;
        parsed = new(name, sequence, saved, match.Groups["sum"].Value, Parse(match.Groups["reason"].Value), match.Groups["pending"].Success);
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
        var counted = inventory.Versions.Where(v => !v.IsPending && v.IsIntact).OrderByDescending(v => v.Sequence).ToArray();
        var keep = new HashSet<LibraryVersion>(counted.Take(Recent), ReferenceEqualityComparer.Instance);
        DateOnly today = LocalDay(nowUtc, zone);
        DateOnly first = today.AddDays(-(Days - 1));
        // A day in the future (the clock was set back since) is kept as well: nothing is removed for a wrong clock.
        foreach (var day in counted.GroupBy(v => LocalDay(v.SavedUtc, zone)).Where(g => g.Key >= first))
            keep.Add(day.First());
        return counted.Where(v => !keep.Contains(v)).ToArray();
    }

    internal static DateOnly LocalDay(DateTime utc, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone));
}
