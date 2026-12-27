using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

/// <summary>Reads the versions of the test library file <c>library.json</c> as the in-memory file store holds them.</summary>
internal static class LibraryVersionTestSupport
{
    internal static string VersionsDirectory => Path.Combine("Backups", "library");

    internal sealed record Kept(string Path, long Sequence, string Reason, bool Pending, byte[] Content);

    /// <summary>Every version, oldest first (by its sequence number).</summary>
    internal static Kept[] Versions(Files files) => files.FilesIn(VersionsDirectory)
        .Select(path =>
        {
            string name = System.IO.Path.GetFileName(path);
            string[] parts = name.Split('_');
            string reason = parts[3].Split('.')[0];
            return new Kept(path, long.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), reason,
                name.Contains(".pending.", StringComparison.Ordinal), Content(files, path));
        })
        .OrderBy(k => k.Sequence).ToArray();

    /// <summary>The library content of a version, unpacked with the platform's own GZip reader and not by the code under test.</summary>
    internal static byte[] Content(Files files, string path)
    {
        byte[] stored = files.Content(path)!;
        if (!path.EndsWith(".gz", StringComparison.Ordinal)) return stored;
        using var gzip = new System.IO.Compression.GZipStream(new MemoryStream(stored), System.IO.Compression.CompressionMode.Decompress);
        using var content = new MemoryStream();
        gzip.CopyTo(content);
        return content.ToArray();
    }

    internal static Kept Newest(Files files) => Versions(files)[^1];
}
