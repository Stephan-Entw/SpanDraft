using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using SpanDraft.Desktop.Activation;
using SpanDraft.Desktop.Platforms.Windows;
using SpanDraft.Desktop.Resources;

namespace SpanDraft.Desktop;

public partial class App : Application
{
    private readonly DesktopApplicationHost _host;
    private readonly bool _renderWindowsTitleBar;
    internal bool PanelMotionEnabled { get; private set; }

    public App() : this(new DesktopApplicationHost()) { }
    public App(DesktopApplicationHost host) : this(host, renderWindowsTitleBar: false) { }
    internal App(DesktopApplicationHost host, bool renderWindowsTitleBar)
    {
        _host = host;
        _renderWindowsTitleBar = renderWindowsTitleBar;
    }

    /// <summary>Set only by a real macOS desktop session; tests and tools keep the in-window menu.</summary>
    internal bool NativeMenuEnabled { get; private set; }

    /// <summary>Set by a real Windows desktop session or explicitly by the Windows help renderer; tests keep the menu row.</summary>
    internal bool WindowsTitleBarEnabled { get; private set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        NativeMenuEnabled = OperatingSystem.IsMacOS() && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime;
        if (NativeMenuEnabled) AttachApplicationMenu();
        WindowsTitleBarEnabled = OperatingSystem.IsWindows()
            && (_renderWindowsTitleBar || ApplicationLifetime is IClassicDesktopStyleApplicationLifetime);
        if (WindowsTitleBarEnabled) Styles.Add(WindowsTitleBar.CaptionButtonStyles());
    }

    // The system adds Services, Hide and Quit; Quit reaches the workspaces through their Closing event.
    private void AttachApplicationMenu()
    {
        Name = Strings.ApplicationTitle;
        var about = new NativeMenuItem(Strings.About);
        about.Click += (_, _) => _host.Workspaces.Active?.Window.ShowAboutFromApplicationMenu();
        var settings = new NativeMenuItem(Strings.Settings) { Gesture = new KeyGesture(Key.OemComma, KeyModifiers.Meta) };
        settings.Click += (_, _) => _host.Workspaces.Active?.Window.ShowSettingsFromApplicationMenu();
        NativeMenu.SetMenu(this, new NativeMenu { about, new NativeMenuItemSeparator(), settings });
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            PanelMotionEnabled = Controls.PanelMotion.SystemAllowsMotion();
            desktop.ShutdownMode = ShutdownMode.OnLastWindowClose;
            desktop.MainWindow = _host.Workspaces.CreateInitial().Window;
            if (OperatingSystem.IsMacOS()) MacActivationSource.Attach(this, _host);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
