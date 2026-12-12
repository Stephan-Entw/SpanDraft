using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;

namespace SpanDraft.Desktop.Controls;

public static class PanelMotion
{
    public static readonly TimeSpan Hover = TimeSpan.FromMilliseconds(120);
    public static readonly TimeSpan Press = TimeSpan.FromMilliseconds(70);
    internal static readonly TimeSpan Group = TimeSpan.FromMilliseconds(180);
    internal static readonly TimeSpan Panel = TimeSpan.FromMilliseconds(240);

    internal static bool Enabled => Application.Current is App { PanelMotionEnabled: true };

    internal static Transitions SlidePanel() => Reveal(PanelHost.ProgressProperty, Panel, new SineEaseInOut());
    internal static Transitions RevealGroup() => Reveal(ModelGroup.ProgressProperty, Group, new CubicEaseOut());

    private static Transitions Reveal(AvaloniaProperty property, TimeSpan duration, Easing easing) =>
        [new DoubleTransition { Property = property, Duration = duration, Easing = easing }];

    // Read the native preference once when the desktop session starts.
    internal static bool SystemAllowsMotion()
    {
        if (OperatingSystem.IsWindows())
            return SystemParametersInfo(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, out var enabled, 0) && enabled != 0;
        if (OperatingSystem.IsMacOS())
        {
            var workspace = Send(GetClass("NSWorkspace"), Selector("sharedWorkspace"));
            return GetBool(workspace, Selector("accessibilityDisplayShouldReduceMotion")) == 0;
        }
        return true;
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static extern bool SystemParametersInfo(uint action, uint param, out int value, uint flags);

    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    [DllImport(ObjC, EntryPoint = "objc_getClass")]
    private static extern nint GetClass(string name);
    [DllImport(ObjC, EntryPoint = "sel_registerName")]
    private static extern nint Selector(string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint receiver, nint selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern byte GetBool(nint receiver, nint selector);
}
