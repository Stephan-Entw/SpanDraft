using System.Security.Cryptography;
using System.Text.Json;
using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Objects;
using SpanDraft.Import;

internal static class ReaderEvidence
{
    // The full output may contain private handles, names and messages.
    internal static void Run(string input, string output)
    {
        Directory.CreateDirectory(output);
        foreach (var path in Directory.EnumerateFiles(input).Where(p =>
                     Path.GetExtension(p).Equals(".dxf", StringComparison.OrdinalIgnoreCase) ||
                     Path.GetExtension(p).Equals(".dwg", StringComparison.OrdinalIgnoreCase)).Order())
        {
            var bytes = File.ReadAllBytes(path);
            bool dwg = Path.GetExtension(path).Equals(".dwg", StringComparison.OrdinalIgnoreCase);
            string encoding = dwg ? "DWG" : bytes.AsSpan().StartsWith("AutoCAD Binary DXF"u8) ? "binary DXF" : "ASCII DXF";
            var events = new List<object>();
            var graph = new Dictionary<ulong, object>();
            using var stream = new MemoryStream(bytes, writable: false);
            string? failure = null;
            try
            {
                var doc = dwg ? Dwg(stream, Observe) : Dxf(stream, Observe);
                Visit(doc.RootDictionary);
                foreach (var style in doc.TextStyles)
                    Visit(style);
                foreach (var block in doc.BlockRecords)
                {
                    Visit(block);
                    foreach (var entity in block.Entities)
                        Visit(entity);
                }
                // Known independently decoded handles from the historical
                // XRecord-to-SUN observation, never from parsing a notice.
                if (Path.GetFileName(path) == "Zwei Viereckprofile.dwg")
                    foreach (ulong hint in new ulong[] { 105, 175 })
                        if (doc.TryGetCadObject<CadObject>(hint, out var item))
                            Visit(item);

                void Visit(CadObject? item)
                {
                    if (item is null || graph.ContainsKey(item.Handle))
                        return;
                    var entries = item is CadDictionary dictionary
                        ? dictionary.EntryNames.ToDictionary(key => key, key =>
                            dictionary.TryGetEntry<NonGraphicalObject>(key, out var value) ? value.Handle : (ulong?)null)
                        : null;
                    var insert = item as Insert;
                    var xrecord = item as XRecord;
                    graph.Add(item.Handle, new
                    {
                        item.Handle, Type = item.GetType().Name, item.ObjectName,
                        Owner = (item.Owner as CadObject)?.Handle, Extension = item.XDictionary?.Handle,
                        Reactors = item.Reactors.Select(r => r.Handle), Entries = entries,
                        Block = insert?.Block?.Handle, Filter = insert?.SpatialFilter?.Handle,
                        BlockName = (item as ACadSharp.Tables.BlockRecord)?.Name,
                        References = xrecord?.Entries.Where(e => e.HasLinkedObject)
                            .Select(e => new { e.Code, Target = e.GetReference()?.Handle }),
                        UnknownMembers = item is UnknownNonGraphicalObject unknown
                            ? unknown.GetType().GetProperties().Where(p => p.DeclaringType == unknown.GetType()).Select(p => p.Name)
                            : null,
                    });
                    Visit(item.XDictionary);
                    if (entries is not null)
                        foreach (var handle in entries.Values)
                            if (handle is { } id && doc.TryGetCadObject<CadObject>(id, out var child))
                                Visit(child);
                }
            }
            catch (Exception ex) when (ex is IOException or FormatException or ACadSharp.Exceptions.DwgException
                                       or ACadSharp.Exceptions.DxfException or ACadSharp.Exceptions.CadNotSupportedException)
            {
                failure = ex.GetType().Name;
            }
            var product = CadReaders.CreateDefault().Read(new MemoryStream(bytes, writable: false), dwg ? CadFormat.Dwg : CadFormat.Dxf);
            object? isolatedControl = null;
            if (Path.GetFileName(path).StartsWith("reader-", StringComparison.Ordinal) && product.Document is { } raw)
            {
                var model = raw.Blocks.Single(b => b.Kind == RawBlockKind.ModelSpace).Id;
                var isolated = raw with
                {
                    Diagnostics = [.. raw.Diagnostics.Where(d => !(d.Code == CadDiagnosticCode.ReaderNotice &&
                        d.ReaderMessage?.Contains("ACDBDETAILVIEWSTYLE", StringComparison.Ordinal) == true))],
                };
                var session = CadImportSession.Create(isolated, new CadImportParameters(0.00001));
                var trial = CadSectionImport.Derive(session, new(model) { Scale = new(model, 0.001) });
                isolatedControl = new
                {
                    Status = trial.Status.ToString(),
                    Source = trial.Candidate?.Source?.Findings.Select(d => d.Issue.ToString()),
                    Candidate = trial.Candidate?.Findings.Select(d => d.Issue.ToString()),
                    Segments = trial.Snapshot?.Outer.Segments.Length,
                };
            }
            File.WriteAllText(Path.Combine(output, Path.GetFileName(path) + ".json"), JsonSerializer.Serialize(new
            {
                Encoding = encoding, Sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), Failure = failure,
                EventMembers = typeof(NotificationEventArgs).GetProperties().Select(p => new { p.Name, Type = p.PropertyType.Name }),
                Events = events, Objects = graph.Values, ProductRead = product.Status.ToString(), IsolatedControl = isolatedControl,
                ProductDiagnostics = product.Diagnostics.Where(d => d.Impact != CadImpact.None)
                    .Select(d => new { Code = d.Code.ToString(), Impact = d.Impact.ToString(), d.Scope, d.Description }),
            }));

            void Observe(object sender, NotificationEventArgs args) => events.Add(new
            {
                Sender = sender.GetType().Name, IsSubject = sender is CadObject,
                Type = args.NotificationType.ToString(), args.Message, Exception = args.Exception?.GetType().Name,
            });
        }
    }

    private static CadDocument Dxf(Stream input, NotificationEventHandler observe)
    {
        using var reader = new DxfReader(input, observe);
        reader.Configuration = new() { KeepUnknownEntities = true, KeepUnknownNonGraphicalObjects = true };
        return reader.Read();
    }

    private static CadDocument Dwg(Stream input, NotificationEventHandler observe)
    {
        using var reader = new DwgReader(input, observe);
        reader.Configuration = new() { KeepUnknownEntities = true, KeepUnknownNonGraphicalObjects = true, ReadSummaryInfo = false };
        return reader.Read();
    }
}
