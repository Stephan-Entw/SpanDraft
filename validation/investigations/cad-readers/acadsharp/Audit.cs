using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ACadSharp;
using ACadSharp.Blocks;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using CSMath;

record Notice(string Stage, string Level, string Message, string? Exception, string? Handle = null, string? Entity = null, string? Path = null);
record Raw(string Scope, string Handle, string Kind, string Class, string Layer, bool Invisible, bool ProxyGraphics, Dictionary<string, object?> Fields);
record BlockInfo(string Name, string Handle, P Base, string Flags, string? Xref, int Entities, string? Layout);
record Instance(string Path, string Scope, string Handle, string? Definition, Affine? Transform, double? Determinant, double Angle,
    P Scale, P Location, P Normal, int Rows, int Columns, bool Clipped);
record Gap(string Scope, string Pair, string Method, string From, string To, int EquidistantCandidates, double Distance, double DistanceXY);
record Probe(string Name, string Method, Affine? Matrix, double? DiagonalProduct, string? Error, Shape[] Shapes, string[] Types);
record FitTrial(string Handle, string Parameterization, string Status, string? Error, P[] Samples, P[][]? TangentPairs = null);

sealed class Result
{
    public string Id { get; set; } = "";
    public string File { get; set; } = "";
    public long Bytes { get; set; }
    public string? Sha256 { get; set; }
    public string Format { get; set; } = "";
    public string? SourceVersion { get; set; }
    public string? ReaderVersion { get; set; }
    public string? Encoding { get; set; }
    public int? SourceInsUnits { get; set; }
    public int? InsUnits { get; set; }
    public string? UnitsName { get; set; }
    public bool ReadOk { get; set; }
    public string Stage { get; set; } = "";
    public string? Error { get; set; }
    public double ReaderMilliseconds { get; set; }
    public double AnalysisMilliseconds { get; set; }
    public double WorkerMilliseconds { get; set; }
    public double CpuMilliseconds { get; set; }
    public long AllocatedBytes { get; set; }
    public long PeakBytes { get; set; }
    public string? Thumbnail { get; set; }
    public string? ThumbnailStatus { get; set; }
    public List<Notice> Notices { get; set; } = [];
    public List<Raw> Entities { get; set; } = [];
    public List<BlockInfo> Blocks { get; set; } = [];
    public List<Instance> Instances { get; set; } = [];
    public List<Shape> Shapes { get; set; } = [];
    public List<Gap> Gaps { get; set; } = [];
    public List<Probe> Probes { get; set; } = [];
    public List<FitTrial> FitTrials { get; set; } = [];
}

static partial class Audit
{
    public static string Version => typeof(CadDocument).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "3.8.35";

    public static Result Read(string path, string id, string name, bool probes, string output)
    {
        var result = new Result { File = name, Id = id, Bytes = new FileInfo(path).Length,
            Format = Path.GetExtension(path).TrimStart('.').ToUpperInvariant(), Stage = "Header" };
        using var process = Process.GetCurrentProcess();
        long allocations = GC.GetTotalAllocatedBytes(precise: true);
        var reading = Stopwatch.StartNew();
        var analysis = new Stopwatch();
        void Notification(string stage, NotificationEventArgs n)
        {
            var handle = HandleRegex().Match(n.Message);
            var entity = EntityRegex().Match(n.Message);
            result.Notices.Add(new(stage, n.NotificationType.ToString(), n.Message, n.Exception?.ToString(),
                handle.Success ? handle.Groups[1].Value : null, entity.Success ? entity.Groups[1].Value : null));
        }
        try
        {
            using (var stream = File.OpenRead(path)) result.Sha256 = Convert.ToHexString(SHA256.HashData(stream));
            ReadHeader(path, result);
            result.Stage = "Reader";
            using var source = File.OpenRead(path);
            reading.Restart();
            // Version-pinned audit intentionally requests available proxy data.
#pragma warning disable CS0618
            var doc = result.Format == "DWG"
                ? DwgReader.Read(source, new DwgReaderConfiguration { KeepUnknownEntities = true, KeepUnknownNonGraphicalObjects = true, IgnoreProxyGraphics = false },
                    (_, e) => Notification("Reader", e))
                : DxfReader.Read(source, new DxfReaderConfiguration { KeepUnknownEntities = true, KeepUnknownNonGraphicalObjects = true, IgnoreProxyGraphics = false },
                    (_, e) => Notification("Reader", e));
#pragma warning restore CS0618
            reading.Stop();
            result.ReadOk = true;
            result.ReaderVersion = doc.Header.Version.ToString();
            result.InsUnits = (int)doc.Header.InsUnits;
            result.UnitsName = doc.Header.InsUnits.ToString();
            result.Stage = "Analysis";
            analysis.Start();
            ReadDocument(doc, result, probes);
            if (result.Format == "DWG")
            {
                try
                {
                    using var previewStream = File.OpenRead(path);
                    using var reader = new DwgReader(previewStream, (_, e) => Notification("DWG thumbnail", e));
                    var thumbnail = reader.ReadPreview();
                    result.ThumbnailStatus = thumbnail is null ? "No thumbnail reported" : $"{thumbnail.Code}, {thumbnail.RawImage.Length} Bytes";
                    if (thumbnail is not null && thumbnail.RawImage.Length > 0)
                    {
                        result.Thumbnail = id + "-" + thumbnail.Code.ToString().ToLowerInvariant() +
                            (thumbnail.RawImage.AsSpan().StartsWith(new byte[]{137,80,78,71,13,10,26,10}) ? ".png" :
                            thumbnail.RawImage.AsSpan().StartsWith("BM"u8) ? ".bmp" : ".bin");
                        File.WriteAllBytes(Path.Combine(output, result.Thumbnail), thumbnail.RawImage);
                    }
                }
                catch (Exception ex) { result.Notices.Add(new("DWG thumbnail", "Error", ex.Message, ex.ToString())); result.ThumbnailStatus = "Error"; }
            }
            result.Gaps = Report.Gaps(result.Shapes);
            result.Stage = "Complete";
        }
        catch (Exception ex) { result.Error = ex.ToString(); }
        result.ReaderMilliseconds = reading.Elapsed.TotalMilliseconds;
        result.AnalysisMilliseconds = analysis.Elapsed.TotalMilliseconds;
        result.CpuMilliseconds = process.TotalProcessorTime.TotalMilliseconds;
        result.AllocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - allocations;
        result.PeakBytes = process.PeakWorkingSet64;
        return result;
    }

    [GeneratedRegex(@"\b(?:handle|hdl)\s*[:=]?\s*(?:0x)?([0-9A-F]+)\b", RegexOptions.IgnoreCase)]
    private static partial Regex HandleRegex();
    [GeneratedRegex(@"^(?:Could not read\s+)?([A-Za-z][A-Za-z0-9_]+)\s+with handle", RegexOptions.IgnoreCase)]
    private static partial Regex EntityRegex();

    static void ReadHeader(string path, Result result)
    {
        using var stream = File.OpenRead(path);
        Span<byte> lead = stackalloc byte[22];
        int length = stream.ReadAtLeast(lead, lead.Length, throwOnEndOfStream: false);
        if (result.Format == "DWG")
        {
            result.Encoding = "Binary DWG";
            result.SourceVersion = length >= 6 ? Encoding.ASCII.GetString(lead[..6]) : null;
            return;
        }
        if (lead[..length].StartsWith("AutoCAD Binary DXF"u8))
        {
            result.Encoding = "Binary DXF";
            return;
        }
        result.Encoding = "Text DXF";
        stream.Position = 0;
        using var reader = new StreamReader(stream, Encoding.Latin1);
        string? code, value, variable = null;
        while ((code = reader.ReadLine()) != null && (value = reader.ReadLine()) != null)
        {
            code = code.Trim();
            value = value.Trim();
            if (code == "0" && value == "ENDSEC" && result.SourceVersion is not null) break;
            if (code == "9") variable = value;
            else if (variable == "$ACADVER" && code == "1") result.SourceVersion = value;
            else if (variable == "$INSUNITS" && code == "70" && int.TryParse(value, out var units)) result.SourceInsUnits = units;
        }
    }

    static void ReadDocument(CadDocument doc, Result result, bool probes)
    {
        foreach (BlockRecord b in doc.BlockRecords)
        {
            string scope = b.Layout?.Name ?? b.Name;
            result.Blocks.Add(new(b.Name, b.Handle.ToString("X"), P.Of(b.BlockEntity.BasePoint), b.Flags.ToString(),
                b.BlockEntity.XRefPath, b.Entities.Count(), b.Layout?.Name));
            foreach (var entity in b.Entities)
            {
                try { result.Entities.Add(Describe(entity, b.Name)); }
                catch (Exception ex) { result.Notices.Add(new("Inventory", "Error", ex.Message, ex.ToString(), entity.Handle.ToString("X"), entity.GetType().Name, scope)); }
                if (entity is Spline spline && spline.ControlPoints.Count == 0 && spline.FitPoints.Count >= 2)
                    result.FitTrials.Add(TryFit(spline));
            }
            if (ReferenceEquals(b, doc.ModelSpace) || b.Layout is not null || b.Name.StartsWith("*Paper_Space", StringComparison.OrdinalIgnoreCase))
                Expand(b, Affine.Identity, scope, scope, [], result);
        }
        if (probes)
        {
            foreach (var insert in doc.ModelSpace.Entities.OfType<Insert>().Where(i => i.Layer.Name.StartsWith("T_") && i.Block is not null))
                ProbeInsert(insert, result);
            foreach (var spline in doc.ModelSpace.Entities.OfType<Spline>())
            {
                try
                {
                    var points = new[] {0d,.25,.5,.75,1}.Select(t => P.Of(spline.PointOnSpline(t))).ToArray();
                    result.Probes.Add(new(spline.Layer.Name, "Spline.PointOnSpline", null, null, null,
                        [new(spline.Layer.Name, "Model", spline.Handle.ToString("X"), spline.Layer.Name, "SPLINE", 0, false, points[0], points[^1], Samples: points)], ["Spline"]));
                }
                catch (Exception ex) { result.Probes.Add(new(spline.Layer.Name, "Spline.PointOnSpline", null, null, ex.ToString(), [], [])); }
            }
        }
    }

    static FitTrial TryFit(Spline source)
    {
        string handle = source.Handle.ToString("X");
        string parameterization = source.KnotParametrization.ToString();
        try
        {
            var copy = (Spline)source.Clone();
            if (!copy.UpdateFromFitPoints()) return new(handle, parameterization, "false", null, []);
            var samples = copy.PolygonalVertexes(1025).Select(P.Of).ToArray();
            // For a clamped NURBS with positive weights, the first and last control polygon edges give the tangent directions.
            int multiplicity = copy.Degree + 1;
            bool clamped = copy.Knots.Count >= 2 * multiplicity &&
                copy.Knots.Take(multiplicity).All(k => k == copy.Knots[0]) &&
                copy.Knots.TakeLast(multiplicity).All(k => k == copy.Knots[^1]);
            P[][]? tangentPairs = clamped && copy.ControlPoints.Count >= 2 && copy.Weights.All(w => w > 0)
                ? [[P.Of(copy.ControlPoints[0]), P.Of(copy.ControlPoints[1])],
                   [P.Of(copy.ControlPoints[^2]), P.Of(copy.ControlPoints[^1])]]
                : null;
            return samples.All(p=>p.Finite()) ? new(handle, parameterization, "true", null, samples, tangentPairs)
                : new(handle, parameterization, "non-finite", null, []);
        }
        catch (Exception ex) { return new(handle, parameterization, "Exception", ex.ToString(), []); }
    }

    static void Expand(BlockRecord b, Affine frame, string scope, string path, HashSet<ulong> stack, Result result)
    {
        if (stack.Count >= 64 || !stack.Add(b.Handle))
        {
            result.Notices.Add(new("Preview", "Error", "Cyclic or excessively deep block reference", null, b.Handle.ToString("X"), "BLOCK", path));
            return;
        }
        foreach (var e in b.Entities)
        {
            try
            {
                if (e is Insert insert)
                {
                    int rows = Math.Max(1, (int)insert.RowCount), columns = Math.Max(1, (int)insert.ColumnCount);
                    if ((long)rows*columns > 10000) throw new NotSupportedException("MINSERT would create more than 10,000 instances");
                    for (int row = 0; row < rows; row++)
                    for (int column = 0; column < columns; column++)
                    {
                        string next = $"{path}/{e.Handle:X}:{insert.Block?.Name ?? "?"}[{row},{column}]";
                        var m = frame.Then(Affine.ForInsert(insert, row, column));
                        result.Instances.Add(new(next, scope, e.Handle.ToString("X"), insert.Block?.Name, m, m.Determinant(), insert.Rotation,
                            new(insert.XScale, insert.YScale, insert.ZScale), P.Of(insert.InsertPoint), P.Of(insert.Normal), rows, columns, insert.SpatialFilter is not null));
                        if (insert.Block is null || (insert.Block.Flags & (BlockTypeFlags.XRef | BlockTypeFlags.XRefOverlay)) != 0)
                            Note("Block definition missing or external reference left unresolved", next);
                        else
                        {
                            if (insert.SpatialFilter is not null) Note("XCLIP was not applied", next);
                            if (insert.Attributes.Count() > 0) Note($"{insert.Attributes.Count()} ATTRIB entities omitted from preview", next);
                            Expand(insert.Block, m, scope, next, stack, result);
                        }
                    }
                    continue;
                }
                foreach (var sourceShape in Geometry.Read(e, path, scope, msg => Note(msg, path)))
                {
                    var shape = sourceShape.Map(frame);
                    if (!shape.Preview().All(p => p.Finite())) throw new InvalidDataException("Non-finite coordinates");
                    result.Shapes.Add(shape);
                }
            }
            catch (Exception ex) { Note(ex.Message, path, ex is NotSupportedException ? null : ex.ToString()); }

            void Note(string message, string at, string? exception = null) =>
                result.Notices.Add(new("Preview", exception is null ? "Info" : "Error", message, exception, e.Handle.ToString("X"), e.ObjectName, at));
        }
        stack.Remove(b.Handle);
    }

    static Raw Describe(Entity e, string scope)
    {
        var fields = new Dictionary<string, object?>();
        void Set(string key, object? value) => fields[key] = value;
        if (e is IOrientable normalized) Set("normal", P.Of(normalized.Normal));
        switch (e)
        {
            case Line line:
                Set("start", P.Of(line.StartPoint)); Set("end", P.Of(line.EndPoint)); Set("thickness", line.Thickness);
                break;
            case Circle circle:
                Set("center", P.Of(circle.Center)); Set("radius", circle.Radius); Set("thickness", circle.Thickness);
                if (circle is Arc arc) { Set("startAngle", arc.StartAngle); Set("endAngle", arc.EndAngle); }
                break;
            case Ellipse ellipse:
                Set("center", P.Of(ellipse.Center)); Set("major", P.Of(ellipse.MajorAxisEndPoint)); Set("ratio", ellipse.RadiusRatio);
                Set("startParameter", ellipse.StartParameter); Set("endParameter", ellipse.EndParameter);
                break;
            case Spline spline:
                Set("degree", spline.Degree); Set("flags", (int)spline.Flags); Set("control", spline.ControlPoints.Select(P.Of).ToArray());
                Set("fit", spline.FitPoints.Select(P.Of).ToArray()); Set("knots", spline.Knots.ToArray()); Set("weights", spline.Weights.ToArray());
                Set("startTangent", P.Of(spline.StartTangent)); Set("endTangent", P.Of(spline.EndTangent));
                Set("knotParameterization", spline.KnotParametrization.ToString());
                break;
            case Insert ins:
                Set("block", ins.Block?.Name); Set("point", P.Of(ins.InsertPoint)); Set("angle", ins.Rotation);
                Set("scale", new P(ins.XScale,ins.YScale,ins.ZScale)); Set("rows", ins.RowCount); Set("columns", ins.ColumnCount);
                Set("rowSpacing", ins.RowSpacing); Set("columnSpacing", ins.ColumnSpacing);
                Set("attributes", ins.Attributes.Select(a => a.Handle.ToString("X")).ToArray());
                break;
            case Dimension dim:
                Set("measurement", dim.Measurement); Set("text", dim.Text); Set("definitionPoint", P.Of(dim.DefinitionPoint));
                Set("pictureBlock", dim.Block?.Name); Set("flags", (int)dim.Flags);
                break;
            case LwPolyline poly:
                Set("flags", (int)poly.Flags); Set("elevation", poly.Elevation); Set("constantWidth", poly.ConstantWidth);
                Set("points", poly.Vertices.Select(v => new P(v.Location.X,v.Location.Y,0)).ToArray());
                Set("bulges", poly.Vertices.Select(v => v.Bulge).ToArray()); break;
            case Polyline2D poly:
                Set("flags", (int)poly.Flags); Set("elevation", poly.Elevation);
                Set("points", poly.Vertices.Select(v => P.Of(v.Location)).ToArray());
                Set("bulges", poly.Vertices.Select(v => v.Bulge).ToArray()); break;
            case Polyline3D poly:
                Set("flags", (int)poly.Flags); Set("points", poly.Vertices.Select(v => P.Of(v.Location)).ToArray()); break;
        }
        return new(scope, e.Handle.ToString("X"), e.ObjectName, e.GetType().Name, e.Layer?.Name ?? "", e.IsInvisible, e.HasProxyGeometries, fields);
    }

    static void ProbeInsert(Insert insert, Result result)
    {
        var transform = insert.GetTransform();
        void Capture(string method, Func<Entity[]> get, Transform? selected = null)
        {
            var effective = selected ?? transform;
            P Pnt(P p) => P.Of(effective.ApplyTransform(p.ToCad()));
            P zero = Pnt(P.Zero);
            var matrix = new Affine(zero, Pnt(P.XAxis)-zero, Pnt(P.YAxis)-zero, Pnt(P.ZAxis)-zero);
            double product = effective.Matrix.M00*effective.Matrix.M11*effective.Matrix.M22;
            try
            {
                var entities = get();
                var shapes = entities.SelectMany(e => Geometry.Read(e, insert.Layer.Name, "Model", _ => {})).ToArray();
                result.Probes.Add(new(insert.Layer.Name, method, matrix, product, null, shapes, entities.Select(e=>e.ObjectName).ToArray()));
            }
            catch (Exception ex) { result.Probes.Add(new(insert.Layer.Name, method, matrix, product, ex.ToString(), [], [])); }
        }
        Capture("Insert.Explode", () => Explode(insert, 0).ToArray());
        Capture("ApplyTransform", () => insert.Block.Entities.Where(e => e is not Insert).Select(e =>
        {
            var copy = (Entity)e.Clone();
            copy.ApplyTransform(transform);
            return copy;
        }).ToArray());
        bool right90 = insert.Layer.Name is "T_M90" or "T_M90_ORIGIN";
        if (right90 || insert.Layer.Name is "T_M270" or "T_M270_ORIGIN")
        {
            var exact = right90 ? -1d : 1d;
            // Same analytic right-angle transform, with exact zero diagonal entries.
            var m = transform.Matrix;
            m.M00 = m.M11 = 0;
            m.M01 = m.M10 = exact;
            var t = new Transform(m);
            Capture("Arc.ApplyTransform (exact zero diagonal)", () => insert.Block.Entities.OfType<Arc>().Select(e =>
            {
                var copy = (Arc)e.Clone();
                copy.ApplyTransform(t);
                return (Entity)copy;
            }).ToArray(), t);
        }
    }

    static IEnumerable<Entity> Explode(Insert insert, int depth)
    {
        if (depth >= 8) throw new InvalidDataException("Explode probe reached depth limit.");
        foreach (var e in insert.Explode())
            if (e is Insert child)
                foreach (var leaf in Explode(child, depth + 1)) yield return leaf;
            else yield return e;
    }
}
