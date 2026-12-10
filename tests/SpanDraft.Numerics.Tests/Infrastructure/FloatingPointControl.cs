using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static System.BitConverter;

namespace SpanDraft.Tests;

/// <summary>Floating-point modes of the managed E8 tests (docs/TESTING.md#managed-floating-point-modes).</summary>
public enum FloatingPointMode { Gradual, Daz, Ftz, DazFtz, FlushToZero }

/// <summary>
/// Reads and writes the floating-point control register of the calling thread through the native test helper: MXCSR on
/// x86-64, FPCR on AArch64. Shared test infrastructure (DEV-96 E8, docs/TESTING.md).
/// </summary>
internal static unsafe class FloatingPointControl
{
    private const ulong MxcsrDaz = 1UL << 6, MxcsrFtz = 1UL << 15, FpcrFz = 1UL << 24;
    // MXCSR bits 0-5 are sticky status flags; bits 6-15 are control (DAZ, masks, rounding, FTZ). FPCR is control only.
    private const ulong MxcsrControl = 0xFFC0, FpcrControl = 0xFFFF_FFFF;

    private static readonly Lazy<(nint Get, nint Set)?> Helper = new(Load);

    internal static string HelperName => OperatingSystem.IsWindows() ? "spandraft_fpmode.dll" : "libspandraft_fpmode.dylib";

    internal static bool IsX64 => RuntimeInformation.ProcessArchitecture == Architecture.X64;
    internal static bool IsArm64 => RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    /// <summary>The platforms on which E8 must run: Windows x86-64 and macOS AArch64, as in CI.</summary>
    internal static bool IsRequiredPlatform => OperatingSystem.IsWindows() && IsX64 || OperatingSystem.IsMacOS() && IsArm64;

    internal static bool IsAvailable => Helper.Value is not null;

    internal static string Environment =>
        $"{RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, {RuntimeInformation.FrameworkDescription}";

    internal static IReadOnlyList<FloatingPointMode> Modes => IsX64
        ? [FloatingPointMode.Gradual, FloatingPointMode.Daz, FloatingPointMode.Ftz, FloatingPointMode.DazFtz]
        : IsArm64 ? [FloatingPointMode.Gradual, FloatingPointMode.FlushToZero] : [FloatingPointMode.Gradual];

    internal static ulong ControlMask => IsX64 ? MxcsrControl : FpcrControl;

    internal static ulong ModeMask => IsX64 ? MxcsrDaz | MxcsrFtz : FpcrFz;

    internal static ulong ModeBits(FloatingPointMode mode) => mode switch
    {
        FloatingPointMode.Gradual => 0,
        FloatingPointMode.Daz when IsX64 => MxcsrDaz,
        FloatingPointMode.Ftz when IsX64 => MxcsrFtz,
        FloatingPointMode.DazFtz when IsX64 => MxcsrDaz | MxcsrFtz,
        FloatingPointMode.FlushToZero when IsArm64 => FpcrFz,
        _ => throw new PlatformNotSupportedException($"{mode} is not a mode of {RuntimeInformation.ProcessArchitecture}.")
    };

    /// <summary>Whether a mode reads subnormal operands as zero (x86 DAZ, AArch64 FZ) and flushes subnormal results.</summary>
    internal static (bool InputsFlushed, bool ResultsFlushed) Effect(FloatingPointMode mode) => mode switch
    {
        FloatingPointMode.Daz => (true, false),
        FloatingPointMode.Ftz => (false, true),
        FloatingPointMode.DazFtz or FloatingPointMode.FlushToZero => (true, true),
        _ => (false, false)
    };

    internal static ulong Read() => Helper.Value is { } helper ? ((delegate* unmanaged<ulong>)helper.Get)()
        : throw new InvalidOperationException($"The floating-point mode helper {HelperName} is not available.");

    internal static void Write(ulong value)
    {
        if (Helper.Value is not { } helper)
            throw new InvalidOperationException($"The floating-point mode helper {HelperName} is not available.");
        ((delegate* unmanaged<ulong, void>)helper.Set)(value);
    }

    private static (nint Get, nint Set)? Load()
    {
        if (!(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()) || !(IsX64 || IsArm64))
            return null;
        string path = Path.Combine(AppContext.BaseDirectory, HelperName);
        if (!File.Exists(path) || !NativeLibrary.TryLoad(path, out nint library))
            return null;
        var architecture = (delegate* unmanaged<int>)NativeLibrary.GetExport(library, "spandraft_fp_architecture");
        if (architecture() != (IsX64 ? 1 : 2))
            return null;
        return (NativeLibrary.GetExport(library, "spandraft_fp_get"), NativeLibrary.GetExport(library, "spandraft_fp_set"));
    }
}

/// <summary>
/// Run-time probes of the effective mode. Operands come from mutable static fields read with Volatile.Read in
/// non-inlined, non-optimized methods, so the JIT cannot fold the operations; the results are compared as bits.
/// DAZ: Epsilon * 2^52 is lambda in gradual mode and 0 when the subnormal operand is read as zero (a normal result).
/// FTZ: lambda * 0.5 is the subnormal 2^-1023 in gradual mode and 0 when subnormal results are flushed (normal operand).
/// </summary>
internal static class FloatingPointProbe
{
    private static double epsilon = UInt64BitsToDouble(1), scale = 4503599627370496.0, lambda = UInt64BitsToDouble(1UL << 52), half = 0.5;

    internal const ulong LambdaBits = 1UL << 52, HalfLambdaBits = 1UL << 51;

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    internal static ulong InputProbe() => DoubleToUInt64Bits(Volatile.Read(ref epsilon) * Volatile.Read(ref scale));

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    internal static ulong ResultProbe() => DoubleToUInt64Bits(Volatile.Read(ref lambda) * Volatile.Read(ref half));

    /// <summary>A native floating comparison of a stored value with zero, as a float-equality mutant would make it.</summary>
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    internal static bool NativeEqualsZero(double value) => value == 0.0;

    /// <summary>A native subtraction, as a mutant without gradual arithmetic would compute it.</summary>
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    internal static ulong NativeDifference(double left, double right) => DoubleToUInt64Bits(left - right);

    /// <summary>A native product, as a mutant applying a sign by multiplication would compute it (B4-F2).</summary>
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    internal static ulong NativeProduct(double left, double right) => DoubleToUInt64Bits(left * right);
}

/// <summary>
/// Sets a floating-point mode on the calling thread, verifies the control bits by reading the register back and by both
/// probes, and restores the complete original register (status included) on dispose. Use synchronously on one thread.
/// </summary>
internal sealed class FloatingPointModeScope : IDisposable
{
    private readonly ulong original, target;
    private bool disposed;

    internal FloatingPointModeScope(FloatingPointMode mode)
    {
        Mode = mode;
        original = FloatingPointControl.Read();
        target = (original & ~FloatingPointControl.ModeMask) | FloatingPointControl.ModeBits(mode);
        FloatingPointControl.Write(target);
        try
        {
            VerifyActive("after setting");
        }
        catch
        {
            FloatingPointControl.Write(original);
            throw;
        }
    }

    internal FloatingPointMode Mode { get; }
    internal ulong Original => original;
    internal ulong Target => target;
    internal List<string> Log { get; } = [];

    /// <summary>Checks the control bits (not the sticky status bits) and the effective mode by both probes.</summary>
    internal void VerifyActive(string when)
    {
        ulong actual = FloatingPointControl.Read();
        ulong mask = FloatingPointControl.ControlMask;
        ulong input = FloatingPointProbe.InputProbe(), result = FloatingPointProbe.ResultProbe();
        Log.Add($"{when}: register 0x{actual:X}, target 0x{target:X}, probes 0x{input:X}/0x{result:X}");
        if ((actual & mask) != (target & mask))
            throw new InvalidOperationException($"Control bits 0x{actual & mask:X} differ from 0x{target & mask:X} {when}.");
        var (inputsFlushed, resultsFlushed) = FloatingPointControl.Effect(Mode);
        if (input != (inputsFlushed ? 0 : FloatingPointProbe.LambdaBits) ||
            result != (resultsFlushed ? 0 : FloatingPointProbe.HalfLambdaBits))
            throw new InvalidOperationException($"The effective mode differs from {Mode} {when}: probes 0x{input:X}, 0x{result:X}.");
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        FloatingPointControl.Write(original);
        ulong restored = FloatingPointControl.Read();
        if (restored != original)
            throw new InvalidOperationException($"The register was restored to 0x{restored:X} instead of 0x{original:X}.");
    }
}
