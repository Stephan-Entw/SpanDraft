using System.Runtime.InteropServices;
using System.Text;

namespace SpanDraft.Desktop.Persistence;

/// <summary>
/// The one local SpanDraft data area of this process and the only place that decides where it is. Instance metadata,
/// election lock, settings, recovery, libraries and recents all live in it. A packaged (MSIX) process uses its
/// package-private area explicitly and never the real <c>%LOCALAPPDATA%\SpanDraft</c>, independent of the Windows AppData
/// virtualization, so Store and installer editions never share data or a Primary (docs/DESKTOP.md#local-data-area).
/// </summary>
internal static class LocalDataArea
{
    private const string FolderName = "SpanDraft";
    private static readonly Lazy<string> s_directory = new(() => Resolve(NativeDataAreaEnvironment.Instance));

    public static string Directory => s_directory.Value;

    /// <summary>Names the isolated data directory of a native UI check; honored only by an explicitly built development instance.</summary>
    public const string OverrideVariable = "SPANDRAFT_DATA_DIR";

    internal static string Resolve(IDataAreaEnvironment environment)
    {
        string local = Path.GetFullPath(environment.LocalApplicationData);
        if (environment.DataDirectoryOverride is { } requested) return ResolveOverride(environment, requested, local);
        if (!environment.IsWindows) return Path.Combine(local, FolderName);
        var (result, family) = environment.GetCurrentPackageFamilyName();
        if (result == NativeDataAreaEnvironment.NoPackage) return Path.Combine(local, FolderName);
        if (result != 0 || string.IsNullOrEmpty(family) || !family.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
            throw new DataAreaUnavailableException($"The package identity could not be determined (result {result}).");
        string expected = Path.Combine(local, "Packages", family, "LocalCache", "Local");
        if (!string.Equals(Path.GetFullPath(expected), expected, StringComparison.OrdinalIgnoreCase))
            throw new DataAreaUnavailableException($"The package-private data area '{expected}' is not a normalized absolute path.");
        // Windows names the redirection target of the packaged LocalAppData itself; it must be exactly the package-private
        // area, where the data of existing Store installations already are. Anything else stops the start.
        var (redirection, target) = environment.GetLocalApplicationDataRedirectionTarget();
        if (redirection != 0 || string.IsNullOrEmpty(target) || !Path.IsPathFullyQualified(target)
            || !string.Equals(Path.GetFullPath(target), target, StringComparison.Ordinal)
            || !string.Equals(target, expected, StringComparison.OrdinalIgnoreCase))
            throw new DataAreaUnavailableException(
                $"Windows reports '{target}' (result 0x{redirection:X8}) instead of the package-private data area '{expected}'.");
        return Path.Combine(target, FolderName);
    }

    /// <summary>The physical path of an isolated data directory that shares nothing with the regular data areas.</summary>
    private static string ResolveOverride(IDataAreaEnvironment environment, string requested, string local)
    {
        if (!environment.DataDirectoryOverrideAllowed)
            throw new DataAreaUnavailableException(
                $"{OverrideVariable} is set, but this build does not allow a data directory override (only ui-launch --data-dir builds do).");
        // A packaged process keeps to its package-private area, whatever the build allows.
        if (environment.IsWindows && environment.GetCurrentPackageFamilyName().Result != NativeDataAreaEnvironment.NoPackage)
            throw new DataAreaUnavailableException($"{OverrideVariable} is not allowed in a process with a package identity.");
        try
        {
            if (!Path.IsPathFullyQualified(requested)
                || !string.Equals(Path.GetFullPath(requested), requested.TrimEnd(Path.DirectorySeparatorChar), StringComparison.Ordinal))
                throw new DataAreaUnavailableException($"{OverrideVariable} '{requested}' is not a normalized absolute path.");
            if (!System.IO.Directory.Exists(requested))
                throw new DataAreaUnavailableException($"{OverrideVariable} '{requested}' is not an existing directory.");
            string physical = PhysicalPath.Of(Path.GetFullPath(requested));
            foreach (string regular in RegularAreas(environment, local))
                if (Contains(regular, physical) || Contains(physical, regular))
                    throw new DataAreaUnavailableException($"{OverrideVariable} '{requested}' overlaps the regular data area '{regular}'.");
            // A prepared test directory has no links: one could lead writes back to the user's files.
            if (Links(physical).FirstOrDefault() is { } link)
                throw new DataAreaUnavailableException($"{OverrideVariable} '{requested}' contains the link '{link}'.");
            return physical;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or System.Security.SecurityException)
        {
            throw new DataAreaUnavailableException($"{OverrideVariable} '{requested}' cannot be resolved safely: {error.Message}");
        }
    }

    /// <summary>Every place that holds regular user data: the area as named, where it physically is, what links inside it
    /// lead to and, on Windows, the package-private areas of installed editions.</summary>
    private static IEnumerable<string> RegularAreas(IDataAreaEnvironment environment, string local)
    {
        string physicalLocal = PhysicalPath.OfPossiblyMissingDirectory(local);
        yield return Path.Combine(physicalLocal, FolderName);
        if (environment.IsWindows) yield return PhysicalPath.OfPossiblyMissingDirectory(Path.Combine(local, "Packages"));
        string area = PhysicalPath.OfPossiblyMissingDirectory(Path.Combine(local, FolderName));
        yield return area;
        if (!System.IO.Directory.Exists(area)) yield break;
        foreach (string link in Links(area)) yield return PhysicalPath.Of(link);
    }

    /// <summary>The links below a directory, without following them.</summary>
    private static IEnumerable<string> Links(string directory)
    {
        var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false };
        var pending = new Stack<DirectoryInfo>([new DirectoryInfo(directory)]);
        while (pending.Count > 0)
            foreach (var entry in pending.Pop().EnumerateFileSystemInfos("*", options))
                if (entry.LinkTarget is not null) yield return entry.FullName;
                else if (entry is DirectoryInfo child) pending.Push(child);
    }

    private static bool Contains(string directory, string path)
    {
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return (Path.TrimEndingDirectorySeparator(path) + Path.DirectorySeparatorChar)
            .StartsWith(Path.TrimEndingDirectorySeparator(directory) + Path.DirectorySeparatorChar, comparison);
    }
}

/// <summary>The local data area cannot be determined safely; SpanDraft does not fall back to a shared area.</summary>
internal sealed class DataAreaUnavailableException(string message) : Exception(message);

internal interface IDataAreaEnvironment
{
    bool IsWindows { get; }
    string LocalApplicationData { get; }
    /// <summary>The requested isolated data directory (<c>SPANDRAFT_DATA_DIR</c>), or null when the variable is not set.
    /// A set but empty variable is a request, and an invalid one.</summary>
    string? DataDirectoryOverride => null;
    /// <summary>True only in a development instance built for native UI checks.</summary>
    bool DataDirectoryOverrideAllowed => false;
    /// <summary>The Win32 result of <c>GetCurrentPackageFamilyName</c> and, on success, the package family name.</summary>
    (int Result, string? FamilyName) GetCurrentPackageFamilyName();
    /// <summary>The HRESULT of <c>SHGetKnownFolderPath(FOLDERID_LocalAppData, KF_FLAG_RETURN_FILTER_REDIRECTION_TARGET)</c>
    /// and, on success, the path.</summary>
    (int Result, string? Path) GetLocalApplicationDataRedirectionTarget();
}

internal sealed class NativeDataAreaEnvironment : IDataAreaEnvironment
{
    /// <summary><c>APPMODEL_ERROR_NO_PACKAGE</c>: the process has no package identity.</summary>
    public const int NoPackage = 15700;
    private const int InsufficientBuffer = 122;
    private const uint ReturnFilterRedirectionTarget = 0x00040000;
    private static readonly Guid s_localAppData = new("F1B32785-6FBA-4FCF-9D55-7B8E7F157091");

    private readonly Func<string, string?> _variable;

    public static NativeDataAreaEnvironment Instance { get; } = new(Environment.GetEnvironmentVariable);

    internal NativeDataAreaEnvironment(Func<string, string?> variable) => _variable = variable;

    public bool IsWindows => OperatingSystem.IsWindows();
    public string LocalApplicationData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public string? DataDirectoryOverride => _variable(LocalDataArea.OverrideVariable);
    public bool DataDirectoryOverrideAllowed { get; } = typeof(NativeDataAreaEnvironment).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .Cast<System.Reflection.AssemblyMetadataAttribute>().Any(a => a.Key == "SpanDraft.DataDirOverride" && a.Value == "true");

    public (int Result, string? FamilyName) GetCurrentPackageFamilyName()
    {
        uint length = 0;
        int result = GetCurrentPackageFamilyName(ref length, null);
        if (result != InsufficientBuffer) return (result, null);
        var name = new StringBuilder((int)length);
        result = GetCurrentPackageFamilyName(ref length, name);
        return result == 0 ? (0, name.ToString()) : (result, null);
    }

    public (int Result, string? Path) GetLocalApplicationDataRedirectionTarget()
    {
        Guid folder = s_localAppData;
        int result = SHGetKnownFolderPath(ref folder, ReturnFilterRedirectionTarget, IntPtr.Zero, out IntPtr path);
        try { return result == 0 ? (0, Marshal.PtrToStringUni(path)) : (result, null); }
        finally { Marshal.FreeCoTaskMem(path); }
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(ref Guid folder, uint flags, IntPtr token, out IntPtr path);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFamilyName(ref uint packageFamilyNameLength, StringBuilder? packageFamilyName);
}
