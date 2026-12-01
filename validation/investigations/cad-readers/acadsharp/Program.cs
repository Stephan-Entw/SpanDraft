using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

internal static class Program
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args is ["worker", var file, var resultPath, var id, var workerName, var probe])
        {
            Write(resultPath, Audit.Read(file, id, workerName, probe == "yes", Path.GetDirectoryName(resultPath)!));
            return 0;
        }
        if (args.Length is < 2 or > 3 || (args.Length == 3 && args[2] != "--probes"))
        {
            Console.Error.WriteLine("CadAudit <input-directory> <new-or-empty-output-directory> [--probes]");
            return 2;
        }
        var source = Path.GetFullPath(args[0]);
        var target = Path.GetFullPath(args[1]);
        if (!Directory.Exists(source) || Path.GetRelativePath(source, target) is "." ||
            !Path.GetRelativePath(source, target).StartsWith(".."+Path.DirectorySeparatorChar) &&
            !Path.IsPathRooted(Path.GetRelativePath(source, target)) &&
            Path.GetRelativePath(source, target) != "..")
        {
            Console.Error.WriteLine("Input must exist and output must be outside it.");
            return 2;
        }
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any())
        {
            Console.Error.WriteLine("Output directory must be empty.");
            return 2;
        }
        var enumeration = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var sources = Directory.EnumerateFiles(source, "*", enumeration)
            .Where(p => Path.GetExtension(p).Equals(".dxf", StringComparison.OrdinalIgnoreCase) ||
                Path.GetExtension(p).Equals(".dwg", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
        Directory.CreateDirectory(target);
        var results = new List<Result>();
        foreach (var path in sources)
        {
            var fileId = $"cad-{results.Count + 1:D3}";
            var name = Path.GetRelativePath(source, path);
            var jsonFile = Path.Combine(target, fileId+".json");
            Result result;
            try { result = RunWorker(path, jsonFile, fileId, name, args.Length == 3); }
            catch (Exception ex) { result = new() { Id = fileId, File = name, Bytes = new FileInfo(path).Length, Format = Path.GetExtension(path).TrimStart('.').ToUpperInvariant(), Stage = "Worker", Error = ex.ToString() }; }
            Write(jsonFile, result);
            results.Add(result);
        }
        Console.WriteLine($"{results.Count(r => r.ReadOk)}/{sources.Length} readable. Reports: {target}");
        return sources.Length == 0 ? 2 : results.All(r => r.ReadOk && r.Error is null) ? 0 : 1;
    }

    static Result RunWorker(string path, string jsonFile, string id, string name, bool probes)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true, CreateNoWindow = true
        };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        foreach (var argument in new[] { "worker", path, jsonFile, id, name, probes ? "yes" : "no" })
            start.ArgumentList.Add(argument);
        var sw = Stopwatch.StartNew();
        using var child = Process.Start(start) ?? throw new InvalidOperationException("Worker could not be started.");
        var error = child.StandardError.ReadToEndAsync();
        var output = child.StandardOutput.ReadToEndAsync();
        long observedPeak = 0;
        string? failure = null;
        while (!child.WaitForExit(50))
        {
            try { child.Refresh(); observedPeak = Math.Max(observedPeak, child.PeakWorkingSet64); }
            catch (InvalidOperationException) when (child.HasExited) { break; }
            if (sw.Elapsed < TimeSpan.FromSeconds(90) && observedPeak < 768L * 1024 * 1024) continue;
            failure = $"Worker stopped after {sw.Elapsed.TotalSeconds:F2} s, observed peak {observedPeak} bytes.";
            child.Kill(entireProcessTree: true);
            child.WaitForExit();
            break;
        }
        if (failure is not null || child.ExitCode != 0 || !File.Exists(jsonFile))
            throw new InvalidOperationException($"{failure} Worker exit code {child.ExitCode}. {error.GetAwaiter().GetResult()} {output.GetAwaiter().GetResult()}");
        var result = JsonSerializer.Deserialize<Result>(File.ReadAllText(jsonFile), Json)!;
        result.WorkerMilliseconds = sw.Elapsed.TotalMilliseconds;
        result.PeakBytes = Math.Max(result.PeakBytes, observedPeak);
        return result;
    }

    public static void Write<T>(string path, T value) => File.WriteAllText(path, JsonSerializer.Serialize(value, Json), new UTF8Encoding(false));
}
