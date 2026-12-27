using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using SpanDraft.Desktop;

namespace SpanDraft.Tests;

/// <summary>Real Avalonia controls and styles with inert platform services; no native windows or file I/O.</summary>
public sealed class DesktopControlEnvironment : IDisposable
{
    // Avalonia 12 hides platform service registration from its public reference assemblies.
    // Access it only here so the product needs no test hooks or headless package.
    private readonly IDisposable _scope = (IDisposable)typeof(AvaloniaLocator).GetMethod("EnterScope")!.Invoke(null, null)!;
    private readonly TextDecoration? _previousUnderline;
    private readonly IKeyboardDevice _keyboard;

    public DesktopControlEnvironment(double renderScaling = 1)
    {
        // This collection is serialized, but xUnit can choose a different worker for
        // each test. Give each inert window environment its own owning dispatcher.
        typeof(Dispatcher).GetMethod("ResetBeforeUnitTests", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
        Dispatcher.UIThread.VerifyAccess();
        ForgetPendingLoadedEvents();
        Bind(DispatchProxy.Create<ICursorFactory, CursorFactoryProxy>());
        Bind((IRenderLoop)typeof(RenderLoop).GetMethod("FromTimer")!.Invoke(null,
            [DispatchProxy.Create<IRenderTimer, DefaultPlatformProxy>()])!);
        Bind(DispatchProxy.Create<IPlatformIconLoader, DefaultPlatformProxy>());
        var windowing = DispatchProxy.Create<IWindowingPlatform, WindowingPlatformProxy>();
        ((WindowingPlatformProxy)windowing).RenderScaling = renderScaling;
        Bind(windowing);
        Bind((IPlatformSettings)Activator.CreateInstance(typeof(DefaultPlatformSettings), nonPublic: true)!);
        var primary = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        var hotkeys = (PlatformHotkeyConfiguration)Activator.CreateInstance(typeof(PlatformHotkeyConfiguration),
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
            [primary, KeyModifiers.Shift, OperatingSystem.IsMacOS() ? KeyModifiers.Alt : KeyModifiers.Control], null)!;
        var redo = new List<KeyGesture> { new(Key.Z, primary | KeyModifiers.Shift) };
        if (OperatingSystem.IsWindows()) redo.Add(new(Key.Y, KeyModifiers.Control));
        typeof(PlatformHotkeyConfiguration).GetProperty("Redo")!.SetValue(hotkeys, redo);
        Bind(hotkeys);
        Bind((IFocusManager)Activator.CreateInstance(typeof(FocusManager), nonPublic: true)!);
        // Every window observes the input manager until it is closed. With one of its own, an environment takes the windows
        // along that a test left open.
        var inputManager = typeof(InputElement).Assembly.GetType("Avalonia.Input.InputManager")!;
        Bind(inputManager.GetInterface("IInputManager")!, Activator.CreateInstance(inputManager, nonPublic: true)!);
        Bind(_keyboard = (IKeyboardDevice)Activator.CreateInstance(typeof(KeyboardDevice), nonPublic: true)!);
        var mediaType = typeof(Dispatcher).Assembly.GetType("Avalonia.Media.MediaContext")!;
        Bind(mediaType, null!);
        var media = mediaType.GetProperty("Instance")!.GetValue(null)!;
        var clock = mediaType.GetProperty("Clock")!.GetValue(media)!;
        Bind(clock.GetType().GetInterfaces().Single(i => i.Name == "IGlobalClock"), clock);
        var app = new App();
        Bind<Application>(app);
        foreach (string service in new[] { "IGlobalStyles", "IGlobalDataTemplates", "IThemeVariantHost" })
            Bind(typeof(Application).GetInterfaces().Single(i => i.Name == service), app);
        app.Initialize();

        // Temporary workaround for AvaloniaUI/Avalonia#21469. The static underline
        // keeps its original test worker's dispatcher across headless test scopes.
        var underline = TextDecorations.Underline;
        if (!underline[0].CheckAccess())
        {
            _previousUnderline = underline[0];
            underline[0] = new TextDecoration { Location = TextDecorationLocation.Underline };
        }
    }

    public static void ShowInitialized(MainWindow window) => RunOnDispatcher(() =>
    {
        window.Show();
        return window.Initialization;
    });

    public static void RunOnDispatcher(Func<Task> action)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        try
        {
            var completion = ProjectTestSupport.WaitFor(action());
            if (!completion.IsCompleted)
            {
                var frame = new DispatcherFrame();
                completion.GetAwaiter().OnCompleted(() => frame.Continue = false);
                Dispatcher.UIThread.PushFrame(frame);
            }
            completion.GetAwaiter().GetResult();
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    public static void ArrangeSection(Window window,double width=1250,double height=800)
    {
        window.Width=width; window.Height=height; window.ApplyTemplate();
        var root = (Control)window.Content!;
        for (int pass = 0; pass < 2; pass++)
        {
            Dispatcher.UIThread.RunJobs();
            // The platform proxy does not send native resize callbacks. Supply the viewport
            // constraint normally, without invalidating any control's layout caches.
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height));
        }
    }

    public void Dispose()
    {
        if (_previousUnderline is not null)
            TextDecorations.Underline[0] = _previousUnderline;
        ForgetPendingLoadedEvents();
        // The text input of the keyboard observes a static property and holds the focused element, and so its window. Only
        // that is let go: moving the focus itself would run the handlers of a test that is over.
        var textInput = typeof(KeyboardDevice).GetField("_textInputManager", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_keyboard)!;
        textInput.GetType().GetMethod("SetFocusedElement")!.Invoke(textInput, [null]);
        _scope.Dispose();
    }

    /// <summary>
    /// Avalonia collects the controls whose Loaded event is due in static fields, which one job of the dispatcher empties. When
    /// a test ends before that job ran, its dispatcher is gone, but the job still counts as posted: no later control in the
    /// process would get the event, and every one would stay in the queue.
    /// </summary>
    private static void ForgetPendingLoadedEvents()
    {
        const BindingFlags fields = BindingFlags.Static | BindingFlags.NonPublic;
        ((HashSet<Control>)typeof(Control).GetField("_loadedQueue", fields)!.GetValue(null)!).Clear();
        ((Queue<Control>)typeof(Control).GetField("_loadedProcessingQueue", fields)!.GetValue(null)!).Clear();
        typeof(Control).GetField("_isLoadedProcessing", fields)!.SetValue(null, false);
    }

    private static void Bind<T>(T service) => Bind(typeof(T), service!);

    /// <summary>Registers a platform service in this environment's locator scope (e.g. platform lifetime events).</summary>
    public static void BindService<T>(T service) => Bind(service);

    private static void Bind(Type serviceType, object service)
    {
        var registration = GetRegistration(serviceType);
        registration.GetType().GetMethod("ToConstant")!.MakeGenericMethod(serviceType).Invoke(registration, [service]);
    }

    private static object GetRegistration(Type serviceType)
    {
        var locator = typeof(AvaloniaLocator).GetProperty("CurrentMutable")!.GetValue(null)!;
        return locator.GetType().GetMethods()
            .Single(m => m.Name == "Bind" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0)
            .MakeGenericMethod(serviceType).Invoke(locator, null)!;
    }

    public void EnableRoutedKeyboardNavigation()
    {
        foreach (string name in new[] { "KeyboardNavigationHandler", "AccessKeyHandler" })
        {
            var implementation = typeof(InputElement).Assembly.GetType("Avalonia.Input." + name)!;
            var service = implementation.GetInterface("I" + name)!;
            var registration = GetRegistration(service);
            registration.GetType().GetMethod("ToTransient")!.MakeGenericMethod(implementation).Invoke(registration, null);
        }
    }

    public static bool MoveFocus(InputElement root, IInputElement input, NavigationDirection direction)
    {
        var type = typeof(InputElement).Assembly.GetType("Avalonia.Input.KeyboardNavigationHandler")!;
        var handler = Activator.CreateInstance(type, nonPublic: true)!;
        type.GetMethod("SetOwner")!.Invoke(handler, [root]);
        return (bool)type.GetMethod("Move")!.Invoke(handler, [input, direction, KeyModifiers.None, null])!;
    }

    public class DefaultPlatformProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args) =>
            method!.ReturnType.IsValueType && method.ReturnType != typeof(void)
                ? Activator.CreateInstance(method.ReturnType) : null;
    }

    public class WindowingPlatformProxy : DefaultPlatformProxy
    {
        public double RenderScaling { get; set; } = 1;
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name != "CreateWindow") return base.Invoke(method, args);
            var window = DispatchProxy.Create<IWindowImpl, WindowPlatformProxy>();
            ((WindowPlatformProxy)window).RenderScaling = RenderScaling;
            return window;
        }
    }

    public class CursorFactoryProxy : DefaultPlatformProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args) =>
            DispatchProxy.Create<ICursorImpl, DefaultPlatformProxy>();
    }

    public class WindowPlatformProxy : DefaultPlatformProxy
    {
        public double RenderScaling { get; set; } = 1;
        private Compositor? _compositor;
        private Size _clientSize = new(1250, 800);
        private Action? _closed;
        private readonly IScreenImpl _screens = DispatchProxy.Create<IScreenImpl, DefaultPlatformProxy>();
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name == "Resize" && args?[0] is Size size) { _clientSize = size; return null; }
            if (method.Name == "set_Closed") { _closed = (Action?)args?[0]; return null; }
            if (method.Name == "Dispose") { var closed = _closed; _closed = null; closed?.Invoke(); return null; }
            return method.Name == "TryGetFeature"
                && args?[0] is Type type && type == typeof(IScreenImpl) ? _screens : method.Name switch
            {
                "get_Compositor" => _compositor ??= (Compositor)Activator.CreateInstance(typeof(Compositor), [null, false])!,
                "get_ClientSize" => _clientSize,
                "get_MaxAutoSizeHint" => new Size(1250, 800),
                "get_RenderScaling" or "get_DesktopScaling" => RenderScaling,
                "get_Surfaces" => Array.CreateInstance(method.ReturnType.GetElementType()!, 0),
                _ => base.Invoke(method, args)
            };
        }
    }
}
