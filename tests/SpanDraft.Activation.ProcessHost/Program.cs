using SpanDraft.Desktop;
using SpanDraft.Desktop.Activation;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Presentation;

// Usage: <dataScopeDirectory> <launchArgument>
// Drives the real election and broker contract from its own OS process. It never uses DesktopBootstrap, so no
// StartupErrorReporter dialog can block a test run; outcomes are printed as single lines on stdout instead.
// stdin: "go" starts the election (shared start gate), then "ready" marks the Primary Ready and "exit" releases it.
//
// Usage: library-writer <libraryFile>
// A second SpanDraft process that writes a user library file under the production writer lock. stdin: "lock" takes
// the lock ("locked"), "write <text>" replaces the file atomically while the lock is held ("written"), "release"
// releases it ("released"), "hold" keeps the versions from any cleanup as a restore does ("held") until "unhold"
// ("unheld"), "exit" ends the process.
//
// Usage: library-saver <sectionLibraryFile> <prefix> <count> [pause-replace|pause-confirm] [no-lock]
// A SpanDraft process that saves sections through the real section library service. stdin: "go" starts. It adds
// "<prefix>-1" … "<prefix>-<count>", reloading and retrying when another process changed the file meanwhile, and says
// "done". With a pause it says "paused" at that step of its first save (before the atomic replacement, or after it
// and before the version is confirmed) and waits there to be killed. "no-lock" is the negative control: the writer
// lock is not taken.
if (args is ["library-writer", var libraryFile]) return await LibraryWriter(libraryFile);
if (args is ["library-saver", var saverFile, var prefix, var countText, .. var options])
    return await LibrarySaver(saverFile, prefix, int.Parse(countText, System.Globalization.CultureInfo.InvariantCulture), options);
var scope = new DataScope(args[0]);
var request = LaunchRequest.FromArguments([args[1]]);
Say("waiting");
if (Console.ReadLine() != "go") return 2;

var outcome = await InstanceCoordinator.ResolveAsync(scope, request);
if (outcome.Primary is not { } primary)
{
    Say($"outcome {outcome.Kind}");
    return outcome.Kind == InstanceOutcomeKind.Forwarded ? 0 : 1;
}

using (primary)
using (var broker = BrokerServer.Start(primary.Metadata))
{
    // Domain stores live outside the DataScope and are never loaded; the host only needs them to exist.
    var files = new ProjectFileStore();
    string stores = scope.Directory + "-stores";
    var host = new DesktopApplicationHost(new DesktopStartupContext(files,
        new LocalSettingsStore(files, Path.Combine(stores, "settings.json")), UserSettings.Default)
    {
        StateStores = DesktopStateStores.InDirectory(files, stores),
        UserNameProvider = static () => null
    });
    host.SetInitialRequest(request);
    host.AttachBroker(broker);
    var handleBrokerRequest = broker.Handler;
    broker.Handler = incoming =>
    {
        var status = handleBrokerRequest(incoming);
        if (status == BrokerStatus.Retry) Say($"retry {Describe(incoming)}");
        return status;
    };
    host.Activation.SetConsumer(handled => { Say($"handled {Describe(handled)}"); return Task.FromResult(true); });
    host.Activation.Enqueued += () => _ = host.Activation.PumpAsync();
    Say($"primary {Describe(request)}");
    for (string? command; (command = Console.ReadLine()) is not null and not "exit";)
        if (command == "ready") host.MarkReady();
    host.BeginShutdown();
}
return 0;

static string Describe(LaunchRequest request) => $"{request.Type} {request.Value}";

static async Task<int> LibraryWriter(string path)
{
    var files = new ProjectFileStore();
    IAsyncDisposable? held = null, versions = null;
    Say("waiting");
    for (string? command; (command = Console.ReadLine()) is not null and not "exit";)
    {
        if (command == "lock") { held = await files.LockExclusiveAsync(path); Say("locked"); }
        else if (command.StartsWith("write ", StringComparison.Ordinal))
        {
            await files.WriteAtomicAsync(path, System.Text.Encoding.UTF8.GetBytes(command["write ".Length..]));
            Say("written");
        }
        else if (command == "release" && held is not null) { await held.DisposeAsync(); held = null; Say("released"); }
        else if (command == "hold") { versions = await new LibraryFile(files, path).HoldVersionsAsync(); Say(versions is null ? "refused" : "held"); }
        else if (command == "unhold" && versions is not null) { await versions.DisposeAsync(); versions = null; Say("unheld"); }
    }
    if (held is not null) await held.DisposeAsync();
    return 0;
}

static async Task<int> LibrarySaver(string path, string prefix, int count, string[] options)
{
    string? pause = options.FirstOrDefault(o => o.StartsWith("pause-", StringComparison.Ordinal));
    var files = new PausingFileStore(new ProjectFileStore(), path, pause, lockFree: options.Contains("no-lock"));
    var service = new SpanDraft.Desktop.Services.SectionLibraryService(new SectionLibraryStore(files, path));
    await service.LoadAsync();
    Say("waiting");
    if (Console.ReadLine() != "go") return 2;
    var shape = new SpanDraft.Core.Sections.Parametric.RectangleSectionGeometry(
        SpanDraft.Core.Units.Length.FromMeters(.1), SpanDraft.Core.Units.Length.FromMeters(.2));
    for (int i = 1; i <= count; i++)
    {
        while (true)
        {
            var result = await service.AddAsync($"{prefix}-{i}", shape);
            if (result.Succeeded) break;
            // Another process changed the file, or holds its lock past the timeout: read it again and retry.
            await service.ReloadAsync();
        }
    }
    Say("done");
    return 0;
}

static void Say(string line)
{
    Console.Out.WriteLine(line);
    Console.Out.Flush();
}

/// <summary>
/// The production file store, optionally pausing one step of a library write so that a test can kill the process
/// exactly there, and optionally without the writer lock (negative control).
/// </summary>
internal sealed class PausingFileStore(IProjectFileStore inner, string libraryFile, string? pause, bool lockFree) : IProjectFileStore
{
    private readonly string _library = Path.GetFullPath(libraryFile);
    public Task<byte[]?> ReadAsync(string path) => inner.ReadAsync(path);
    public async Task WriteAtomicAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
    {
        if (pause == "pause-replace" && Path.GetFullPath(path) == _library) Hold();
        await inner.WriteAtomicAsync(path, bytes, cancellationToken);
    }
    public Task DeleteAsync(string path) => inner.DeleteAsync(path);
    public Task<bool> TryWriteNewAtomicAsync(string path, byte[] bytes, CancellationToken cancellationToken = default) =>
        inner.TryWriteNewAtomicAsync(path, bytes, cancellationToken);
    public Task<IAsyncDisposable> LockExclusiveAsync(string path, CancellationToken cancellationToken = default) =>
        lockFree ? Task.FromResult<IAsyncDisposable>(new NoLock()) : inner.LockExclusiveAsync(path, cancellationToken);
    public Task<IReadOnlyList<string>?> ListFilesAsync(string directory) => inner.ListFilesAsync(directory);
    public Task<bool> TryMoveNewAsync(string source, string destination, CancellationToken cancellationToken = default)
    {
        if (pause == "pause-confirm") Hold();
        return inner.TryMoveNewAsync(source, destination, cancellationToken);
    }
    public Task<IAsyncDisposable?> TryHoldAsync(string path, bool exclusive) => inner.TryHoldAsync(path, exclusive);
    public Task CreateDirectoryAsync(string directory) => inner.CreateDirectoryAsync(directory);
    public Task SyncDirectoryAsync(string directory) => inner.SyncDirectoryAsync(directory);

    /// <summary>Stops here until the process is killed; stdin is never answered.</summary>
    private static void Hold()
    {
        Console.Out.WriteLine("paused");
        Console.Out.Flush();
        Thread.Sleep(Timeout.Infinite);
    }

    private sealed class NoLock : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
