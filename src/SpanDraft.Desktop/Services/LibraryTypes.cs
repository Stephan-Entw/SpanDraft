using System.Text.Json;
using SpanDraft.Desktop.Persistence;

namespace SpanDraft.Desktop.Services;

/// <summary>
/// Why a library is unavailable. The kinds are told apart because each one has a different way out: a damaged file is
/// restored from a version or replaced by an empty library, a foreign file and a newer file are never replaced, and an
/// access failure is retried.
/// </summary>
public enum LibraryFailureKind
{
    NotLoaded,
    /// <summary>The file claims the library format, but its content cannot be read (see <see cref="LibraryDataProblem.Damaged"/>).</summary>
    Damaged,
    /// <summary>The file is well-formed JSON of another format.</summary>
    ForeignFormat,
    /// <summary>A newer SpanDraft wrote the file.</summary>
    NewerVersion,
    /// <summary>The file could not be accessed: permissions, a lock held by another program or another I/O failure.</summary>
    Access
}

/// <summary>Why a library is unavailable. Technical only: the UI translates it into its own messages.</summary>
public sealed record LibraryFailure(LibraryFailureKind Kind, Exception? Cause = null)
{
    public static readonly LibraryFailure NotLoaded = new(LibraryFailureKind.NotLoaded);

    public static bool IsFailure(Exception e) => e is IOException or UnauthorizedAccessException or System.Security.SecurityException
        or LibraryFormatException or JsonException or ArgumentException or NotSupportedException or OverflowException;

    public static LibraryFailure From(Exception e) => new(e switch
    {
        LibraryFormatException { Problem: LibraryDataProblem.ForeignFormat } => LibraryFailureKind.ForeignFormat,
        LibraryFormatException { Problem: LibraryDataProblem.NewerVersion } => LibraryFailureKind.NewerVersion,
        IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException => LibraryFailureKind.Access,
        _ => LibraryFailureKind.Damaged
    }, e);
}

/// <summary>One immutable published state: either a snapshot (Available) or a failure (Unavailable), never an empty writable fallback.</summary>
public sealed record LibraryState<TLibrary>(TLibrary? Snapshot, long Revision, LibraryFailure? Failure) where TLibrary : class
{
    public bool IsAvailable => Failure is null;

    /// <summary>
    /// The exact bytes the state was read from or last written as; null when there was no file or it could not be read.
    /// Every write expects the file to still hold them.
    /// </summary>
    internal byte[]? Content { get; init; }

    /// <summary>True when <see cref="Content"/> is known, also for an unusable file; false after an access failure.</summary>
    internal bool HasKnownContent { get; init; }

    /// <summary>Findings of a readable file that block changes until the user reviewed them.</summary>
    public ILibraryReview? Review { get; init; }

    /// <summary>A write found the file changed outside this library: the snapshot is outdated until a reload.</summary>
    public bool IsOutdated { get; init; }

    /// <summary>
    /// The checked versions of a damaged or missing library file, read when the state was read: what it offers to
    /// restore. Null for every other state; the version history reads them on demand.
    /// </summary>
    public LibraryVersionInventory? Versions { get; init; }

    /// <summary>The file does not exist (a new or deleted library).</summary>
    internal bool IsMissing => IsAvailable && HasKnownContent && Content is null;
}

public enum LibraryConflictKind
{
    AlreadyExists, OriginalMissing, OriginalChanged, TargetNameTaken,
    /// <summary>The expected group instance is no longer in the library (deleted, renamed or replaced).</summary>
    GroupMissing,
    /// <summary>A group of that name exists already, also when it was created concurrently.</summary>
    GroupAlreadyExists,
    /// <summary>The set of member names differs from the one the user confirmed.</summary>
    GroupMembersChanged,
    /// <summary>The order of the group instances differs from the one the move started from.</summary>
    GroupOrderChanged,
    /// <summary>The library file was changed outside this library since it was read; nothing was written.</summary>
    FileChanged,
    /// <summary>The library is not in the state the operation was offered for (for example: it was reloaded meanwhile).</summary>
    StateChanged,
    /// <summary>The version or file to restore no longer holds what was checked; nothing was written.</summary>
    SourceChanged
}

public enum LibraryMutationOutcome { Committed, Unavailable, Conflict, Invalid, PersistFailed }

public sealed record LibraryMutationResult(LibraryMutationOutcome Outcome, long Revision = 0,
    LibraryConflictKind? Conflict = null, Exception? Failure = null)
{
    public bool Succeeded => Outcome == LibraryMutationOutcome.Committed;
    internal static LibraryMutationResult Committed(long revision) => new(LibraryMutationOutcome.Committed, revision);
    internal static LibraryMutationResult Unavailable() => new(LibraryMutationOutcome.Unavailable);
    internal static LibraryMutationResult Conflicted(LibraryConflictKind kind) => new(LibraryMutationOutcome.Conflict, Conflict: kind);
    internal static LibraryMutationResult Invalid(Exception e) => new(LibraryMutationOutcome.Invalid, Failure: e);
    internal static LibraryMutationResult PersistFailed(Exception e) => new(LibraryMutationOutcome.PersistFailed, Failure: e);
}

public sealed record LibraryChangedEventArgs(long Revision);
