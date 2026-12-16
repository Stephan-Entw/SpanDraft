using Avalonia;
using System.Globalization;
using SpanDraft.Desktop.Activation;
using SpanDraft.Desktop.Persistence;

namespace SpanDraft.Desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var request = LaunchRequest.FromArguments(args);
        var systemCulture = CultureInfo.CurrentCulture;
        var systemUiCulture = CultureInfo.CurrentUICulture;
        DataScope scope;
        try { scope = DataScope.Local(); }
        catch (DataAreaUnavailableException error)
        {
            StartupErrorReporter.ReportDataAreaUnavailable(error);
            return 1;
        }
        Console.Error.WriteLine($"SpanDraft data area: {scope.Directory}");
        return DesktopBootstrap.Run(scope, request,
            () =>
            {
                var files = new ProjectFileStore();
                return DesktopStartupContext.LoadAsync(files, LocalSettingsStore.Local(files)).GetAwaiter().GetResult();
            },
            (startup, broker) =>
            {
                BuildAvaloniaApp(startup, systemCulture, systemUiCulture, broker, request).StartWithClassicDesktopLifetime(args);
                return 0;
            });
    }

    public static AppBuilder BuildAvaloniaApp(DesktopStartupContext startup, CultureInfo systemCulture,
        CultureInfo systemUiCulture, BrokerServer? broker = null, LaunchRequest? initial = null)
    {
        var host = new DesktopApplicationHost(startup);
        // Shared services, then the process culture; both complete before Avalonia creates any XAML.
        host.InitializeAsync(systemCulture, systemUiCulture).GetAwaiter().GetResult();
        if (broker is not null) host.AttachBroker(broker);
        if (initial is not null) host.SetInitialRequest(initial);
        return AppBuilder.Configure(() => new App(host))
            .UsePlatformDetect()
            .LogToTrace();
    }
}
