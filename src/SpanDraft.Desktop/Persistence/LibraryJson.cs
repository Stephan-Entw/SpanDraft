using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpanDraft.Desktop.Persistence;

/// <summary>Why the content of a library file cannot be used. Each kind has its own way out for the user.</summary>
public enum LibraryDataProblem
{
    /// <summary>The file claims the expected format, but its content cannot be read: broken JSON, an invalid
    /// header, an unknown older version or invalid values. Only such a file is ever replaced by an empty library.</summary>
    Damaged,
    /// <summary>Well-formed JSON that is no file of the expected format, for example another SpanDraft file.</summary>
    ForeignFormat,
    /// <summary>The expected format in a version newer than this build reads: a newer SpanDraft wrote it.</summary>
    NewerVersion
}

public sealed class LibraryFormatException(string message, Exception? inner = null,
    LibraryDataProblem problem = LibraryDataProblem.Damaged) : Exception(message, inner)
{
    public LibraryDataProblem Problem { get; } = problem;
}

internal static class LibraryJson
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false
    };

    internal static TResult Read<TFile, TResult>(ReadOnlySpan<byte> bytes, string expectedFormat, int expectedVersion,
        Func<TFile, TResult> map) where TFile : class =>
        Read(bytes, expectedFormat, [expectedVersion],
            (_, root) => map(Required(root.Deserialize<TFile>(Options), "library")));

    /// <summary>Reads a file whose format is known in several versions; <paramref name="map"/> receives the version found.</summary>
    internal static TResult Read<TResult>(ReadOnlySpan<byte> bytes, string expectedFormat, IReadOnlyCollection<int> supportedVersions,
        Func<int, JsonElement, TResult> map)
    {
        try
        {
            var root = ReadHeader(bytes, expectedFormat, supportedVersions, out int version);
            return map(version, root);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or OverflowException)
        {
            throw new LibraryFormatException("Invalid library data: " + e.Message, e);
        }
    }

    internal static TFile ReadFile<TFile>(JsonElement root) where TFile : class => Required(root.Deserialize<TFile>(Options), "library");

    // The only place that reads JsonElement values by hand: invalid UTF-8 or a lone surrogate surfaces here as an
    // InvalidOperationException, while the serializer reports the same defect as a JsonException.
    // Classification: text that is no JSON is damage (a truncated or overwritten file); well-formed JSON without the
    // expected format name is a foreign file; the expected format with a higher version is a newer file; every other
    // defect behind a matching format name is damage.
    private static JsonElement ReadHeader(ReadOnlySpan<byte> bytes, string expectedFormat, IReadOnlyCollection<int> supportedVersions, out int version)
    {
        try
        {
            var root = JsonElement.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format)
                || format.ValueKind != JsonValueKind.String || format.GetString() != expectedFormat)
                throw new LibraryFormatException("Not a " + expectedFormat + " file.", problem: LibraryDataProblem.ForeignFormat);
            if (!root.TryGetProperty("formatVersion", out var versionElement) || versionElement.ValueKind != JsonValueKind.Number
                || !versionElement.TryGetInt32(out version))
                throw new LibraryFormatException("Missing or invalid library format version.");
            if (version > supportedVersions.Max())
                throw new LibraryFormatException("The library was written in a newer format version.", problem: LibraryDataProblem.NewerVersion);
            if (!supportedVersions.Contains(version))
                throw new LibraryFormatException("Unsupported library format version.");
            return root;
        }
        catch (InvalidOperationException e)
        {
            throw new LibraryFormatException("Invalid library data: " + e.Message, e);
        }
    }

    internal static T Required<T>(T? value, string field) where T : class => value
        ?? throw new LibraryFormatException("Missing or null field: " + field);

    internal static double Number(double value, string field) => double.IsFinite(value) ? value
        : throw new LibraryFormatException("Non-finite number: " + field);
}

/// <summary>The complete check of library content that versions and writes rely on, shared by both library formats.</summary>
internal static class LibraryContent
{
    internal static LibraryContentCheck Check<T>(byte[] bytes, Func<byte[], T> read, Func<T, (int Entries, bool NeedsReview)> describe)
    {
        T library;
        try { library = read(bytes); }
        catch (LibraryFormatException e)
        {
            return new(e.Problem switch
            {
                LibraryDataProblem.ForeignFormat => LibraryContentKind.ForeignFormat,
                LibraryDataProblem.NewerVersion => LibraryContentKind.NewerVersion,
                _ => LibraryContentKind.Damaged
            }, 0);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException or FormatException
            or NotSupportedException or OverflowException or KeyNotFoundException or NullReferenceException)
        {
            return new(LibraryContentKind.Damaged, 0);
        }
        var (entries, review) = describe(library);
        return new(review ? LibraryContentKind.NeedsReview : LibraryContentKind.Intact, entries);
    }
}
