using System.Globalization;
using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop.State;

public enum AutoNameKind { Support, Force, Moment, DistributedLoad, MomentRelease }
public enum NameValidationError { None, Empty, Duplicate, Reserved, TooLong }
public readonly record struct AutoNameCandidate(AutoNameKind Kind, long Ordinal, string Name);

/// <summary>Project counters, independent of current names. Only successful creation advances them.</summary>
public sealed record NamingState
{
    public NamingState(long nextSupportOrdinal = 1, long nextForceNumber = 1, long nextMomentNumber = 1,
        long nextDistributedLoadNumber = 1, long nextMomentReleaseNumber = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(nextSupportOrdinal, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(nextForceNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(nextMomentNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(nextDistributedLoadNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(nextMomentReleaseNumber, 1);
        NextSupportOrdinal = nextSupportOrdinal;
        NextForceNumber = nextForceNumber;
        NextMomentNumber = nextMomentNumber;
        NextDistributedLoadNumber = nextDistributedLoadNumber;
        NextMomentReleaseNumber = nextMomentReleaseNumber;
    }
    public long NextSupportOrdinal { get; }
    public long NextForceNumber { get; }
    public long NextMomentNumber { get; }
    public long NextDistributedLoadNumber { get; }
    public long NextMomentReleaseNumber { get; }

    /// <summary>True when no counter of this state is below the corresponding counter of <paramref name="other"/>.</summary>
    public bool IsNotBehind(NamingState other) => NextSupportOrdinal >= other.NextSupportOrdinal
        && NextForceNumber >= other.NextForceNumber && NextMomentNumber >= other.NextMomentNumber
        && NextDistributedLoadNumber >= other.NextDistributedLoadNumber
        && NextMomentReleaseNumber >= other.NextMomentReleaseNumber;

    public long Next(AutoNameKind kind) => kind switch
    {
        AutoNameKind.Support => NextSupportOrdinal,
        AutoNameKind.Force => NextForceNumber,
        AutoNameKind.Moment => NextMomentNumber,
        AutoNameKind.DistributedLoad => NextDistributedLoadNumber,
        AutoNameKind.MomentRelease => NextMomentReleaseNumber,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public NamingState Consume(AutoNameCandidate candidate)
    {
        if (candidate.Ordinal < Next(candidate.Kind) || candidate.Name != EntityNaming.Format(candidate.Kind, candidate.Ordinal))
            throw new ArgumentException("Candidate is stale or inconsistent.", nameof(candidate));
        long next = checked(candidate.Ordinal + 1);
        return candidate.Kind switch
        {
            AutoNameKind.Support => With(support: next),
            AutoNameKind.Force => With(force: next),
            AutoNameKind.Moment => With(moment: next),
            AutoNameKind.DistributedLoad => With(distributed: next),
            AutoNameKind.MomentRelease => With(release: next),
            _ => throw new ArgumentOutOfRangeException(nameof(candidate))
        };
    }

    private NamingState With(long? support = null, long? force = null, long? moment = null, long? distributed = null,
        long? release = null) => new(support ?? NextSupportOrdinal, force ?? NextForceNumber, moment ?? NextMomentNumber,
        distributed ?? NextDistributedLoadNumber, release ?? NextMomentReleaseNumber);
}

public static class EntityNaming
{
    public static bool IsReserved(string name) => EditorSelfWeight.IsSelfWeightName(name.Trim());
    public static string Normalize(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return name.Trim();
    }

    /// <summary>
    /// Longest identifier of a user-defined entity, in .NET string length after trimming. Derived display names
    /// (self-weight, combined supports, segments) are not limited.
    /// </summary>
    public const int MaxNameLength = 3;

    /// <summary>Longest automatic name: a letter with at most two digits, or up to three letters for supports.</summary>
    public const int MaxAutoNameLength = MaxNameLength;

    /// <summary>
    /// True when a stored identifier no longer meets the current naming contract and must be resolved before the
    /// project becomes editable: it is reserved for self-weight or longer than <see cref="MaxNameLength"/>.
    /// </summary>
    public static bool RequiresNameResolution(string name) =>
        IsReserved(name) || name.Trim().Length > MaxNameLength;

    /// <summary>
    /// The next free automatic name, or null when every name that would follow is longer than
    /// <see cref="MaxAutoNameLength"/>. The entity is then named by hand.
    /// </summary>
    public static AutoNameCandidate? Peek(EditorDocument document, AutoNameKind kind)
    {
        var occupied = document.NamedEntities.Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        occupied.Add(EditorSelfWeight.Symbol);
        return Peek(document.NamingState, kind, occupied);
    }

    /// <summary>
    /// The first automatic name from the counter of <paramref name="state"/> that is neither in
    /// <paramref name="occupied"/> nor reserved; null once the names exceed <see cref="MaxAutoNameLength"/>.
    /// The counters are not consumed.
    /// </summary>
    public static AutoNameCandidate? Peek(NamingState state, AutoNameKind kind, IReadOnlySet<string> occupied)
    {
        long ordinal = state.Next(kind);
        while (true)
        {
            string name = Format(kind, ordinal);
            if (name.Length > MaxAutoNameLength) return null;
            if (!occupied.Contains(name) && !IsReserved(name)) return new(kind, ordinal, name);
            ordinal = checked(ordinal + 1);
        }
    }

    public static string Format(AutoNameKind kind, long ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(ordinal, 1);
        if (kind == AutoNameKind.Support)
        {
            string result = "";
            do
            {
                ordinal--;
                result = (char)('A' + ordinal % 26) + result;
                ordinal /= 26;
            } while (ordinal > 0);
            return result;
        }
        return kind switch
        {
            AutoNameKind.Force => "F" + ordinal.ToString(CultureInfo.InvariantCulture),
            AutoNameKind.Moment => "M" + ordinal.ToString(CultureInfo.InvariantCulture),
            AutoNameKind.DistributedLoad => "q" + ordinal.ToString(CultureInfo.InvariantCulture),
            // G for Gelenk; never the bare reserved self-weight symbol, which has no number.
            AutoNameKind.MomentRelease => "G" + ordinal.ToString(CultureInfo.InvariantCulture),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    /// <summary>The message of a rejected name; null for an accepted one.</summary>
    public static string? Message(NameValidationError error) => error switch
    {
        NameValidationError.Empty => Strings.EmptyEntityName,
        NameValidationError.Duplicate => Strings.DuplicateEntityName,
        NameValidationError.Reserved => Strings.ReservedEntityName,
        NameValidationError.TooLong => Strings.EntityNameTooLong,
        _ => null
    };

    public static bool TryNormalize(EditorDocument document, string? name, Guid? exclude,
        out string normalized, out NameValidationError error)
    {
        string trimmed = name?.Trim() ?? "";
        normalized = trimmed;
        error = trimmed.Length == 0 ? NameValidationError.Empty
            : IsReserved(trimmed) && !document.NamedEntities.Any(e => e.Id == exclude && e.Name == trimmed)
                ? NameValidationError.Reserved
            : trimmed.Length > MaxNameLength ? NameValidationError.TooLong
            : document.NamedEntities.Any(e => e.Id != exclude && StringComparer.OrdinalIgnoreCase.Equals(e.Name, trimmed))
                ? NameValidationError.Duplicate : NameValidationError.None;
        return error == NameValidationError.None;
    }
}
