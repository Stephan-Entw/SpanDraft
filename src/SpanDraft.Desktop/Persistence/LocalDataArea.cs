using System.Runtime.InteropServices;
using System.Text;

namespace SpanDraft.Desktop.Persistence;

/// <summary>
/// The one local SpanDraft data area of this process and the only place that decides where it is. Instance metadata,
/// election lock, settings, recovery, libraries and recents all live in it. A packaged (MSIX) process uses its
/// package-private area explicitly and never the real <c>%LOCALAPPDATA%\SpanDraft</c>, independent of the Windows AppData
/// virtualization, so Store and installer editions never share data or a Primary (docs/MultiWorkspace_Architecture.md §66).
/// </summary>
internal static class LocalDataArea
{
    private const string FolderName = "SpanDraft";
    private static readonly Lazy<string> s_directory = new(() => Resolve(NativeDataAreaEnvironment.Instance));

    public static string Directory => s_directory.Value;

    internal static string Resolve(IDataAreaEnvironment environment)
    {
        string local = Path.GetFullPath(environment.LocalApplicationData);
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
}

/// <summary>The local data area cannot be determined safely; SpanDraft does not fall back to a shared area.</summary>
internal sealed class DataAreaUnavailableException(string message) : Exception(message);

internal interface IDataAreaEnvironment
{
    bool IsWindows { get; }
    string LocalApplicationData { get; }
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

    public static NativeDataAreaEnvironment Instance { get; } = new();

    public bool IsWindows => OperatingSystem.IsWindows();
    public string LocalApplicationData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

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
