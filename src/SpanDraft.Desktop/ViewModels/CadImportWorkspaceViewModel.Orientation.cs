using System.Collections.Immutable;
using System.Globalization;
using Avalonia;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.Sections;
using SpanDraft.Engineering;
using SpanDraft.Import;

namespace SpanDraft.Desktop.ViewModels;

/// <summary>
/// Turning and mirroring the drawing. Each drawing space has its own orientation. It only says how the drawing is shown: reading,
/// selection, repairs and additions keep the coordinates of the drawing, so nothing is prepared again and nothing accumulates. The
/// verified section is turned from the section of the drawing as it was read, and that orientation is its basic position.
/// </summary>
public sealed partial class CadImportWorkspaceViewModel
{
    private static readonly ImmutableDictionary<RawBlockId, CadDrawingPose> NoPoses = ImmutableDictionary<RawBlockId, CadDrawingPose>.Empty;
    // Only the spaces that have been turned or mirrored.
    private ImmutableDictionary<RawBlockId, CadDrawingPose> poses = NoPoses;
    // The tool that levelling an edge or measuring has interrupted.
    private CadImportTool interrupted = CadImportTool.Contour;
    // The last result while it still belongs to the inputs, with the section in the orientation of the drawing.
    private (CadMeasuredSection Measured, TimeSpan Elapsed, double Contour, double Connection, CadPreparationApproval? Approval)? current;
    // The source of the section on display, also when it is outdated, the space it was found in and the orientation it is shown in.
    private (ContourSectionDefinition Source, RawBlockId Space, CadOrientation Orientation)? displayed;
    private ContourSectionDefinition? orientedSection;
    // What the last preparation has turned already in the background, usually the way the drawing is still shown.
    private (ContourSectionDefinition Source, CadOrientation Orientation, ContourSectionDefinition? Section)? turnedInBackground;
    private string _angle = "0";

    public ActionCommand TurnLeftCommand { get; private set; } = null!;
    public ActionCommand TurnRightCommand { get; private set; } = null!;
    public ActionCommand MirrorSidewaysCommand { get; private set; } = null!;
    public ActionCommand MirrorUprightCommand { get; private set; } = null!;
    /// <summary>Lets the user pick the straight edge that shall be level.</summary>
    public ActionCommand LevelModeCommand { get; private set; } = null!;
    /// <summary>Lets the user pick the straight edge that shall be upright.</summary>
    public ActionCommand UprightModeCommand { get; private set; } = null!;

    private void CreateOrientationCommands()
    {
        TurnLeftCommand = new ActionCommand(() => Reorient(orientation => orientation.Turn(90)), () => HasDrawing);
        TurnRightCommand = new ActionCommand(() => Reorient(orientation => orientation.Turn(-90)), () => HasDrawing);
        MirrorSidewaysCommand = new ActionCommand(() => Reorient(orientation => orientation.MirrorSideways()), () => HasDrawing);
        MirrorUprightCommand = new ActionCommand(() => Reorient(orientation => orientation.MirrorUpright()), () => HasDrawing);
        LevelModeCommand = new ActionCommand(() => SetMode(CadImportTool.Level), () => HasDrawing);
        UprightModeCommand = new ActionCommand(() => SetMode(CadImportTool.Upright), () => HasDrawing);
    }

    private void RefreshOrientationCommands()
    {
        TurnLeftCommand.Refresh(); TurnRightCommand.Refresh(); MirrorSidewaysCommand.Refresh(); MirrorUprightCommand.Refresh();
        LevelModeCommand.Refresh(); UprightModeCommand.Refresh();
    }

    /// <summary>How the active drawing space is shown.</summary>
    internal CadDrawingPose Pose => ActiveSpace is { } space ? PoseOf(poses, space) : CadDrawingPose.Original;

    /// <summary>The middle of the visible area, in the coordinates in which the drawing is shown. Supplied by the hosting view.</summary>
    internal Func<Point>? VisibleCentre { get; set; }

    private static CadDrawingPose PoseOf(ImmutableDictionary<RawBlockId, CadDrawingPose> all, RawBlockId space) => all.GetValueOrDefault(space, CadDrawingPose.Original);

    private static bool Same(ImmutableDictionary<RawBlockId, CadDrawingPose> first, ImmutableDictionary<RawBlockId, CadDrawingPose> second) =>
        ReferenceEquals(first, second) || first.Keys.Concat(second.Keys).All(space => PoseOf(first, space).ShowsAs(PoseOf(second, space)));

    /// <summary>Shows the active drawing space in another orientation, as one correction. Returns false if that changes nothing.</summary>
    private bool Reorient(Func<CadOrientation, CadOrientation> change)
    {
        if (!HasDrawing || ActiveSpace is not { } space) return false;
        var pose = Pose;
        var orientation = change(pose.Orientation);
        if (orientation == pose.Orientation) return false;
        var (reference, anchor, position) = ReferencePoint(pose);
        Change(history.Add(new(additions, gapDecisions, poses, [], [], false, space)), [], additions, gapDecisions,
            poses.SetItem(space, new(orientation, anchor, position, reference)), [], [], picks);
        return true;
    }

    // The middle of the outer dimensions of the selection, or of the visible area without one. While it is the same as for the last
    // change, its point of the drawing stays the same too: the outer dimensions of a turned section have another middle, and a
    // turn back about that one would leave the drawing in another place.
    private (ImmutableHashSet<ImportEntityId> Reference, Point Anchor, Point Position) ReferencePoint(CadDrawingPose pose)
    {
        if (selected.Count > 0 && SelectionBounds is { } bounds)
        {
            if (pose.Reference.SetEquals(selected)) return (pose.Reference, pose.Anchor, pose.Position);
            var middle = new Point((bounds.MinX + bounds.MaxX) / 2, (bounds.MinY + bounds.MaxY) / 2);
            return ([.. selected], pose.ToDrawing(middle), middle);
        }
        var centre = VisibleCentre?.Invoke() ?? pose.Position;
        return pose.Reference.IsEmpty && pose.Position == centre ? ([], pose.Anchor, centre) : ([], pose.ToDrawing(centre), centre);
    }

    // The drawing is shown in another way. A result that is still valid only gets another orientation.
    private void PosesChanged()
    {
        Notify(nameof(Pose));
        if (current is { Measured: { Section: { } source, Geometry: { Snapshot: { } snapshot } geometry } } run)
        {
            if (verified is not null && Oriented(source, Pose.Orientation) is { } section) ShowSection(section, snapshot, geometry, run.Contour, run.Elapsed);
            else
            {
                MarkSectionOutdated();
                ShowResult(run.Measured, run.Elapsed, run.Contour, run.Connection, run.Approval);
            }
            return;
        }
        if (displayed is { } shown && PoseOf(poses, shown.Space).Orientation is var orientation && orientation != shown.Orientation &&
            Oriented(shown.Source, orientation) is { } earlier)
            ShowGeometry(earlier, shown.Source, shown.Space);
        ShowIndicativeExtent();
    }

    private ContourSectionDefinition? Oriented(ContourSectionDefinition section, CadOrientation orientation) =>
        turnedInBackground is { } known && ReferenceEquals(known.Source, section) && known.Orientation == orientation ? known.Section : TryOrient(section, orientation);

    private static ContourSectionDefinition? TryOrient(ContourSectionDefinition section, CadOrientation orientation)
    {
        try
        {
            return CadSectionOrientation.Orient(section, orientation);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    // Contours that all but touch can meet in the rounding of another orientation. Such a section is refused like any other.
    private CadMeasuredSection Oriented(CadMeasuredSection measured) => measured.Section is not { } source ? measured
        : Oriented(source, Pose.Orientation) is { } section ? measured with { Section = section } : measured with { Section = null, CoreRefusal = Strings.CadImportOrientationRefused };

    private void ShowGeometry(ContourSectionDefinition section, ContourSectionDefinition source, RawBlockId space)
    {
        orientedSection = section;
        displayed = (source, space, PoseOf(poses, space).Orientation);
        SectionPreview = SectionPreviewGeometryResolver.FromSection(section);
        SectionProperties = SectionPropertyPresenter.Present(SectionPropertyModel.Of(section), Options);
    }

    // What was done to the drawing, in words that lead to the same orientation. With several spaces each one is named.
    private IEnumerable<string> OrientationTexts()
    {
        foreach (var space in spaceItems)
        {
            var orientation = PoseOf(poses, space.Id).Orientation;
            if (orientation.IsOriginal) continue;
            bool upright = orientation is { IsMirrored: true, Degrees: 180 };
            var parts = new List<string>();
            if (orientation.IsMirrored) parts.Add(Format(Strings.CadImportEditsMirrored, upright ? Strings.CadImportMirrorUpright : Strings.CadImportMirrorSideways));
            if (orientation.Degrees != 0 && !upright)
            {
                // An edge levelled by less than the digits shown is still named.
                const decimal least = 0.001m;
                decimal degrees = orientation.Degrees >= 180 + least / 2 ? orientation.Degrees - 360 : orientation.Degrees;
                string number = Math.Max(Math.Abs(degrees), least).ToString("0.###", CultureInfo.CurrentCulture);
                parts.Add(Format(Strings.CadImportEditsTurned, (Math.Abs(degrees) < least ? "< " : degrees < 0 ? "−" : "") + number));
            }
            yield return (spaceItems.Count > 1 ? SpaceName(space) + ": " : "") + string.Join(" · ", parts);
        }
    }

    // Any angle -----------------------------------------------------------------------------------------------------

    /// <summary>The angle being entered, in degrees. Positive turns counter-clockwise, as in the segment editor.</summary>
    public string AngleText
    {
        get => _angle;
        set
        {
            if (!Set(ref _angle, value ?? "")) return;
            Notify(nameof(HasAngleError)); Notify(nameof(IsAngleValid));
        }
    }

    public bool IsAngleValid => TryAngle(_angle, out _);
    // An empty field is not wrong, only not complete yet.
    public bool HasAngleError => !IsAngleValid && !string.IsNullOrWhiteSpace(_angle);

    internal void BeginAngle() => AngleText = "0";

    /// <summary>Turns the drawing by the entered angle. Returns false if it is not valid.</summary>
    internal bool ConfirmAngle()
    {
        if (!TryAngle(_angle, out decimal degrees)) return false;
        Reorient(orientation => orientation.Turn(degrees));
        return true;
    }

    // The input conventions are those of all quantities. The shortest decimal number of the value is the one that was entered.
    private static bool TryAngle(string text, out decimal degrees)
    {
        degrees = 0;
        return InputQuantityFormatter.TryParse(text, UnitCatalog.Degree, out double radians) && Math.Abs(radians) <= Math.Tau &&
            decimal.TryParse(InputQuantityFormatter.FormatAngle(radians, CultureInfo.InvariantCulture).Replace(QuantityFormatter.MinusSign, '-'), NumberStyles.Float, CultureInfo.InvariantCulture, out degrees);
    }

    // Levelling an edge ---------------------------------------------------------------------------------------------

    /// <summary>Whether a click in the drawing picks the edge that shall be level or upright.</summary>
    public bool IsAligning => _mode is CadImportTool.Level or CadImportTool.Upright;

    // The tool the user works with. Levelling an edge and measuring only interrupt it.
    private CadImportTool Tool => Interrupts(_mode) ? interrupted : _mode;

    private static bool Interrupts(CadImportTool tool) => tool >= CadImportTool.Level;

    private static bool Draws(CadImportTool tool) => tool is CadImportTool.Line or CadImportTool.Arc;

    // Changes the tool the user works with, also while an edge is being picked.
    private void ChangeTool(CadImportTool tool)
    {
        if (Interrupts(_mode)) interrupted = tool;
        else SetMode(tool);
    }

    /// <summary>The user has picked the edge: the drawing is turned the shorter way, and the earlier tool is active again.</summary>
    internal void Align(CadPreviewCanvas.Stroke edge)
    {
        if (!IsAligning || !edge.IsStraight) return;
        var direction = Pose.Direction(edge.Points[^1] - edge.Points[0]);
        decimal turn = CadOrientation.TurnTo(_mode == CadImportTool.Upright, direction.X, direction.Y);
        SetMode(interrupted);
        Reorient(orientation => orientation.Turn(turn));
    }
}
