using System.Diagnostics;
using System.Globalization;
using System.Text;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Geometry;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Libraries;
using SpanDraft.Desktop.Persistence;
using SpanDraft.Desktop.Services;

namespace SpanDraft.Performance;

/// <summary>
/// Measures the user libraries through their real services on real files in a temporary folder: loading, the first save of
/// a session, further saves and the version history. Without Avalonia; synthetic data only.
/// </summary>
internal static class LibraryMeasurements
{
    internal static readonly string[] Libraries = ["materials", "parametric", "simple", "medium", "mixed", "large"];

    internal static int Run(string[] args)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        if (args.Length % 2 != 0) throw new ArgumentException("Expected named argument/value pairs.");
        for (int i = 0; i < args.Length; i += 2)
            if (args[i] is not ("--library" or "--versions" or "--runs") || !options.TryAdd(args[i], args[i + 1]))
                throw new ArgumentException("Unknown or duplicate option.");
        string selected = options.GetValueOrDefault("--library", "all");
        string[] libraries = selected == "all" ? Libraries : selected.Split(',');
        if (libraries.Except(Libraries).Any()) throw new ArgumentException("Unknown library: " + selected);
        int[] versions = options.GetValueOrDefault("--versions", "0,10,39").Split(',')
            .Select(v => int.Parse(v, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray();
        int runs = int.Parse(options.GetValueOrDefault("--runs", "5"), NumberStyles.None, CultureInfo.InvariantCulture);
        if (runs < 1) throw new ArgumentException("At least one run is needed.");
        Console.WriteLine("library,versions,step,median ms,max ms,median allocated MB,file MB,folder MB");
        foreach (string library in libraries)
            foreach (int count in versions) MeasureAsync(library, count, runs).GetAwaiter().GetResult();
        return 0;
    }

    private static async Task MeasureAsync(string library, int versionCount, int runs)
    {
        var results = new Dictionary<string, List<(double Ms, double Mb)>>();
        long file = 0, folder = 0;
        // One run first that is not counted: it compiles the code. Every run starts a new service, as a program start does.
        for (int run = -1; run < runs; run++)
        {
            string directory = Directory.CreateTempSubdirectory("spandraft-library-").FullName;
            try
            {
                string path = Path.Combine(directory, "library.json");
                Prepare(library, path, versionCount);
                ContourReuse.Shared.Clear();
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                void Keep(string step, (double, double) value)
                {
                    if (run < 0) return;
                    if (!results.TryGetValue(step, out var list)) results[step] = list = [];
                    list.Add(value);
                }
                var files = new ProjectFileStore();
                if (library == "materials")
                {
                    var service = new MaterialLibraryService(new MaterialLibraryStore(files, path));
                    Keep("load", await TimeAsync(service.LoadAsync));
                    Keep("first save", await TimeAsync(() => Succeeded(service.AddAsync(Material(100_000)))));
                    Keep("further save", await TimeAsync(() => Succeeded(service.AddAsync(Material(100_001)))));
                    Keep("history shown", await TimeAsync(service.ListVersionNamesAsync));
                    Keep("history checked", await TimeAsync(service.ListVersionsAsync));
                }
                else
                {
                    var service = new SectionLibraryService(new SectionLibraryStore(files, path));
                    Keep("load", await TimeAsync(service.LoadAsync));
                    Task Favorite(int index, bool on) => Succeeded(service.SetFavoriteAsync(service.State.Snapshot!.All[index], on));
                    Keep("first save", await TimeAsync(() => Favorite(0, true)));
                    Keep("further save", await TimeAsync(() => Favorite(1, true)));
                    var shown = service.State.Snapshot!; var options = Desktop.Presentation.ResultPresentationOptions.Default;
                    IReadOnlyList<Desktop.ViewModels.SectionLibraryListBuilder.ListEntry> entries = [];
                    Task Build(string search) => Task.FromResult(Desktop.ViewModels.SectionLibraryListBuilder.Build(shown, entries, [],
                        new(search, null, Desktop.ViewModels.SectionListColumn.Name, false, new HashSet<string>()), options));
                    Keep("list first search", await TimeAsync(() => { entries = Desktop.ViewModels.SectionLibraryListBuilder.Entries(shown, options); return Build("e"); }));
                    Keep("list next search", await TimeAsync(() => Build("entry")));
                    Keep("history shown", await TimeAsync(service.ListVersionNamesAsync));
                    Keep("history checked", await TimeAsync(service.ListVersionsAsync));
                }
                file = new FileInfo(path).Length;
                if (versionCount > 0)
                {
                    await files.WriteAtomicAsync(path, "{"u8.ToArray());
                    ContourReuse.Shared.Clear();
                    Keep("offer for a damaged file", await TimeAsync(library == "materials"
                        ? new MaterialLibraryService(new MaterialLibraryStore(files, path)).LoadAsync : new SectionLibraryService(new SectionLibraryStore(files, path)).LoadAsync));
                }
                folder = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
            }
            finally { Directory.Delete(directory, recursive: true); }
        }
        foreach (var (step, values) in results)
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{library},{versionCount},{step},{Median(values.Select(v => v.Ms)):F1},{values.Max(v => v.Ms):F1},{Median(values.Select(v => v.Mb)):F1},{file / 1e6:F2},{folder / 1e6:F1}"));
    }

    private static async Task Succeeded(Task<LibraryMutationResult> change)
    {
        var result = await change;
        if (!result.Succeeded) throw new InvalidOperationException("The library was not saved: " + result.Outcome, result.Failure);
    }

    private static async Task<(double Ms, double Mb)> TimeAsync(Func<Task> work)
    {
        long before = GC.GetTotalAllocatedBytes(precise: true), start = Stopwatch.GetTimestamp();
        await work();
        double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        return (ms, (GC.GetTotalAllocatedBytes(precise: true) - before) / 1e6);
    }

    private static double Median(IEnumerable<double> values)
    {
        double[] sorted = values.Order().ToArray();
        return sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
    }

    /// <summary>A library file and uncompressed versions as SpanDraft 2.0.0 left them, one a day, each with other content.</summary>
    private static void Prepare(string library, string path, int versionCount)
    {
        var names = new LibraryVersionNames(path);
        Directory.CreateDirectory(names.Directory);
        byte[] content = Content(library);
        for (int i = 1; i <= versionCount; i++)
        {
            // A version differs in the name of its first entry, as after a rename.
            byte[] version = i == versionCount ? content
                : Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(content).Replace("\"Entry 0000\"", $"\"Before {i:D3}\"", StringComparison.Ordinal));
            var saved = DateTime.UtcNow.AddDays(i - versionCount - 1);
            File.WriteAllBytes(names.PathOf(names.Name(i, saved, LibraryVersionNames.Checksum(version), LibraryVersionReason.Saved, pending: false)), version);
        }
        File.WriteAllBytes(path, content);
    }

    private static byte[] Content(string library) => library switch
    {
        "materials" => MaterialLibraryCodec.Serialize(new(Enumerable.Range(0, 1000).Select(Material))),
        "parametric" => Sections(1000, i => new RectangleSectionGeometry(Length.FromMeters(.02 + i * 1e-5), Length.FromMeters(.05))),
        "simple" => Sections(1000, i => Contour(i, 8)),
        "medium" => Sections(1000, i => Contour(i, 100)),
        "mixed" => Sections(1000, i => (i % 5) switch
        {
            0 => Contour(i, 170, holes: 5),
            1 or 2 => Contour(i, 8),
            3 => new ISectionGeometry(Length.FromMeters(.2 + i * 1e-5), Length.FromMeters(.1), Length.FromMeters(.006), Length.FromMeters(.009), Length.FromMeters(.01)),
            _ => new ManualSectionDefinition(Area.FromSquareMeters(1e-3 + i * 1e-7), new(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(1e-6), SectionModulus.FromCubicMeters(1e-5)))
        }),
        _ => Sections(20, i => Contour(i, 5000))
    };

    private static byte[] Sections(int count, Func<int, ISectionDefinition> section) =>
        SectionLibraryCodec.Serialize(new(Enumerable.Range(0, count).Select(i => new SectionLibraryEntry($"Entry {i:D4}", section(i)))));

    private static Material Material(int index) => new($"Entry {index:D4}", Pressure.FromPascals(210e9), Pressure.FromPascals(235e6 + index), MaterialStrengthType.Re);

    /// <summary>A gear-like outline whose points differ for every index; optionally with round holes.</summary>
    private static ContourSectionDefinition Contour(int index, int elements, int holes = 0)
    {
        var points = Enumerable.Range(0, elements).Select(i =>
        {
            double angle = 2 * Math.PI * i / elements, radius = .1 + index * 1.234567e-6 + (i % 2 == 0 ? .004 : 0);
            return SectionPoint.FromMeters(radius * Math.Cos(angle), radius * Math.Sin(angle));
        }).ToArray();
        var outer = new SectionContour(points.Select((p, i) => new SectionLine(p, points[(i + 1) % points.Length])));
        return new(new SectionGeometry(outer, Enumerable.Range(0, holes).Select(i =>
        {
            double angle = 2 * Math.PI * i / holes;
            var center = SectionPoint.FromMeters(.05 * Math.Cos(angle), .05 * Math.Sin(angle));
            var start = SectionPoint.FromMeters(center.Y.Meters + .005, center.Z.Meters);
            return new SectionContour([new SectionArc(center, start, start, ArcDirection.Counterclockwise)]);
        })));
    }
}
