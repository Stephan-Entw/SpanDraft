using System.Text.Json;
using SpanDraft.Import;
using SpanDraft.Import.Curves;
using SpanDraft.Import.Placement;

if (args is not [var inputs, var output])
    throw new ArgumentException("Expected private Inventor input and private kernel output directories.");
Directory.CreateDirectory(output);
foreach (var path in Directory.EnumerateFiles(inputs).Where(p =>
             Path.GetFileName(p).StartsWith("C1 ") || Path.GetFileName(p).StartsWith("C2 ")))
{
    bool dwg = Path.GetExtension(path) == ".dwg";
    var doc = CadReaders.CreateDefault().Read(File.OpenRead(path), dwg ? CadFormat.Dwg : CadFormat.Dxf).Document
        ?? throw new InvalidOperationException("No drawing inventory.");
    var placement = CadPlacement.Place(doc);
    var outputCurves = new List<object>();
    foreach (var e in placement.Entities.Where(e => e.Id.Path.IsEmpty && e.Source.Origin.Handle.Value is 0x16F or 0x170))
    {
        if (e.Source.Geometry is RawSpline raw)
        {
            var (spline, _, _) = SplineDefinition.PlaceSource(raw, e.Placement, () => { });
            var spans = new List<object>();
            for (int i = spline.Degree; i < spline.ControlCount; ++i)
            {
                if (spline.Knot(i) == spline.Knot(i + 1))
                    continue;
                var span = spline.Bezier(i);
                var (left, right) = Halves(span);
                spans.Add(new { Full = Points(span), Left = Points(left), Right = Points(right) });
            }
            outputCurves.Add(new { Handle = e.Source.Origin.Handle.Value, Spans = spans });

            object[] Points(HomogeneousPoint[] points) => points.Select(p =>
                (object)Bounds(SplineDefinition.Place(p, e.Placement))).ToArray();
        }
        else
        {
            var conic = placement.Curves.OfType<PlacedConic>().Single(c => c.Entity == e);
            outputCurves.Add(new
            {
                Handle = e.Source.Origin.Handle.Value, conic.IsClosed,
                Center = Bounds(conic.Shape.Center), U = Bounds(conic.Shape.U), V = Bounds(conic.Shape.V),
            });
        }
    }
    File.WriteAllText(Path.Combine(output, Path.GetFileName(path) + ".json"), JsonSerializer.Serialize(outputCurves));
}

static object[] Bounds(BoundedVector value) => [One(value.X), One(value.Y), One(value.Z)];
static object One(Bounded component) => new { component.Value, component.Error };

// The product's Split method is private to the curve derivation run.
// Exercise the exact same bounded blend primitive and dyadic split fraction.
static (HomogeneousPoint[] Left, HomogeneousPoint[] Right) Halves(HomogeneousPoint[] work)
{
    work = (HomogeneousPoint[])work.Clone();
    var left = new HomogeneousPoint[work.Length];
    var right = new HomogeneousPoint[work.Length];
    left[0] = work[0];
    right[^1] = work[^1];
    for (int row = 1; row < work.Length; ++row)
    {
        int remaining = work.Length - row;
        for (int i = 0; i < remaining; ++i)
            work[i] = HomogeneousPoint.Blend(work[i], work[i + 1], 0.5);
        left[row] = work[0];
        right[remaining - 1] = work[remaining - 1];
    }
    return (left, right);
}
