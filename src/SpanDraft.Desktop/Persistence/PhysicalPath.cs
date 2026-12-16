using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SpanDraft.Desktop.Persistence;

/// <summary>
/// The one physical spelling of an existing file system entry: every symbolic link and junction on the way to it is
/// resolved, including linked parent directories. A path that cannot be resolved throws; it is never returned as typed.
/// </summary>
internal static class PhysicalPath
{
    public static string Of(string path) =>
        OperatingSystem.IsWindows() ? OfWindows(path)
        : OperatingSystem.IsMacOS() ? OfMacOS(path)
        : OfLinks(path, 0);

    /// <summary>Like <see cref="Of"/> for a directory that may not exist yet: the missing tail is appended to the
    /// physical path of its deepest existing ancestor. A dangling link or a file in the way throws.</summary>
    public static string OfPossiblyMissingDirectory(string path)
    {
        var missing = new Stack<string>();
        string current = Path.TrimEndingDirectorySeparator(path);
        while (true)
        {
            try
            {
                _ = File.GetAttributes(current); // Describes a link itself, so a dangling one does not count as missing.
                break;
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                missing.Push(Path.GetFileName(current));
                current = Path.GetDirectoryName(current) ?? throw new IOException($"No existing ancestor of '{path}'.");
            }
        }
        if (!Directory.Exists(current)) throw new IOException($"'{current}' does not lead to a directory.");
        string physical = Of(current);
        while (missing.Count > 0) physical = Path.Combine(physical, missing.Pop());
        return physical;
    }

    // Portable fallback: follows each component's link target.
    private static string OfLinks(string path, int depth)
    {
        if (depth > 40) throw new IOException($"Too many links in '{path}'.");
        string resolved = Path.GetPathRoot(path)!;
        foreach (string part in path[resolved.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            string next = Path.Combine(resolved, part);
            _ = File.GetAttributes(next);
            var target = new FileInfo(next).ResolveLinkTarget(returnFinalTarget: true);
            resolved = target is null ? next : OfLinks(target.FullName, depth + 1);
        }
        return resolved;
    }

    // getattrlist(ATTR_CMN_FULLPATH) resolves symbolic links, the stored letter case and the /System/Volumes/Data
    // firmlinks; realpath keeps the latter. It is not variadic, unlike fcntl(F_GETPATH), so it is safe on arm64.
    private static string OfMacOS(string path)
    {
        var request = new AttributeList { BitmapCount = 5, CommonAttributes = 0x08000000 };
        var buffer = new byte[8192];
        if (getattrlist(path, ref request, buffer, buffer.Length, 0) != 0)
            throw new IOException($"'{path}' cannot be resolved: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
        int start = 4 + BitConverter.ToInt32(buffer, 4);
        int length = BitConverter.ToInt32(buffer, 8);
        if (length <= 1 || start + length > buffer.Length) throw new IOException($"'{path}' cannot be resolved.");
        return System.Text.Encoding.UTF8.GetString(buffer, start, length - 1);
    }

    private static string OfWindows(string path)
    {
        const uint ShareAll = 7, OpenExisting = 3, BackupSemantics = 0x02000000;
        using var handle = CreateFileW(path, 0, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid)
            throw new IOException($"'{path}' cannot be opened: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
        var buffer = new char[32768];
        uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        if (length == 0 || length >= buffer.Length)
            throw new IOException($"'{path}' cannot be resolved: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
        string final = new(buffer, 0, (int)length);
        // Only a local drive can be compared safely; a network spelling may name the regular data area again.
        if (final.Length < 7 || !final.StartsWith(@"\\?\", StringComparison.Ordinal) || final[5] != ':')
            throw new IOException($"'{path}' is not on a local drive ('{final}').");
        return final[4..];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AttributeList
    {
        public ushort BitmapCount;
        public ushort Reserved;
        public uint CommonAttributes, VolumeAttributes, DirectoryAttributes, FileAttributes, ForkAttributes;
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int getattrlist([MarshalAs(UnmanagedType.LPUTF8Str)] string path, ref AttributeList request,
        byte[] buffer, nint size, uint options);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition,
        uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, [Out] char[] buffer, uint size, uint flags);
}
