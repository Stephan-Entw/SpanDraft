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
    /// <summary>It cannot be written, or it lacks what safe saving needs: exclusive locks and atomic replacement.</summary>
    Unsuitable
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
    UseTarget
}

/// <summary>What a change to <see cref="Folder"/> would do; nothing was written yet.</summary>
public sealed record LibraryFolderPreview(string Folder, LibraryFolderProblem Problem, LibraryFolderKind Kind,
    LibraryFolderStep Materials, LibraryFolderStep Sections)
{
    /// <summary>Neither the target nor the folder in use has a library: the change would start with empty ones.</summary>
    public bool IsEmpty => Materials == LibraryFolderStep.Nothing && Sections == LibraryFolderStep.Nothing;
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
    private sealed record Place(string Folder, string? Id);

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
        internal async Task<bool> IsInUseAsync()
        {
            try { return SameFolder((await _owner.ReadNoteAsync() ?? new(_owner._shared, null)).Folder, _place.Folder) || _place.Folder == _owner._local && !_owner._migrated; }
            catch (LibraryFolderUnavailableException) { return false; }
        }

        /// <summary>
        /// Both: the folder is still the noted one and still carries its identifier. Whatever changes or removes files asks
        /// this right before, under the writer lock.
        /// </summary>
        internal async Task<bool> IsValidAsync()
        {
            try { await EnsureAvailableAsync(); }
            catch (LibraryFolderUnavailableException) { return false; }
            return await IsInUseAsync();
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
            _place = await ReadNoteAsync() ?? new(_shared, null);
            if (SameFolder(_shared, _local) || SameFolder(_place.Folder, _local) || _migrated) return _place;
            await EnsureAvailableAsync(_place);
            // An edition that has libraries of its own brings them along once. Until that succeeded it goes on with its own.
            if (await MigrateAsync(_place)) _migrated = true;
            else _place = new(_local, null);
            return _place;
        }
        finally { _gate.Release(); }
    }

    private async Task<bool> MigrateAsync(Place target)
    {
        string moved = Path.Combine(_local, MovedName);
        try
        {
            if (await _files.ReadAsync(moved) is not null) return true;
            var source = new Place(_local, null);
            var own = new bool[Names.Length];
            for (int i = 0; i < Names.Length; i++) own[i] = await HasLibraryAsync(_local, Names[i]);
            if (!own.Contains(true)) return true;
            if (target.Id is null) await _files.CreateDirectoryAsync(target.Folder);
            var steps = await CopyAsync(source, target.Folder, expected: null, activate: null, migrationTarget: target);
            if (steps.Zip(own).Any(s => s is (LibraryFolderStep.UseTarget, true))) LeftBehind = _local;
            await _files.WriteAtomicAsync(moved, Json(MovedFormat, ("folder", target.Folder)));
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

    // ---- change of the folder ---------------------------------------------------------------------------------------

    /// <summary>Examines a folder the user chose and tells what a change would do. Writes only short-lived probe files there.</summary>
    public async Task<LibraryFolderPreview> InspectAsync(string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var kind = _kind(folder);
        LibraryFolderPreview Refuse(LibraryFolderProblem problem) => new(folder, problem, kind, LibraryFolderStep.Nothing, LibraryFolderStep.Nothing);
        var source = await SourceAsync();
        if (source is not null && (SameFolder(folder, source.Folder) || IsInside(folder, Path.Combine(source.Folder, "Backups")))) return Refuse(LibraryFolderProblem.InUse);
        if (!await IsSuitableAsync(folder)) return Refuse(LibraryFolderProblem.Unsuitable);
        try { return new(folder, LibraryFolderProblem.None, kind, await StepAsync(source, folder, MaterialsName), await StepAsync(source, folder, SectionsName)); }
        catch (Exception e) when (LibraryFile.IsIo(e)) { return Refuse(LibraryFolderProblem.Unsuitable); }
    }

    /// <summary>
    /// Makes the previewed folder the one in use: copies what it lacks with all versions, compares every copied file, and only
    /// then changes the note, which is the moment of the change. A failure before it leaves the folder in use as it was and
    /// removes what was copied. The previous folder always stays complete.
    /// </summary>
    public async Task ChangeAsync(LibraryFolderPreview preview, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (preview.Problem != LibraryFolderProblem.None) throw new ArgumentException("The folder cannot be used.", nameof(preview));
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await CopyAsync(await SourceAsync(), preview.Folder, [preview.Materials, preview.Sections], async () =>
            {
                string markPath = Path.Combine(preview.Folder, MarkName);
                string? id = await _files.ReadAsync(markPath) is { } mark ? Field(mark, MarkFormat, "id") : null;
                if (id is null) await _files.WriteAtomicAsync(markPath, Json(MarkFormat, ("id", id = Guid.NewGuid().ToString("N"))), cancellationToken);
                await _files.CreateDirectoryAsync(_shared);
                await _files.WriteAtomicAsync(NotePath, Json(NoteFormat, ("folder", preview.Folder), ("id", id)), cancellationToken);
                _place = new(preview.Folder, id);
            }, cancellationToken);
        }
        finally { _gate.Release(); }
    }

    /// <summary>The folder in use if it can be reached; null otherwise, when another one can only be attached.</summary>
    private async Task<Place?> SourceAsync()
    {
        try
        {
            var place = await ReadNoteAsync() ?? _place ?? new(_shared, null);
            await EnsureAvailableAsync(place);
            return place;
        }
        catch (LibraryFolderUnavailableException) { return null; }
    }

    private async Task<LibraryFolderStep[]> CopyAsync(Place? source, string target, LibraryFolderStep[]? expected, Func<Task>? activate,
        CancellationToken token = default, Place? migrationTarget = null)
    {
        var held = new List<IAsyncDisposable>();
        var created = new List<string>();
        try
        {
            // No writer of any process changes either side meanwhile. A writer that waited finds the new note under its lock.
            foreach (string folder in (source is null ? [target] : new[] { source.Folder, target }).Order(StringComparer.Ordinal))
                foreach (string name in Names) held.Add(await _files.LockExclusiveAsync(Path.Combine(folder, name), token));
            if (migrationTarget is not null)
            {
                if ((await ReadNoteAsync() ?? new Place(_shared, null)) != migrationTarget)
                    throw new LibraryFolderUnavailableException(target);
                await EnsureAvailableAsync(migrationTarget);
            }
            var steps = new LibraryFolderStep[Names.Length];
            for (int i = 0; i < Names.Length; i++) steps[i] = await StepAsync(source, target, Names[i]);
            if (expected is not null && !steps.SequenceEqual(expected)) throw new LibraryFolderChangedException();
            for (int i = 0; i < Names.Length; i++)
                if (steps[i] == LibraryFolderStep.Copy) await CopyLibraryAsync(source!.Folder, target, Names[i], created, token);
            token.ThrowIfCancellationRequested();
            if (activate is not null) await activate();
            created.Clear();
            return steps;
        }
        finally
        {
            foreach (string path in created)
                try { await _files.DeleteAsync(path); }
                catch (Exception e) when (LibraryFile.IsIo(e)) { }
            foreach (var one in held) await one.DisposeAsync();
        }
    }

    private async Task CopyLibraryAsync(string source, string target, string name, List<string> created, CancellationToken token)
    {
        string from = VersionsOf(source, name), to = VersionsOf(target, name);
        foreach (string version in await VersionFilesAsync(source, name))
        {
            await _files.CreateDirectoryAsync(to);
            await CopyFileAsync(Path.Combine(from, version), Path.Combine(to, version), created, token);
        }
        // Write the main file last. An existing file must already match.
        string library = Path.Combine(source, name);
        if (await _files.ReadAsync(library) is not null) await CopyFileAsync(library, Path.Combine(target, name), created, token);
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
        if (there is not null && !LibraryFile.SameContent(here, there)) return LibraryFolderStep.UseTarget;
        // Equal current files can have independent histories. Only complete a subset, never merge
        // divergent sequences or trust matching version names without checking the stored bytes.
        bool complete = !versionsHere.Except(versionsThere, StringComparer.Ordinal).Any();
        if ((!complete || there is null) && versionsThere.Except(versionsHere, StringComparer.Ordinal).Any())
            return LibraryFolderStep.UseTarget;
        string from = VersionsOf(source.Folder, name), to = VersionsOf(target, name);
        foreach (string version in versionsHere.Intersect(versionsThere, StringComparer.Ordinal))
        {
            var original = await _files.ReadAsync(Path.Combine(from, version));
            if (original is null || !LibraryFile.SameContent(original, await _files.ReadAsync(Path.Combine(to, version))))
                return LibraryFolderStep.UseTarget;
        }
        if (there is not null && complete) return LibraryFolderStep.Same;
        return here is null && versionsHere.Length == 0 ? LibraryFolderStep.Nothing : LibraryFolderStep.Copy;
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

    /// <summary>
    /// Tries what saving relies on: writing, atomic replacement, renaming without overwriting, listing, and holds that exclude
    /// each other. Some network and synchronized folders accept files but lack one of them.
    /// </summary>
    private async Task<bool> IsSuitableAsync(string folder)
    {
        string first = Path.Combine(folder, $".spandraft-probe-{Guid.NewGuid():N}"), second = first + "-2", hold = first + "-hold";
        try
        {
            if (await _files.ListFilesAsync(folder) is null && !SameFolder(folder, _shared) && !Directory.Exists(folder)) return false;
            await _files.WriteAtomicAsync(first, [1]);
            await _files.WriteAtomicAsync(first, [1, 2]);
            if (!LibraryFile.SameContent(await _files.ReadAsync(first), [1, 2])) return false;
            if (await _files.TryWriteNewAtomicAsync(first, [3])) return false;
            if (!await _files.TryMoveNewAsync(first, second) || await _files.ReadAsync(first) is not null) return false;
            if (!(await _files.ListFilesAsync(folder) ?? []).Contains(Path.GetFileName(second))) return false;
            await using (var alone = await _files.TryHoldAsync(hold, exclusive: true))
            {
                if (alone is null) return false;
                await using var other = await _files.TryHoldAsync(hold, exclusive: false);
                if (other is not null) return false;
            }
            await using var again = await _files.TryHoldAsync(hold, exclusive: true);
            return again is not null;
        }
        catch (Exception e) when (LibraryFile.IsIo(e)) { return false; }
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
