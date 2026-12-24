using SpanDraft.Import.Curves;
using SpanDraft.Import.Placement;

namespace SpanDraft.Import.Topology;

internal sealed partial class CandidateRun
{
    private void Select(RawBlockId space)
    {
        var crop = decisions.Crop;
        var frame = crop is null ? null : ProveCrop(space, crop);
        var answered = new HashSet<ImportEntityId>();
        var incomplete = new HashSet<ImportEntityId>();
        foreach (var curve in source.Curves)
        {
            Check();
            if (!curve.UsableForTopology && incomplete.Add(curve.Entity.Id))
                Charge(64);
        }

        foreach (var finding in source.Findings)
        {
            Check();
            if (finding.Issue == CadSourceIssue.UnsupportedSourceEffect && finding.Subject is { } id &&
                incomplete.Add(id))
                Charge(64);
        }

        foreach (var element in source.Elements)
        {
            Check();
            Charge(96);
            var id = element.Entity.Id;
            if (element.Role is CadSourceRole.Auxiliary or CadSourceRole.Container)
            {
                elements.Add(new(id, CadCandidateSelection.Auxiliary, CadCropRelation.NotApplied));
                continue;
            }
            if (element.Role == CadSourceRole.Excluded)
            {
                elements.Add(new(id, CadCandidateSelection.Excluded, CadCropRelation.NotApplied));
                continue;
            }
            if (element.Role is CadSourceRole.Unavailable or CadSourceRole.Unsupported)
            {
                elements.Add(new(id, CadCandidateSelection.Unresolved,
                    crop is null ? CadCropRelation.NotApplied : CadCropRelation.Unknown));
                continue;
            }

            byEntity.TryGetValue(id, out var members);
            bool verified = members is not null && !incomplete.Contains(id) &&
                element.Entity.State != PlacedEntityState.Partial;
            var relation = crop is null ? CadCropRelation.NotApplied : frame is { } basis && verified
                ? Classify(members!, basis, crop) : CadCropRelation.Unknown;
            var selection = CadCandidateSelection.Unresolved;
            if (verified && relation is CadCropRelation.NotApplied or CadCropRelation.Inside)
                selection = CadCandidateSelection.Selected;
            else if (relation == CadCropRelation.Outside)
                selection = CadCandidateSelection.Excluded;
            else if (relation == CadCropRelation.Straddling)
            {
                if (decisions.CropBoundary.TryGetValue(id, out var decision) &&
                    decision is CadClassificationDecision.Include or CadClassificationDecision.Exclude)
                {
                    Charge(64);
                    answered.Add(id);
                    selection = decision == CadClassificationDecision.Include
                        ? CadCandidateSelection.Selected : CadCandidateSelection.Excluded;
                }
                else
                    Report(new(CadCandidateIssue.CropBoundaryRequired, id));
            }
            else if (relation == CadCropRelation.Unknown && (frame is not null || !verified))
                Report(new(CadCandidateIssue.CropUnknown, id));

            if (selection == CadCandidateSelection.Selected)
                selected.AddRange(members!);
            elements.Add(new(id, selection, relation));
        }

        Charge(128L * decisions.CropBoundary.Count);
        foreach (var id in decisions.CropBoundary.Keys.Order(SourceOrder))
        {
            Check();
            if (!answered.Contains(id))
                Report(new(instances.ContainsKey(id) ? CadCandidateIssue.InvalidCropDecision :
                    CadCandidateIssue.StaleCropDecision, id));
        }
    }

    private Planarity.ProvedFrame? ProveCrop(RawBlockId space, CadCropRectangle crop)
    {
        if (crop.Space != space || !double.IsFinite(crop.Minimum.X) || !double.IsFinite(crop.Minimum.Y) ||
            !double.IsFinite(crop.Maximum.X) || !double.IsFinite(crop.Maximum.Y) ||
            crop.Minimum.X >= crop.Maximum.X || crop.Minimum.Y >= crop.Maximum.Y)
        {
            Report(new(CadCandidateIssue.InvalidCrop));
            return null;
        }

        var witnesses = new List<Planarity.Witness>(3);
        foreach (var anchor in (ReadOnlySpan<CadCropAnchor>)[crop.First, crop.Second, crop.Third])
        {
            Check();
            if (!curves.TryGetValue(anchor.Curve, out var curve))
            {
                Report(new(Exists(anchor.Curve) ? CadCandidateIssue.CropAnchorOutsideSelection :
                    CadCandidateIssue.StaleCropAnchor, anchor.Curve));
                continue;
            }
            var point = anchor.Role switch
            {
                CadCropPointRole.Start when !curve.Source.IsClosed => curve.Start,
                CadCropPointRole.End when !curve.Source.IsClosed => curve.End,
                CadCropPointRole.ConicCenter when curve.Analytic is PlacedConic conic => conic.Shape.Center,
                CadCropPointRole.ConicUPoint when curve.Analytic is PlacedConic conic => conic.Shape.Center + conic.Shape.U,
                CadCropPointRole.ConicVPoint when curve.Analytic is PlacedConic conic => conic.Shape.Center + conic.Shape.V,
                CadCropPointRole.SplineControlPoint when curve.Spline is { } spline &&
                    anchor.ControlIndex >= 0 && anchor.ControlIndex < spline.ControlCount => curve.Control(anchor.ControlIndex),
                _ => null,
            };
            if (point is not { IsFinite: true } valid)
                Report(new(CadCandidateIssue.InvalidCrop, anchor.Curve));
            else
                witnesses.Add(new(valid, anchor.Curve));
        }
        if (witnesses.Count != 3)
            return null;

        var (status, frame, evidence) = Planarity.Prove(witnesses, Check);
        cropPlane = new(status, frame?.Frame, evidence);
        if (frame is null)
            Report(new(CadCandidateIssue.CropPlaneRefused, evidence?.Curve));
        return frame;
    }

    private readonly record struct Interval(double Min, double Max)
    {
        internal static Interval Enclose(Bounded value) => value.Error == 0 ? new(value.Value, value.Value) :
            new(Math.BitDecrement(value.Value - value.Error), Math.BitIncrement(value.Value + value.Error));

        internal Interval Union(Interval other) => new(Math.Min(Min, other.Min), Math.Max(Max, other.Max));
        internal Interval Intersect(Interval other) => new(Math.Max(Min, other.Min), Math.Min(Max, other.Max));
        internal Interval Widen(double error) => error == 0 ? this :
            new(Math.BitDecrement(Min - error), Math.BitIncrement(Max + error));
        internal bool IsFinite => double.IsFinite(Min) && double.IsFinite(Max) && Min <= Max;
    }

    private readonly record struct Box(Interval X, Interval Y, Interval Z)
    {
        internal static Box Enclose(BoundedVector p) => new(Interval.Enclose(p.X), Interval.Enclose(p.Y), Interval.Enclose(p.Z));
        internal Box Union(Box b) => new(X.Union(b.X), Y.Union(b.Y), Z.Union(b.Z));
        internal bool IsFinite => X.IsFinite && Y.IsFinite && Z.IsFinite;
        // Elevation alone cannot exclude a possible hole. A conflicting plane in the footprint remains evidence.
        internal bool FootprintSeparate(Box other) => X.Max < other.X.Min || other.X.Max < X.Min ||
            Y.Max < other.Y.Min || other.Y.Max < Y.Min;
        internal bool Outside(CadCropRectangle crop) => Z.Min > 0 || Z.Max < 0 ||
            X.Min > crop.Maximum.X || X.Max < crop.Minimum.X || Y.Min > crop.Maximum.Y || Y.Max < crop.Minimum.Y;
        internal bool WithinFootprint(CadCropRectangle crop) => X.Min >= crop.Minimum.X && X.Max <= crop.Maximum.X &&
            Y.Min >= crop.Minimum.Y && Y.Max <= crop.Maximum.Y;
    }

    private CadCropRelation Classify(List<CurveView> members, Planarity.ProvedFrame frame, CadCropRectangle crop)
    {
        bool allIn = true, allOut = true, hasIn = false, hasOut = false;
        foreach (var curve in members)
        {
            Check();
            var bounds = Bounds(curve, frame);
            if (!bounds.IsFinite)
                return CadCropRelation.Unknown;
            bool outside = bounds.Outside(crop);
            bool planar = InCropPlane(curve, frame);
            bool inside = planar && bounds.WithinFootprint(crop);
            allIn &= inside;
            allOut &= outside;
            hasIn |= inside;
            hasOut |= outside;
            if (!inside && !outside)
            {
                if (curve.Start is { } start)
                    Test(start);
                if (curve.End is { } end)
                    Test(end);
                if (curve.Analytic is PlacedConic conic)
                {
                    // These points can witness a crossing; only the full interval bounds prove containment.
                    for (int i = 1; i < 8 && !(hasIn && hasOut); i++)
                        Test(At(conic.Shape, i * .125));
                }
                else if (curve.Analytic is PlacedLine && curve.Start is { } a && curve.End is { } b)
                {
                    var first = frame.Position(a);
                    var last = frame.Position(b);
                    if (planar)
                        hasIn |= ClipLine(first, last, crop) == true;
                    else
                    {
                        var fa = Interval.Enclose(first.Z);
                        var fb = Interval.Enclose(last.Z);
                        if (fa.Min > 0 && fb.Max < 0 || fa.Max < 0 && fb.Min > 0)
                        {
                            var crossing = first + (last - first) * (first.Z / (first.Z - last.Z));
                            hasIn |= Box.Enclose(crossing).WithinFootprint(crop);
                        }
                    }
                }
                else if (curve.Spline is { } spline)
                {
                    double middle = spline.Start * .5 + spline.End * .5;
                    if (middle > spline.Start && middle < spline.End)
                        try { Test(spline.Evaluate(middle, curve.Source.Entity.Placement)); }
                        catch (CurveRefusal) { /* The proved hull still supplies the conservative bound. */ }
                }
            }

            void Test(BoundedVector point)
            {
                var bound = Box.Enclose(frame.Position(point));
                if (!bound.IsFinite)
                    return;
                hasIn |= (planar || bound.Z is { Min: 0, Max: 0 }) && bound.WithinFootprint(crop);
                hasOut |= bound.Outside(crop);
            }
        }
        return allIn ? CadCropRelation.Inside : allOut ? CadCropRelation.Outside :
            hasIn && hasOut ? CadCropRelation.Straddling : CadCropRelation.Unknown;
    }

    private bool InCropPlane(CurveView curve, Planarity.ProvedFrame frame)
    {
        bool Accept(BoundedVector point)
        {
            var local = frame.Position(point);
            return local.IsFinite && local.Z.MayBeZero && Conics.IsPrecise(local.Z.Error, local.Magnitude);
        }

        if (curve.Start is { } start && !Accept(start) || curve.End is { } end && !Accept(end))
            return false;
        if (curve.Analytic is PlacedConic conic)
            return conic.Shape.PlaneWitnesses.All(Accept);
        if (curve.Spline is { } spline)
            for (int i = 0; i < spline.ControlCount; i++)
            {
                Check();
                if (!Accept(curve.Control(i)))
                    return false;
            }
        return true;
    }

    private Box Bounds(CurveView curve, Planarity.ProvedFrame frame, bool repaired = false)
    {
        if (curve.Analytic is PlacedLine)
        {
            var a = repaired ? endpoints[new(curve.Id, ImportEndpoint.Start)] : curve.Start!.Value;
            var b = repaired ? endpoints[new(curve.Id, ImportEndpoint.End)] : curve.End!.Value;
            return Box.Enclose(frame.Position(a)).Union(Box.Enclose(frame.Position(b)));
        }
        if (curve.Analytic is PlacedConic conic)
        {
            var shape = conic.Shape;
            var c = frame.Position(shape.Center);
            var u = frame.BasisComponents(shape.U);
            var v = frame.BasisComponents(shape.V);
            var full = new Box(Full(c.X, u.X, v.X), Full(c.Y, u.Y, v.Y), Full(c.Z, u.Z, v.Z));
            if (shape.IsClosed || repaired && movedCurves.Contains(curve.Id))
                return full;

            var start = frame.Position(At(shape, 0));
            var mid = frame.Position(At(shape, .5));
            var end = frame.Position(At(shape, 1));
            var width = Interval.Enclose(shape.SweepBounds.ScaleB(-1));
            double halfSweep = Math.Max(Math.Abs(width.Min), Math.Abs(width.Max));
            double factor = Bounded.Multiply(Bounded.Multiply(halfSweep, halfSweep), .125);
            return new(full.X.Intersect(Arc(start.X, mid.X, end.X, u.X, v.X, factor)),
                full.Y.Intersect(Arc(start.Y, mid.Y, end.Y, u.Y, v.Y, factor)),
                full.Z.Intersect(Arc(start.Z, mid.Z, end.Z, u.Z, v.Z, factor)));
        }
        var box = Box.Enclose(frame.Position(curve.Control(0)));
        for (int i = 1; i < curve.Spline!.ControlCount; i++)
        {
            Check();
            box = box.Union(Box.Enclose(frame.Position(curve.Control(i))));
        }
        return box;

        static Interval Full(Bounded center, Bounded u, Bounded v)
        {
            var amplitudes = new BoundedVector(u, v, 0).Length();
            return Interval.Enclose(center).Widen(Bounded.Add(amplitudes.Value, amplitudes.Error));
        }

        // Both half intervals have interpolation error at most M * width² / 8.
        static Interval Arc(Bounded start, Bounded mid, Bounded end, Bounded u, Bounded v, double factor)
        {
            double m = Bounded.Add(Bounded.Add(Math.Abs(u.Value), u.Error), Bounded.Add(Math.Abs(v.Value), v.Error));
            return Interval.Enclose(start).Union(Interval.Enclose(mid)).Union(Interval.Enclose(end))
                .Widen(Bounded.Multiply(m, factor));
        }
    }

    private static BoundedVector At(ConicShape shape, double fraction)
    {
        Bounded angle = shape.StartParameter + shape.SweepBounds * fraction;
        if (Math.Abs(angle.Value) > Trigonometry.MaximumAngle)
            angle -= angle.Value > 0 ? Trigonometry.FullTurn : -Trigonometry.FullTurn;
        var (sine, cosine) = Trigonometry.SinCos(angle.Value);
        return shape.Center + shape.U * cosine.Widen(angle.Error) + shape.V * sine.Widen(angle.Error);
    }

    // Bound a representative point within the clipped parameter interval. Boundary-uncertain cases stay unresolved.
    private static bool? ClipLine(BoundedVector a, BoundedVector b, CadCropRectangle crop)
    {
        var delta = b - a;
        double lo = 0, hi = 1;
        if (!Axis(a.X, delta.X, crop.Minimum.X, crop.Maximum.X) ||
            !Axis(a.Y, delta.Y, crop.Minimum.Y, crop.Maximum.Y))
            return null;
        return Box.Enclose(a + delta * (lo * .5 + hi * .5)).WithinFootprint(crop);

        bool Axis(Bounded p, Bounded d, double min, double max)
        {
            if (d.MayBeZero)
            {
                var range = Interval.Enclose(p).Union(Interval.Enclose(p + d));
                return range.Min >= min && range.Max <= max;
            }
            var first = Interval.Enclose(((Bounded)min - p) / d);
            var second = Interval.Enclose(((Bounded)max - p) / d);
            lo = Math.Max(lo, d.Value > 0 ? first.Max : second.Max);
            hi = Math.Min(hi, d.Value > 0 ? second.Min : first.Min);
            return lo <= hi;
        }
    }
}
