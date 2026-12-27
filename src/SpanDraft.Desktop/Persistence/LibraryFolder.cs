using System.Text.Json;

namespace SpanDraft.Desktop.Persistence;

/// <summary>
/// The folder the user chose for the libraries cannot be reached, is another folder now, or the note of its location cannot be
/// read. It is never taken for an empty library, and nothing is created in its place.
/// </summary>
public sealed class LibraryFolderUnavailableException(string folder, Exception? inner = null)
    : IOException($"The library folder '{folder}' is not available.", inner)
{
    public string Folder { get; } = folder;
}

/// <summary>The files changed between the preview of a change of the folder and the change; nothing was switched.</summary>
public sealed class LibraryFolderChangedException() : IOException("The libraries changed since the folder was examined.");

/// <summary>Why a folder is no place for the libraries.</summary>
public enum LibraryFolderProblem
{
    None,
    /// <summary>It is the folder in use, or a part of it.</summary>
    InUse,
    /// <summary>There is no such folder.</summary>
    Missing,
    /// <summary>SpanDraft cannot write there.</summary>
    NotWritable,
    /// <summary>It lacks what safe saving needs: exclusive locks, atomic replacement, or renaming without overwriting.</summary>
    Unsuitable,
    /// <summary>The libraries that would be copied do not fit.</summary>
    NoSpace,
    /// <summary>The library found there is damaged or incomplete, while the one in use has content.</summary>
    Damaged,
    /// <summary>The file found there under the name of the library is something else.</summary>
    ForeignFormat,
    /// <summary>A newer SpanDraft wrote the library found there.</summary>
    NewerVersion
}

/// <summary>Where a folder is, as far as that matters for saving.</summary>
public enum LibraryFolderKind { Local, Network, CloudSynced }

/// <summary>What the folder change does with one library.</summary>
public enum LibraryFolderStep
{
    /// <summary>Neither folder has it.</summary>
    Nothing,
    /// <summary>Copy the missing library or complete its matching history.</summary>
    Copy,
    /// <summary>The target already has the same library and all its versions.</summary>
    Same,
    /// <summary>The target has another one, which is used as it is. The one in use so far stays where it is.</summary>
    UseTarget,
    /// <summary>
    /// The target has an earlier state of the same library, for example after going back to a previous folder. The current
    /// state replaces it; the earlier one is a version of the library already.
    /// </summary>
    Update
}

/// <summary>The content of a library as the user recognizes it.</summary>
/// <param name="SavedUtc">When it was saved; null when no version tells.</param>
public sealed record LibraryFolderState(int Entries, DateTime? SavedUtc);

/// <summary>A library in the target that would take the place of another one with content; they are never merged.</summary>
public sealed record LibraryFolderDifference(bool IsSections, LibraryFolderState There, LibraryFolderState Here);

/// <summary>What a change to <see cref="Folder"/> would do; nothing was written yet.</summary>
public sealed record LibraryFolderPreview(string Folder, LibraryFolderProblem Problem, LibraryFolderKind Kind,
    LibraryFolderStep Materials, LibraryFolderStep Sections)
{
    /// <summary>Neither the target nor the folder in use has a library: the change would start with empty ones.</summary>
    public bool IsEmpty => Materials == LibraryFolderStep.Nothing && Sections == LibraryFolderStep.Nothing;
    /// <summary>Which library <see cref="Problem"/> is about, if it is about the content of one.</summary>
    public bool ProblemIsInSections { get; init; }
    /// <summary>The libraries whose entries would no longer be shown after the change; the user has to agree to that.</summary>
    public IReadOnlyList<LibraryFolderDifference> Differences { get; init; } = [];
    /// <summary>
    /// What an agreement to the change is about besides the steps: the folder in use, and the content of both libraries
    /// wherever entries would no longer be shown. Numbers and times alone do not tell two states of a library apart.
    /// </summary>
    internal string Basis { get; init; } = "";
    /// <summary>The change would still do the same to the same libraries, so an agreement to it holds.</summary>
    public bool HasSameEffect(LibraryFolderPreview other) => other is not null
        && (Folder, Problem, Materials, Sections, Basis) == (other.Folder, other.Problem, other.Materials, other.Sections, other.Basis);
}

/// <summary>
/// The one folder with both personal libraries and their versions, and the only place that decides where it is.
/// </summary>
/// <remarks>
/// The shared folder belongs to the user and not to an installation: on Windows <c>%USERPROFILE%\SpanDraft\Libraries</c>, which
/// the Store and the installer edition reach alike and no uninstall removes. A folder of the user's choice is noted there in
/// <see cref="NoteName"/>; the chosen folder carries the same identifier in <see cref="MarkName"/>, so an empty mount point or
/// another folder of the same name is recognized. Libraries of earlier versions in the data area of an edition are copied once;
/// they are never moved, changed or deleted.
/// </remarks>
public sealed class LibraryFolder
{
    internal const string NoteName = "library-location.json", MarkName = "library-folder.json", MovedName = "libraries-moved.json";
    internal const string MaterialsName = "material-library.json", SectionsName = "section-library.json";
    private const string NoteFormat = "SpanDraft.LibraryLocation", MarkFormat = "SpanDraft.LibraryFolder", MovedFormat = "SpanDraft.LibrariesMoved";
    private static readonly string[] Names = [MaterialsName, SectionsName];

    private readonly IProjectFileStore _files;
    private readonly string _shared, _local;
    private readonly Func<string, LibraryFolderKind> _kind;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Place? _place;
    private bool _migrated;

    /// <summary>A folder and the identifier it must carry; without one it is the shared folder itself.</summary>
    /// <param name="FallbackFor">Set only for the data area that is used because its libraries could not be copied to this place yet.</param>
    private sealed record Place(string Folder, string? Id, Place? FallbackFor = null);

    /// <param name="shared">The folder of the user that every edition reaches.</param>
    /// <param name="local">The data area of this edition, where earlier versions kept the libraries; the same folder if there is only one.</param>
    public LibraryFolder(IProjectFileStore files, string shared, string local, Func<string, LibraryFolderKind>? kind = null)
    {
        ArgumentNullException.ThrowIfNull(files);
        (_files, _shared, _local) = (files, Path.GetFullPath(shared), Path.GetFullPath(local));
        _kind = kind ?? KindOf;
    }

    /// <summary>
    /// The folder of this process. Only Windows has two editions with separate data areas; an isolated data directory and the
    /// other systems keep the libraries in the one data area.
    /// </summary>
    public static LibraryFolder Local(IProjectFileStore files)
    {
        string area = LocalDataArea.Directory;
        bool shared = OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable(LocalDataArea.OverrideVariable) is null
            && Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) is { Length: > 0 };
        return new(files, shared ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "SpanDraft", "Libraries") : area, area);
    }

    /// <summary>The folder in use as last determined.</summary>
    public string Current => _place?.Folder ?? _shared;
    internal bool IsCurrent(string folder) => SameFolder(Current, folder);

    /// <summary>
    /// The data area whose earlier libraries differ from the shared ones: they stay there untouched, and the user is told once
    /// where they are.
    /// </summary>
    public string? LeftBehind { get; private set; }

    /// <summary><see cref="LeftBehind"/> for the one message about it; later calls return null.</summary>
    internal string? TakeLeftBehind()
    {
        string? folder = _told ? null : LeftBehind;
        _told |= folder is not null;
        return folder;
    }
    private bool _told;

    internal async Task<MaterialLibraryStore> OpenMaterialsAsync()
    {
        var place = await LocateAsync();
        return new(_files, Path.Combine(place.Folder, MaterialsName), Ensure(place)) { File = { Guard = new(this, place) } };
    }

    internal async Task<SectionLibraryStore> OpenSectionsAsync()
    {
        var place = await LocateAsync();
        return new(_files, Path.Combine(place.Folder, SectionsName), Ensure(place)) { File = { Guard = new(this, place) } };
    }

    // Only the shared folder is ever created; a chosen one that is missing is not available.
    private static Action? Ensure(Place place) => place.Id is null ? () => Directory.CreateDirectory(place.Folder) : null;

    /// <summary>What a library file asks before it is read or written.</summary>
    internal sealed class FolderGuard
    {
        private readonly LibraryFolder _owner;
        private readonly Place _place;
        internal FolderGuard(LibraryFolder owner, object place) => (_owner, _place) = (owner, (Place)place);

        internal bool SamePlace(FolderGuard? other) => other is not null && other._place == _place;

        /// <exception cref="LibraryFolderUnavailableException">The chosen folder is not there.</exception>
        internal Task EnsureAvailableAsync() => _owner.EnsureAvailableAsync(_place);
        /// <summary>False once the libraries were moved to another folder, also by another edition or process.</summary>
        internal Task<bool> IsInUseAsync() => _owner.IsInUseAsync(_place);

        /// <summary>
        /// Both: the folder is still the noted one and still carries its identifier. Whatever changes or removes files asks
        /// this right before, under the writer lock.
        /// </summary>
        internal async Task<bool> IsValidAsync()
        {
            try { await EnsureAvailableAsync(); return await IsInUseAsync(); }
            catch (Exception e) when (LibraryFile.IsIo(e)) { return false; }
        }

        /// <summary>Whether a path is a file SpanDraft manages itself, in this folder or any other it knows of.</summary>
        internal async Task<bool> IsManagedAsync(string path)
        {
            var folders = new List<string> { _place.Folder, _owner._shared, _owner._local };
            // Another process may have changed the folder since.
            try { if (await _owner.ReadNoteAsync() is { } noted) folders.Add(noted.Folder); }
            catch (LibraryFolderUnavailableException) { }
            return await ManagedLibraryFiles.ContainAsync(_owner._files, path, folders, _owner._local);
        }
    }

    private async Task<Place> LocateAsync()
    {
        await _gate.WaitAsync();
        try
        {
            var noted = await ReadNoteAsync() ?? new(_shared, null);
            if (SameFolder(_shared, _local) || SameFolder(noted.Folder, _local) || _migrated) return _place = noted;
            // Published once: an examination that runs meanwhile still finds the fallback that is in use.
            var found = noted;
            try
            {
                await EnsureAvailableAsync(noted);
                // An edition that has libraries of its own brings them along once. Until that succeeded it goes on with its own.
                if (await MigrateAsync(noted)) _migrated = true;
                else found = new(_local, null, FallbackFor: noted);
            }
            finally { _place = found; }
            return found;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Whether the libraries are still in a place, whatever this process knows: the noted folder is asked every time. The
    /// data area as a fallback counts only until any process copied its libraries or noted another folder.
    /// </summary>
    private async Task<bool> IsInUseAsync(Place place)
    {
        try
        {
            var noted = await ReadNoteAsync() ?? new(_shared, null);
            return place.FallbackFor is { } target ? noted == target && await _files.ReadAsync(MovedPath) is null : SameFolder(noted.Folder, place.Folder);
        }
        catch (LibraryFolderUnavailableException) { return false; }
    }

    private string MovedPath => Path.Combine(_local, MovedName);

    private async Task<bool> MigrateAsync(Place target)
    {
        try
        {
            if (await _files.ReadAsync(MovedPath) is not null) return true;
            var source = new Place(_local, null);
            var own = new bool[Names.Length];
            for (int i = 0; i < Names.Length; i++) own[i] = await HasLibraryAsync(_local, Names[i]);
            if (!own.Contains(true)) return true;
            if (target.Id is null) await _files.CreateDirectoryAsync(target.Folder);
            // Noted before the locks are released, so that no instance that still uses the data area saves there in between.
            var steps = await CopyAsync(source, target.Folder, approved: null,
                activate: () => _files.WriteAtomicAsync(MovedPath, Json(MovedFormat, ("folder", target.Folder))), migrationTarget: target);
            if (steps.Zip(own).Any(s => s is (LibraryFolderStep.UseTarget, true))) LeftBehind = _local;
            return true;
        }
        catch (Exception e) when (e is not LibraryFolderUnavailableException && LibraryFile.IsIo(e)) { return false; }
    }

    // ---- where it is ------------------------------------------------------------------------------------------------

    private string NotePath => Path.Combine(_shared, NoteName);

    private async Task<Place?> ReadNoteAsync()
    {
        byte[]? bytes;
        try { bytes = await _files.ReadAsync(NotePath); }
        catch (Exception e) when (LibraryFile.IsIo(e)) { throw new LibraryFolderUnavailableException(_shared, e); }
        if (bytes is null) return null;
        // An unreadable note is no reason to go on with an empty library in the shared folder.
        return Field(bytes, NoteFormat, "folder") is { } folder && Path.IsPathFullyQualified(folder) && Field(bytes, NoteFormat, "id") is { } id
            ? new(folder, id) : throw new LibraryFolderUnavailableException(NotePath);
    }

    private async Task EnsureAvailableAsync(Place place)
    {
        if (place.Id is null) return;
        byte[]? mark;
        try { mark = await _files.ReadAsync(Path.Combine(place.Folder, MarkName)); }
        catch (Exception e) when (LibraryFile.IsIo(e)) { throw new LibraryFolderUnavailableException(place.Folder, e); }
        if (mark is null || Field(mark, MarkFormat, "id") != place.Id) throw new LibraryFolderUnavailableException(place.Folder);
    }

    private static byte[] Json(string format, params (string Name, string Value)[] fields)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new() { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("format", format); writer.WriteNumber("formatVersion", 1);
            foreach (var (name, value) in fields) writer.WriteString(name, value);
            writer.WriteEndObject();
        }
        return stream.ToArray();
    }

    private static string? Field(byte[] bytes, string format, string name)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("format", out var f) && f.ValueKind == JsonValueKind.String && f.GetString() == format
                && root.TryGetProperty("formatVersion", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int version) && version == 1
                && root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    private static bool SameFolder(string a, string b) => string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>Whether two paths lead to one folder, however they are spelled: what is written in one is found in the other.</summary>
    private async Task<bool> IsOneFolderAsync(string folder, string other)
    {
        if (SameFolder(folder, other)) return true;
        string probe = $".spandraft-probe-{Guid.NewGuid():N}", written = Path.Combine(other, probe);
        try
        {
            await _files.WriteAtomicAsync(written, [1]);
            return await _files.ReadAsync(Path.Combine(folder, probe)) is not null;
        }
        finally
        {
            try { await _files.DeleteAsync(written); }
            catch (Exception e) when (LibraryFile.IsIo(e)) { }
        }
    }

    // ---- change of the folder ---------------------------------------------------------------------------------------

    /// <summary>Examines a folder the user chose and tells what a change would do. Writes only short-lived probe files there.</summary>
    public async Task<LibraryFolderPreview> InspectAsync(string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var kind = _kind(folder);
        LibraryFolderPreview Refuse(LibraryFolderProblem problem) => new(folder, problem, kind, LibraryFolderStep.Nothing, LibraryFolderStep.Nothing);
        Place? source;
        try { source = await SourceAsync(); }
        catch (Exception e) when (LibraryFile.IsIo(e)) { return Refuse(LibraryFolderProblem.Unsuitable); }
        if (source is not null && (SameFolder(folder, source.Folder) || IsInside(folder, Path.Combine(source.Folder, "Backups")))) return Refuse(LibraryFolderProblem.InUse);
        if (await FindProblemAsync(folder) is not LibraryFolderProblem.None and var problem) return Refuse(problem);
        try
        {
            // Also by another spelling it is the folder in use.
            if (source is not null && await IsOneFolderAsync(source.Folder, folder)) return Refuse(LibraryFolderProblem.InUse);
            var preview = await ExamineAsync(source, folder, kind);
            long needed = 0;
            foreach (var (step, name) in new[] { preview.Materials, preview.Sections }.Zip(Names))
                if (step is LibraryFolderStep.Copy or LibraryFolderStep.Update) needed += await SizeToCopyAsync(source!.Folder, folder, name);
            return needed > 0 && await _files.AvailableSpaceAsync(folder) < needed + SpaceReserve ? Refuse(LibraryFolderProblem.NoSpace) : preview;
        }
        catch (Exception e) when (LibraryFile.IsIo(e)) { return Refuse(LibraryFolderProblem.Unsuitable); }
    }

    /// <summary>What a change would do with the libraries as they are now; the change itself asks it again under the writer locks.</summary>
    private async Task<LibraryFolderPreview> ExamineAsync(Place? source, string folder, LibraryFolderKind kind)
    {
        var differences = new List<LibraryFolderDifference>();
        var basis = new System.Text.StringBuilder().Append(source?.Folder).Append('|').Append(source?.Id);
        var steps = new LibraryFolderStep[Names.Length];
        for (int i = 0; i < Names.Length; i++)
        {
            steps[i] = await StepAsync(source, folder, Names[i]);
            if (steps[i] != LibraryFolderStep.UseTarget || source is null) continue;
            var (problem, difference, contents) = await CompareAsync(source.Folder, folder, Names[i]);
            if (problem != LibraryFolderProblem.None)
                return new(folder, problem, kind, LibraryFolderStep.Nothing, LibraryFolderStep.Nothing) { ProblemIsInSections = Names[i] == SectionsName };
            if (difference is null) continue;
            differences.Add(difference); basis.Append('|').Append(Names[i]).Append('|').Append(contents);
        }
        return new(folder, LibraryFolderProblem.None, kind, steps[0], steps[1]) { Differences = differences, Basis = basis.ToString() };
    }

    // Room for the notes, the locks and the next save beside what is copied.
    private const long SpaceReserve = 1024 * 1024;

    private static LibraryContentCheck Check(string name, byte[] content) => name == SectionsName ? SectionLibraryStore.Check(content) : MaterialLibraryStore.Check(content);

    /// <summary>
    /// What it means to use the other library of the target. One that cannot be used never takes the place of one with
    /// content; without content here, a damaged one is accepted, because its page offers to restore its versions.
    /// </summary>
    /// <returns>With a difference also the hashes of both contents.</returns>
    private async Task<(LibraryFolderProblem Problem, LibraryFolderDifference? Difference, string? Contents)> CompareAsync(string source, string target, string name)
    {
        byte[]? here = await _files.ReadAsync(Path.Combine(source, name)), there = await _files.ReadAsync(Path.Combine(target, name));
        LibraryContentCheck? found = there is null ? null : Check(name, there), used = here is null ? null : Check(name, here);
        if (found?.Kind == LibraryContentKind.NewerVersion) return (LibraryFolderProblem.NewerVersion, null, null);
        if (found?.Kind == LibraryContentKind.ForeignFormat) return (LibraryFolderProblem.ForeignFormat, null, null);
        string[] versionsHere = await VersionFilesAsync(source, name), versionsThere = await VersionFilesAsync(target, name);
        if (found is not { IsReadable: true }) return (here is null && versionsHere.Length == 0 ? LibraryFolderProblem.None : LibraryFolderProblem.Damaged, null, null);
        if (used is not { IsReadable: true, Entries: > 0 } || await IsEarlierStateAsync(source, here!, versionsHere, target, versionsThere, name)) return default;
        return (LibraryFolderProblem.None, new(name == SectionsName, new(found.Value.Entries, SavedAt(target, name, there!, versionsThere)),
            new(used.Value.Entries, SavedAt(source, name, here!, versionsHere))), LibraryVersionNames.Hash(there!) + "|" + LibraryVersionNames.Hash(here!));
    }

    private static DateTime? SavedAt(string folder, string name, byte[] content, string[] versions) =>
        Newest(folder, name, versions) is { } newest && newest.Checksum == LibraryVersionNames.Checksum(content) ? newest.SavedUtc : null;

    /// <summary>The version with the highest number; null without versions or when two have that number.</summary>
    private static LibraryVersionNames.Parsed? Newest(string folder, string name, string[] versions)
    {
        var names = new LibraryVersionNames(Path.Combine(folder, name));
        var parsed = versions.Select(v => names.TryParse(v, out var p) ? p : default).OrderByDescending(p => p.Sequence).Take(2).ToArray();
        return parsed.Length == 0 || parsed.Length == 2 && parsed[0].Sequence == parsed[1].Sequence ? null : parsed[0];
    }

    /// <summary>
    /// Whether a library is an earlier state of another one, so that nothing is lost when the other one takes its place. That
    /// is certain only if its latest version is a version of the other library as well, which has gone on since: the number,
    /// the time and the content of a version are given once. A library that never got a version is compared by its content.
    /// </summary>
    private async Task<bool> IsEarlierStateAsync(string folder, byte[] content, string[] versions, string later, string[] laterVersions, string name)
    {
        var names = new LibraryVersionNames(Path.Combine(later, name));
        async Task<bool> HoldsAsync(string version) => await _files.ReadAsync(names.PathOf(version)) is { } stored
            && LibraryFile.SameContent(LibraryVersionPacking.Unpack(version, stored), content);
        string checksum = LibraryVersionNames.Checksum(content);
        if (versions.Length == 0)
        {
            foreach (string version in laterVersions)
                if (names.TryParse(version, out var parsed) && parsed is { IsPending: false } && parsed.Checksum == checksum && await HoldsAsync(version)) return true;
            return false;
        }
        return Newest(folder, name, versions) is { IsPending: false } newest && newest.Checksum == checksum && laterVersions.Contains(newest.Name, StringComparer.Ordinal)
            && Newest(later, name, laterVersions) is { } latest && latest.Sequence > newest.Sequence && await HoldsAsync(newest.Name);
    }

    private async Task<long> SizeToCopyAsync(string source, string target, string name)
    {
        long size = (await _files.ReadAsync(Path.Combine(source, name)))?.Length ?? 0;
        foreach (string version in (await VersionFilesAsync(source, name)).Except(await VersionFilesAsync(target, name), StringComparer.Ordinal))
            size += (await _files.ReadAsync(Path.Combine(VersionsOf(source, name), version)))?.Length ?? 0;
        return size;
    }

    /// <summary>
    /// Makes the previewed folder the one in use: copies what it lacks with all versions, compares every copied file, and only
    /// then changes the note, which is the moment of the change. A failure before it leaves the folder in use as it was and
    /// removes what was copied. The previous folder always stays complete. When the previewed folder is in use by now, with
    /// its identifier, there is nothing left to do and nothing is written.
    /// </summary>
    /// <exception cref="LibraryFolderUnavailableException">The folder is gone since it was examined.</exception>
    /// <exception cref="LibraryFolderChangedException">
    /// The change would do something else than previewed, or to other libraries than the user agreed to; nothing was changed.
    /// </exception>
    public async Task ChangeAsync(LibraryFolderPreview preview, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (preview.Problem != LibraryFolderProblem.None) throw new ArgumentException("The folder cannot be used.", nameof(preview));
        // The writer lock would create it again, for example on the system drive when another one was disconnected.
        if (!await ExistsAsync(preview.Folder)) throw new LibraryFolderUnavailableException(preview.Folder);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            // Only one process changes the folder at a time, also if the one in use cannot be reached and so not be locked.
            await using var note = await _files.LockExclusiveAsync(NotePath, cancellationToken);
            var source = await SourceAsync();
            // Another instance made this change meanwhile; the identifier of its folder was just checked.
            if (source is { FallbackFor: null } && await IsOneFolderAsync(source.Folder, preview.Folder))
            {
                cancellationToken.ThrowIfCancellationRequested();
                _place = source;
                return;
            }
            await CopyAsync(source, preview.Folder, preview, async () =>
            {
                string markPath = Path.Combine(preview.Folder, MarkName);
                string? id = await _files.ReadAsync(markPath) is { } mark ? Field(mark, MarkFormat, "id") : null;
                if (id is null) await _files.WriteAtomicAsync(markPath, Json(MarkFormat, ("id", id = Guid.NewGuid().ToString("N"))), cancellationToken);
                await _files.CreateDirectoryAsync(_shared);
                byte[]? previous = await _files.ReadAsync(NotePath);
                await _files.WriteAtomicAsync(NotePath, Json(NoteFormat, ("folder", preview.Folder), ("id", id)), cancellationToken);
                if (source is { FallbackFor: not null }) await NoteFallbackEndedAsync(preview.Folder, previous);
                _place = new(preview.Folder, id);
            }, cancellationToken);
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// The user's change took the libraries of the data area along or put another one in their place. That is noted like the
    /// one-time copy, so that no later start brings them along again. A change that cannot note it is taken back; if not even
    /// that works, it stands, and the next start notes it.
    /// </summary>
    /// <param name="previous">The note about the folder before the change.</param>
    private async Task NoteFallbackEndedAsync(string target, byte[]? previous)
    {
        try { await _files.WriteAtomicAsync(MovedPath, Json(MovedFormat, ("folder", target))); }
        catch (Exception e) when (LibraryFile.IsIo(e))
        {
            try
            {
                if (previous is null) await _files.DeleteAsync(NotePath);
                else await _files.WriteAtomicAsync(NotePath, previous);
            }
            catch (Exception undo) when (LibraryFile.IsIo(undo)) { return; }
            throw;
        }
    }

    /// <summary>The folder in use if it can be reached; null otherwise, when another one can only be attached.</summary>
    private async Task<Place?> SourceAsync()
    {
        try
        {
            var noted = await ReadNoteAsync();
            // A fallback that still holds is what is in use, whatever is noted. A data area that another process has brought
            // along since, or that another folder was chosen over, is not the source any more.
            var place = _place is { FallbackFor: not null } fallback
                ? await IsInUseAsync(fallback) ? fallback : noted ?? new(_shared, null)
                : noted ?? _place ?? new(_shared, null);
            await EnsureAvailableAsync(place);
            return place;
        }
        catch (LibraryFolderUnavailableException) { return null; }
    }

    /// <param name="approved">What the user agreed to; null for the one-time copy of earlier libraries, which decides by itself.</param>
    private async Task<LibraryFolderStep[]> CopyAsync(Place? source, string target, LibraryFolderPreview? approved, Func<Task> activate,
        CancellationToken token = default, Place? migrationTarget = null)
    {
        var held = new List<IAsyncDisposable>();
        var created = new List<string>();
        var replaced = new List<(string Path, byte[] Content)>();
        try
        {
            // No writer of any process changes either side meanwhile. A writer that waited finds the new note under its lock.
            // A lock is not reentrant: one folder under two names is locked once.
            string[] folders = source is null || await IsOneFolderAsync(source.Folder, target) ? [target] : [source.Folder, target];
            foreach (string folder in folders.Order(StringComparer.Ordinal))
                foreach (string name in Names) held.Add(await _files.LockExclusiveAsync(Path.Combine(folder, name), token));
            if (migrationTarget is not null)
            {
                if ((await ReadNoteAsync() ?? new Place(_shared, null)) != migrationTarget)
                    throw new LibraryFolderUnavailableException(target);
                await EnsureAvailableAsync(migrationTarget);
                // Another instance finished while this one waited for the locks.
                if (await _files.ReadAsync(MovedPath) is not null) return new LibraryFolderStep[Names.Length];
            }
            var steps = new LibraryFolderStep[Names.Length];
            if (approved is not null)
            {
                // Everything before the locks was only a preview: the folder in use and both libraries count as they are now.
                var now = await ExamineAsync(source, target, approved.Kind);
                if (await SourceAsync() != source || !now.HasSameEffect(approved)) throw new LibraryFolderChangedException();
                (steps[0], steps[1]) = (now.Materials, now.Sections);
            }
            else
            {
                for (int i = 0; i < Names.Length; i++) steps[i] = await StepAsync(source, target, Names[i]);
                // Only the user's own change of the folder brings an earlier state up to date.
                steps = Array.ConvertAll(steps, s => s == LibraryFolderStep.Update ? LibraryFolderStep.UseTarget : s);
            }
            for (int i = 0; i < Names.Length; i++)
                if (steps[i] is LibraryFolderStep.Copy or LibraryFolderStep.Update)
                    await CopyLibraryAsync(source!.Folder, target, Names[i], created, steps[i] == LibraryFolderStep.Update ? replaced : null, token);
            token.ThrowIfCancellationRequested();
            await activate();
            created.Clear(); replaced.Clear();
            return steps;
        }
        finally
        {
            // First the library, so that it never refers to versions that are gone.
            foreach (var (path, content) in replaced)
                try { await _files.WriteAtomicAsync(path, content, CancellationToken.None); }
                catch (Exception e) when (LibraryFile.IsIo(e)) { }
            foreach (string path in created)
                try { await _files.DeleteAsync(path); }
                catch (Exception e) when (LibraryFile.IsIo(e)) { }
            foreach (var one in held) await one.DisposeAsync();
        }
    }

    /// <param name="replaced">Receives the earlier state that the current one replaces; null when the target has no other state.</param>
    private async Task CopyLibraryAsync(string source, string target, string name, List<string> created,
        List<(string Path, byte[] Content)>? replaced, CancellationToken token)
    {
        string from = VersionsOf(source, name), to = VersionsOf(target, name);
        foreach (string version in await VersionFilesAsync(source, name))
        {
            await _files.CreateDirectoryAsync(to);
            await CopyFileAsync(Path.Combine(from, version), Path.Combine(to, version), created, token);
        }
        // Write the main file last. An existing file must already match, unless it is the earlier state, whose version is there by now.
        string library = Path.Combine(source, name), destination = Path.Combine(target, name);
        if (replaced is not null && await _files.ReadAsync(destination) is { } earlier)
        {
            byte[] content = await _files.ReadAsync(library) ?? throw new LibraryFolderChangedException();
            token.ThrowIfCancellationRequested();
            replaced.Add((destination, earlier));
            await _files.WriteAtomicAsync(destination, content, token);
        }
        if (await _files.ReadAsync(library) is not null) await CopyFileAsync(library, destination, created, token);
        await _files.SyncDirectoryAsync(target);
    }

    private async Task CopyFileAsync(string from, string to, List<string> created, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        byte[] content = await _files.ReadAsync(from) ?? throw new LibraryFolderChangedException();
        if (await _files.TryWriteNewAtomicAsync(to, content, token)) created.Add(to);
        // Also a file that was there already, from an interrupted copy, must be the same.
        if (!LibraryFile.SameContent(await _files.ReadAsync(to), content)) throw new IOException($"'{to}' does not hold what was copied.");
    }

    private async Task<LibraryFolderStep> StepAsync(Place? source, string target, string name)
    {
        byte[]? there = await _files.ReadAsync(Path.Combine(target, name));
        string[] versionsThere = await VersionFilesAsync(target, name);
        if (source is null) return there is not null || versionsThere.Length > 0 ? LibraryFolderStep.UseTarget : LibraryFolderStep.Nothing;
        byte[]? here = await _files.ReadAsync(Path.Combine(source.Folder, name));
        string[] versionsHere = await VersionFilesAsync(source.Folder, name);
        if (there is not null && !LibraryFile.SameContent(here, there))
            return here is not null && Check(name, here).IsReadable && await IsEarlierStateAsync(target, there, versionsThere, source.Folder, versionsHere, name)
                && await HoldSameAsync(versionsHere.Intersect(versionsThere, StringComparer.Ordinal)) ? LibraryFolderStep.Update : LibraryFolderStep.UseTarget;
        // Equal current files can have independent histories. Only complete a subset, never merge
        // divergent sequences or trust matching version names without checking the stored bytes.
        bool complete = !versionsHere.Except(versionsThere, StringComparer.Ordinal).Any();
        if ((!complete || there is null) && versionsThere.Except(versionsHere, StringComparer.Ordinal).Any())
            return LibraryFolderStep.UseTarget;
        if (!await HoldSameAsync(versionsHere.Intersect(versionsThere, StringComparer.Ordinal))) return LibraryFolderStep.UseTarget;
        if (there is not null && complete) return LibraryFolderStep.Same;
        return here is null && versionsHere.Length == 0 ? LibraryFolderStep.Nothing : LibraryFolderStep.Copy;

        async Task<bool> HoldSameAsync(IEnumerable<string> versions)
        {
            string from = VersionsOf(source.Folder, name), to = VersionsOf(target, name);
            foreach (string version in versions)
            {
                var original = await _files.ReadAsync(Path.Combine(from, version));
                if (original is null || !LibraryFile.SameContent(original, await _files.ReadAsync(Path.Combine(to, version)))) return false;
            }
            return true;
        }
    }

    private async Task<bool> HasLibraryAsync(string folder, string name) =>
        await _files.ReadAsync(Path.Combine(folder, name)) is not null || (await VersionFilesAsync(folder, name)).Length > 0;

    private static string VersionsOf(string folder, string name) => new LibraryVersionNames(Path.Combine(folder, name)).Directory;

    private async Task<string[]> VersionFilesAsync(string folder, string name)
    {
        var names = new LibraryVersionNames(Path.Combine(folder, name));
        return (await _files.ListFilesAsync(names.Directory) ?? []).Where(n => names.TryParse(n, out _)).Order(StringComparer.Ordinal).ToArray();
    }

    // ---- what a folder must be able to do ---------------------------------------------------------------------------

    private async Task<bool> ExistsAsync(string folder) =>
        await _files.ListFilesAsync(folder) is not null || SameFolder(folder, _shared) || Directory.Exists(folder);

    /// <summary>
    /// Tries what saving relies on: writing, atomic replacement, renaming without overwriting, listing, and holds that exclude
    /// each other. Some network and synchronized folders accept files but lack one of them.
    /// </summary>
    private async Task<LibraryFolderProblem> FindProblemAsync(string folder)
    {
        string first = Path.Combine(folder, $".spandraft-probe-{Guid.NewGuid():N}"), second = first + "-2", hold = first + "-hold";
        var problem = LibraryFolderProblem.NotWritable;
        try
        {
            if (!await ExistsAsync(folder)) return LibraryFolderProblem.Missing;
            await _files.WriteAtomicAsync(first, [1]);
            problem = LibraryFolderProblem.Unsuitable;
            await _files.WriteAtomicAsync(first, [1, 2]);
            if (!LibraryFile.SameContent(await _files.ReadAsync(first), [1, 2])) return problem;
            if (await _files.TryWriteNewAtomicAsync(first, [3])) return problem;
            if (!await _files.TryMoveNewAsync(first, second) || await _files.ReadAsync(first) is not null) return problem;
            if (!(await _files.ListFilesAsync(folder) ?? []).Contains(Path.GetFileName(second))) return problem;
            await using (var alone = await _files.TryHoldAsync(hold, exclusive: true))
            {
                if (alone is null) return problem;
                await using var other = await _files.TryHoldAsync(hold, exclusive: false);
                if (other is not null) return problem;
            }
            await using var again = await _files.TryHoldAsync(hold, exclusive: true);
            return again is null ? problem : LibraryFolderProblem.None;
        }
        catch (Exception e) when (LibraryFile.IsIo(e))
        {
            // Not even a few bytes fit: that is no question of permissions.
            return await _files.AvailableSpaceAsync(folder) < 64 * 1024 ? LibraryFolderProblem.NoSpace : problem;
        }
        finally
        {
            foreach (string path in new[] { first, second, hold })
                try { await _files.DeleteAsync(path); }
                catch (Exception e) when (LibraryFile.IsIo(e)) { }
        }
    }

    private static bool IsInside(string path, string folder) => (path + Path.DirectorySeparatorChar).StartsWith(
        Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    internal static LibraryFolderKind KindOf(string folder)
    {
        foreach (string variable in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
            if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } root && Path.IsPathFullyQualified(root) && IsInside(folder, Path.GetFullPath(root)))
                return LibraryFolderKind.CloudSynced;
        // The places of iCloud Drive and of the file providers of macOS.
        if (folder.Contains("/Library/CloudStorage/", StringComparison.Ordinal) || folder.Contains("/Library/Mobile Documents/", StringComparison.Ordinal))
            return LibraryFolderKind.CloudSynced;
        if (folder.StartsWith(@"\\", StringComparison.Ordinal)) return LibraryFolderKind.Network;
        try
        {
            var drive = DriveInfo.GetDrives().Where(d => IsInside(folder, d.Name) || SameFolder(folder, d.Name)).MaxBy(d => d.Name.Length);
            return drive?.DriveType == DriveType.Network ? LibraryFolderKind.Network : LibraryFolderKind.Local;
        }
        catch (Exception e) when (LibraryFile.IsIo(e)) { return LibraryFolderKind.Local; }
    }
}
