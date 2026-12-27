namespace SpanDraft.Desktop.Persistence;

/// <summary>
/// Recognizes the files SpanDraft manages itself, which nothing the user writes elsewhere, such as an export, may replace:
/// both libraries, their versions and holds, and the notes about the folder. In a folder of libraries these names are
/// taken; everything else there belongs to the user. The data area belongs to SpanDraft completely.
/// </summary>
/// <remarks>
/// A folder of libraries is one the caller knows, or any that has one of the notes: so a folder that was used before, or that
/// is reached through another spelling such as a drive letter for a network share, is recognized as well.
/// </remarks>
internal static class ManagedLibraryFiles
{
    private static readonly string[] Libraries = [LibraryFolder.MaterialsName, LibraryFolder.SectionsName];
    private static readonly string[] Notes = [LibraryFolder.NoteName, LibraryFolder.MarkName, LibraryFolder.MovedName];
    private static readonly HashSet<string> Names = new(
        [.. Notes, .. Libraries, .. Libraries.Select(n => $".{n}.lock"), .. Libraries.Select(n => $".{n}.restore"), $".{LibraryFolder.NoteName}.lock"], StringComparer.OrdinalIgnoreCase);

    /// <param name="folders">The folders known to hold libraries.</param>
    /// <param name="dataArea">The data area of SpanDraft, in which every file counts; null if there is none.</param>
    internal static async Task<bool> ContainAsync(IProjectFileStore files, string path, IEnumerable<string> folders, string? dataArea)
    {
        var known = folders.SelectMany(Spellings).ToArray();
        var area = dataArea is null ? [] : Spellings(dataArea).ToArray();
        foreach (string target in Spellings(path))
        {
            if (area.Any(a => IsBelow(target, a))) return true;
            string name = Path.GetFileName(target);
            for (string? folder = Path.GetDirectoryName(target); folder is not null; folder = Path.GetDirectoryName(folder))
                if (IsManagedName(folder, target, name) && (known.Any(k => IsSame(k, folder)) || await HasNoteAsync(files, folder))) return true;
        }
        return false;
    }

    private static bool IsManagedName(string folder, string target, string name)
    {
        string relative = Path.GetRelativePath(folder, target);
        if (relative == name && Names.Contains(name)) return true;
        // The folders of the versions as well: a file in their place would prevent every save.
        return Libraries.Select(n => new LibraryVersionNames(Path.Combine(folder, n)).Directory)
            .Any(versions => IsBelow(target, versions) || IsBelow(versions, target));
    }

    private static async Task<bool> HasNoteAsync(IProjectFileStore files, string folder)
    {
        foreach (string note in Notes)
            try { if (await files.ReadAsync(Path.Combine(folder, note)) is not null) return true; }
            // A note that cannot be read is there; what it protects is not put at risk.
            catch (Exception e) when (LibraryFile.IsIo(e)) { return true; }
        return false;
    }

    /// <summary>The path as given, with every link of its folder resolved, and, for an existing file, as it is stored.</summary>
    private static IEnumerable<string> Spellings(string path)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        yield return full;
        if (Path.GetDirectoryName(full) is { } folder && Physical(() => Path.Combine(PhysicalPath.OfPossiblyMissingDirectory(folder), Path.GetFileName(full))) is { } resolved)
            yield return resolved;
        if (Physical(() => PhysicalPath.Of(full)) is { } stored) yield return stored;
    }

    // A path that cannot be resolved, such as one on a network share, counts as it is spelled.
    private static string? Physical(Func<string> resolve)
    {
        try { return resolve(); }
        catch (Exception e) when (LibraryFile.IsIo(e) || e is ArgumentException) { return null; }
    }

    private static bool IsSame(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool IsBelow(string path, string folder) => (path + Path.DirectorySeparatorChar)
        .StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
