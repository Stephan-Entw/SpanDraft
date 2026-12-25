using System.Collections.Immutable;
using Avalonia;
using SpanDraft.Import;

namespace SpanDraft.Desktop;

/// <summary>
/// How one drawing space is shown: its orientation, and one point of the drawing with the position it is shown at. The
/// drawing itself is never changed, and everything that is selected, drawn or marked keeps its drawing coordinates.
/// </summary>
/// <param name="Orientation">The turn and the mirroring against the file.</param>
/// <param name="Anchor">The reference point of the last change, in the coordinates of the drawing.</param>
/// <param name="Position">Where the reference point is shown. The two are kept instead of a displacement, so that further
/// changes about the same point leave it exactly there.</param>
/// <param name="Reference">The selection whose middle the reference point was, or empty for the middle of the view.</param>
internal sealed record CadDrawingPose(CadOrientation Orientation, Point Anchor, Point Position, ImmutableHashSet<ImportEntityId> Reference)
{
    /// <summary>The drawing as it is in the file.</summary>
    internal static CadDrawingPose Original { get; } = new(CadOrientation.Original, default, default, []);

    internal bool IsOriginal { get; } = Orientation.IsOriginal && Anchor == Position;

    internal Point ToShown(Point drawing) => IsOriginal ? drawing : Position + Direction(drawing - Anchor);

    internal Point ToDrawing(Point shown)
    {
        if (IsOriginal) return shown;
        var (x, y) = Orientation.Invert(shown.X - Position.X, shown.Y - Position.Y);
        return new(Anchor.X + x, Anchor.Y + y);
    }

    /// <summary>The direction in which a direction of the drawing is shown.</summary>
    internal Vector Direction(Vector drawing)
    {
        var (x, y) = Orientation.Apply(drawing.X, drawing.Y);
        return new(x, y);
    }

    /// <summary>Whether both show the drawing in the same way, whatever their reference points are.</summary>
    internal bool ShowsAs(CadDrawingPose other) => Orientation == other.Orientation && (IsOriginal && other.IsOriginal || Anchor == other.Anchor && Position == other.Position);

    /// <summary>
    /// The extent of a curve as it is shown, or null without a finite point. Lines and approximations reach it at their points,
    /// an ellipse or a circle also at the two extremes of each direction that lie on it.
    /// </summary>
    internal CadPreviewCanvas.PreviewBounds? BoundsOf(CadPreviewCanvas.Stroke stroke)
    {
        CadPreviewCanvas.PreviewBounds? extent = null;
        if (stroke.Conic is not { } conic)
        {
            foreach (var point in stroke.Points) Add(ToShown(point));
            return extent;
        }
        Add(ToShown(stroke.Points[0]));
        Add(ToShown(stroke.Points[^1]));
        Vector u = Direction(new(conic.U.X, conic.U.Y)), v = Direction(new(conic.V.X, conic.V.Y));
        var center = ToShown(new(conic.Center.X, conic.Center.Y));
        foreach (double first in new[] { Math.Atan2(v.X, u.X), Math.Atan2(v.Y, u.Y) })
            foreach (double parameter in new[] { first, first + Math.PI })
            {
                double along = (parameter - conic.StartParameter) * Math.Sign(conic.Sweep) % Math.Tau;
                if ((along < 0 ? along + Math.Tau : along) > Math.Abs(conic.Sweep) && !conic.IsClosed) continue;
                var (sine, cosine) = Math.SinCos(parameter);
                Add(center + u * cosine + v * sine);
            }
        return extent;

        void Add(Point point)
        {
            if (!double.IsFinite(point.X) || !double.IsFinite(point.Y)) return;
            var bound = new CadPreviewCanvas.PreviewBounds(point.X, point.Y, point.X, point.Y);
            extent = extent?.Union(bound) ?? bound;
        }
    }
}
