using SpanDraft.Core.Beams;
using SpanDraft.Desktop.Sections;
using System.Globalization;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Reporting.Notation;

namespace SpanDraft.Desktop.State;

public interface ISegmentRow
{
    Guid Id { get; }
    string RowTitle { get; }
    string RowRange { get; }
    string Description { get; }
    SectionEditorType SectionType { get; }
    SectionPreviewGeometry? Profile { get; }
    double IconRotation { get; }
    bool IsSelected { get; }
    SetupSegmentCard? Draft { get; }
}

/// <summary>One beam segment of the overview: its range in the display length unit, section, material and bending axis.</summary>
public sealed record ProjectOverviewSegment(int Number, string Range, string Section, string Material, string Axis) : ISegmentRow
{
    public string RowTitle => Title;
    public string RowRange => Range;
    public bool IsSelected => false;
    public SetupSegmentCard? Draft => null;
    public SectionEditorType SectionType { get; init; }
    public SectionPreviewGeometry? Profile { get; init; }
    public double IconRotation { get; init; }
    /// <summary>"Abschnitt n", the heading of the segment's block.</summary>
    public Guid Id { get; init; }
    public string Title => SegmentLabels.Title(Number);

    /// <summary>The heading of the segment's row: its title and its range.</summary>

    /// <summary>The section and material as one description that may wrap but is never shortened.</summary>
    public string Description => SegmentLabels.Description(Section, Material)
        + (Installation is { } angle ? " · " + angle : "");
    public string? Installation { get; init; }
}

public sealed record ProjectOverviewSegmentAssessment(string? Heading, bool IsGoverning, string Stress, string SafetyFactor,
    bool HasStressBound, bool HasSafetyBound)
{
    public bool HasHeading => Heading is not null;
    public string? StressToolTip => HasStressBound ? Strings.OverviewStressBound : null;
    public string? SafetyToolTip => HasSafetyBound ? Strings.OverviewSafetyBound : null;
}

public sealed record ProjectOverviewItem(Guid Id, string Name, string Type, string Value, string Position)
{
    /// <summary>The position with its unit, for the model panel's lists.</summary>
    public string Located { get; init; } = "";
    /// <summary>The whole row in words, for screen readers: name, type or value, and position with their units.</summary>
    public string Spoken { get; init; } = "";
    /// <summary>Secondary lines below the one-line type, such as the stiffnesses of a spring.</summary>
    public IReadOnlyList<string> Details { get; init; } = [];
    public bool HasDetails => Details.Count > 0;
    /// <summary>
    /// The optional note of the user-defined entity, shown only on demand (tooltip, accessibility help), never as a row
    /// of its own and never part of <see cref="Description"/>. Derived rows such as self-weight have none.
    /// </summary>
    public string? Note { get; init; }
    /// <summary>Type and details as one multi-line cell, for outputs without a separate detail row.</summary>
    public string Description => string.Join("\n", Details.Prepend(Type));
}
/// <summary>
/// The rotations on both sides of a moment release and the shear force it transmits, in the display units. The shear is
/// one value, or the left and the right one separated by a slash where a load or a support at the release makes it jump.
/// </summary>
public sealed record ProjectOverviewReleaseResult(Guid Id, string Name, string RotationLeft, string RotationRight, string Shear);

/// <summary>
/// One reaction row per support station. <see cref="Id"/> identifies the row's single support; a row
/// shared by several supports at one station represents no single editable entity and has none.
/// </summary>
public sealed record ProjectOverviewReaction(Guid? Id, string Name, string Rx, string Ry, string Moment, string Rz = "", string My = "", string Mz = "")
{
    public bool IsEditable => Id is not null;
}

/// <summary>Read-only display projection of a committed document and its current analysis.</summary>
public sealed class ProjectOverviewState
{
    private ProjectOverviewState(EditorDocument document, AnalysisPresentationState analysis)
    {
        Analysis = analysis;
        SegmentAssessments = Array.AsReadOnly(analysis.Result?.Engineering.SegmentAssessments
            .OrderBy(assessment => assessment.SegmentIndex)
            .Select(assessment => analysis.FormatAssessment(assessment, document.Segments.Count > 1)).ToArray() ?? []);
        if (analysis.Result?.Engineering is { } engineering)
        {
            // Engineering indices address the complete, position-ordered assessment collection.
            bool stressFree = engineering.SegmentAssessments.All(a =>
                a.InstalledStress?.IsZeroStressProven ?? a.MaximumBendingStress.Pascals == 0);
            int primaryIndex = engineering.GoverningSegmentIndex;
            PrimaryAssessment = SegmentAssessments[primaryIndex];
            ShowGoverningSegment = SegmentAssessments.Count > 1 && !stressFree;
            if (SegmentAssessments.Count > 1)
                AdditionalAssessments = stressFree ? SegmentAssessments : Array.AsReadOnly(SegmentAssessments
                    .Where((_, index) => index != primaryIndex).ToArray());
        }
        IsInstalled = document.BendingMode == BendingMode.InstalledGeometry;
        Segments = Array.AsReadOnly(document.Segments.Select((segment, index) =>
        {
            var (start, end) = document.SegmentRange(index);
            return new ProjectOverviewSegment(index + 1, Position(start) + "…" + Position(end) + "\u00A0" + LengthUnit,
                SegmentLabels.SectionName(segment, analysis.Options),
                MaterialDisplay.Format(segment.Material),
                // Installed geometry has no planar axis; no substitute axis is shown.
                segment.Bending is SegmentBending.PlanarAxis planar ? planar.Axis.ToString().ToLowerInvariant() : "—")
            {
                Id = segment.Id,
                SectionType = ProjectSetupViewModel.SectionTypeOf(segment.Section),
                Profile = SetupSegmentCard.Preview(segment.Section, ProjectSetupViewModel.SectionTypeOf(segment.Section)),
                IconRotation = segment.Bending is SegmentBending.InstalledGeometry rotation ? -rotation.Installation.Radians * 180 / Math.PI : 0,
                Installation = segment.Bending is SegmentBending.InstalledGeometry installed
                    ? QuantityFormatter.FormatInstallationAngle(installed.Installation.Radians, analysis.Options) : null
            };
        }).ToArray());
        // The single-segment summary; a beam of several segments is described by Segments only.
        Section = Segments.Count == 1 ? Segments[0].Section
            + (Segments[0].Installation is { } angle ? " · " + angle : "") : "";
        Material = Segments.Count == 1 ? Segments[0].Material : "";
        string lengthUnit = LengthUnit;
        Length = string.Format(CultureInfo.CurrentUICulture, Strings.OverviewLength, Position(document.Length), lengthUnit);
        LengthValue = Position(document.Length) + " " + lengthUnit;
        Supports = Array.AsReadOnly(document.Supports.Select(s => new ProjectOverviewItem(s.Id, s.Name,
            SupportTypeName(s), "", Position(s.Position)) { Details = s.Spring is { } spring && s.Type == SupportType.Spring ? SpringDetails(spring) : [], Note = s.Note }).ToArray());
        MomentReleases = Array.AsReadOnly(document.MomentReleases.Select(r => new ProjectOverviewItem(r.Id, r.Name,
            Strings.MomentRelease, "", Position(r.Position)) { Note = r.Note }).ToArray());
        IReadOnlyList<ProjectOverviewItem> PointLoads(PointLoadKind kind) => Array.AsReadOnly(document.Loads
            .Where(l => l.Kind == kind).Select(l =>
            {
                var unit = analysis.Options.Profile[kind == PointLoadKind.Force ? QuantityKind.TransverseForce : QuantityKind.Moment];
                return new ProjectOverviewItem(l.Id, l.Name, kind == PointLoadKind.Force ? "F" : "M",
                    QuantityFormatter.FormatInput(l.Value, unit, analysis.Options), Position(l.Position)) { Note = l.Note };
            }).ToArray());
        Forces = PointLoads(PointLoadKind.Force);
        Moments = PointLoads(PointLoadKind.Moment);
        // A self-weight intensity is calculated from area and density; a user load's intensity is given.
        string Intensity(double startIntensity, double endIntensity, bool calculated)
        {
            var unit = analysis.Options.Profile[QuantityKind.DistributedLoad];
            if (calculated)
                return QuantityFormatter.FormatResult(startIntensity, QuantityKind.DistributedLoad, analysis.Options);
            // A linear load shows both ends as "q₁ … q₂" with the unit once; a line break may only follow the ellipsis.
            return startIntensity == endIntensity
                ? QuantityFormatter.FormatInput(startIntensity, unit, analysis.Options)
                : QuantityFormatter.FormatInputNumber(startIntensity, unit, analysis.Options) + " … "
                    + QuantityFormatter.FormatInput(endIntensity, unit, analysis.Options).Replace(' ', '\u00A0');
        }
        ProjectOverviewItem Distributed(Guid id, string name, string type, double startIntensity, double endIntensity,
            Length start, Length end, bool calculated = false) =>
            new(id, name, type, Intensity(startIntensity, endIntensity, calculated), Position(start) + "…" + Position(end));
        // One self-weight row per segment, each with its own intensity and range.
        // One self-weight row per segment, named g for one segment and g1, g2, … for several.
        var selfWeightLoads = document.SelfWeightLoads;
        SelfWeights = Array.AsReadOnly(selfWeightLoads
            .Select((weight, index) => Distributed(document.SelfWeight!.Id, EditorSelfWeight.SegmentName(index, selfWeightLoads.Count),
                EditorSelfWeight.Symbol, weight.StartIntensity.NewtonsPerMeter, weight.EndIntensity.NewtonsPerMeter, weight.StartPosition,
                weight.EndPosition, calculated: true)).ToArray());
        UserDistributedLoads = Array.AsReadOnly(document.DistributedLoads.Select(l => Distributed(l.Id, l.Name, "q",
            l.StartIntensity.NewtonsPerMeter, l.EndIntensity.NewtonsPerMeter, l.StartPosition, l.EndPosition) with { Note = l.Note }).ToArray());
        DistributedLoads = Array.AsReadOnly(SelfWeights.Concat(UserDistributedLoads).ToArray());
        // The model panel's lists show each position with its unit, and a screen reader hears the whole row.
        Supports = Described(Supports, s => s.Type);
        MomentReleases = Described(MomentReleases, r => r.Type);
        Forces = Described(Forces, l => l.Value);
        Moments = Described(Moments, l => l.Value);
        UserDistributedLoads = Described(UserDistributedLoads, l => l.Value);
        SelfWeights = Described(SelfWeights, l => l.Value);
        DistributedLoads = Array.AsReadOnly(SelfWeights.Concat(UserDistributedLoads).ToArray());
        HasReactionMoments = IsInstalled && analysis.Result is { } installedResult
            && installedResult.Solution.Nodes.Any(n => n.ReactionMomentY is not null || n.ReactionMomentZ is not null);
        // The solver reports one common reaction per station and restrained direction. Supports sharing
        // a station therefore share one row; no individual split is invented for them.
        Reactions = Array.AsReadOnly(analysis.Result is { } result
            ? document.Supports.GroupBy(s => s.Position).Select(station =>
            {
                var node = result.Solution.Nodes.Single(n => n.Position == station.Key);
                var force = IsInstalled ? node.ReactionForceY : node.ReactionY;
                var moment = node.ReactionMoment;
                return new ProjectOverviewReaction(station.Count() == 1 ? station.First().Id : null,
                    string.Join(" + ", station.Select(s => s.Name)),
                    node.ReactionX is { } rx ? Reaction(rx.Newtons, QuantityKind.AxialForce) : IsInstalled ? "—" : "",
                    force is { } transverse ? Reaction(transverse.Newtons, QuantityKind.TransverseForce) : IsInstalled ? "—" : "",
                    moment is { } rm ? Reaction(rm.NewtonMeters, QuantityKind.Moment) : "",
                    node.ReactionForceZ is { } rz ? Reaction(rz.Newtons, QuantityKind.TransverseForce) : "—",
                    node.ReactionMomentY is { } my ? Reaction(my.NewtonMeters, QuantityKind.Moment) : "—",
                    node.ReactionMomentZ is { } mz ? Reaction(mz.NewtonMeters, QuantityKind.Moment) : "—");
            }).ToArray()
            : []);
        MomentReleaseResults = Array.AsReadOnly(analysis.Result is { } solved
            ? document.MomentReleases.Select(release =>
            {
                var node = solved.Solution.Nodes.Single(n => n.Position == release.Position);
                var left = solved.Solution.EvaluateAt(release.Position, SpanDraft.Solver.EvaluationSide.Left);
                var right = solved.Solution.EvaluateAt(release.Position, SpanDraft.Solver.EvaluationSide.Right);
                string shearLeft = Reaction(left.ShearForce.Newtons, QuantityKind.TransverseForce);
                string shearRight = Reaction(right.ShearForce.Newtons, QuantityKind.TransverseForce);
                return new ProjectOverviewReleaseResult(release.Id, release.Name,
                    Reaction(node.RotationLeftRadians ?? left.RotationRadians, QuantityKind.Rotation),
                    Reaction(node.RotationRadians, QuantityKind.Rotation),
                    shearLeft == shearRight ? shearLeft : shearLeft + " / " + shearRight);
            }).ToArray()
            : []);
    }

    public static ProjectOverviewState From(EditorDocument document, AnalysisPresentationState analysis) => new(document, analysis);

    private IReadOnlyList<ProjectOverviewItem> Described(IEnumerable<ProjectOverviewItem> items, Func<ProjectOverviewItem, string> main) =>
        Array.AsReadOnly(items.Select(item => item with
        {
            Located = item.Position + "\u00A0" + LengthUnit,
            Spoken = Spoken(item.Name, main(item), item.Position)
        }).ToArray());

    private string Spoken(string name, string main, string position) =>
        string.Join(", ", new[] { name, main, position + " " + LengthUnit }.Where(part => part.Length > 0));

    private string LengthUnit => Analysis.Options.Profile[QuantityKind.BeamLength].Symbol;

    public bool IsInstalled { get; }
    public bool HasReactionMoments { get; }
    public IReadOnlyList<ProjectOverviewSegment> Segments { get; }
    public bool HasSeveralSegments => Segments.Count > 1;
    public string Section { get; }
    public string Material { get; }
    public string Length { get; }
    /// <summary>The total length with its unit, without the label of <see cref="Length"/>.</summary>
    public string LengthValue { get; }
    public IReadOnlyList<ProjectOverviewItem> Supports { get; }
    public IReadOnlyList<ProjectOverviewItem> Forces { get; }
    public IReadOnlyList<ProjectOverviewItem> Moments { get; }
    /// <summary>All distributed loads, the self-weight rows first; <see cref="SelfWeights"/> and <see cref="UserDistributedLoads"/> split them.</summary>
    public IReadOnlyList<ProjectOverviewItem> DistributedLoads { get; }
    public IReadOnlyList<ProjectOverviewItem> SelfWeights { get; }
    public IReadOnlyList<ProjectOverviewItem> UserDistributedLoads { get; }
    public IReadOnlyList<ProjectOverviewReaction> Reactions { get; }
    public IReadOnlyList<ProjectOverviewItem> MomentReleases { get; }
    public IReadOnlyList<ProjectOverviewReleaseResult> MomentReleaseResults { get; }
    public AnalysisPresentationState Analysis { get; }
    public ProjectOverviewSegmentAssessment? PrimaryAssessment { get; }
    public bool ShowGoverningSegment { get; }
    public IReadOnlyList<ProjectOverviewSegmentAssessment> AdditionalAssessments { get; } = [];
    public bool HasAdditionalAssessments => AdditionalAssessments.Count > 0;
    public string SegmentCategoryTitle => ShowGoverningSegment ? Strings.AdditionalSegments : Strings.SetupSegments;
    public IReadOnlyList<ProjectOverviewSegmentAssessment> SegmentAssessments { get; }
    public bool HasSupports => Supports.Count > 0;
    public bool HasForces => Forces.Count > 0;
    public bool HasMoments => Moments.Count > 0;
    public bool HasDistributedLoads => DistributedLoads.Count > 0;
    public bool HasReactions => Reactions.Count > 0;
    public bool ShowStandardReactions => HasReactions && !IsInstalled;
    public bool ShowInstalledReactions => HasReactions && IsInstalled;
    public bool ShowInstalledReactionMoments => HasReactions && HasReactionMoments;
    public bool HasMomentReleases => MomentReleases.Count > 0;
    public bool HasMomentReleaseResults => MomentReleaseResults.Count > 0;
    public bool HasSelfWeights => SelfWeights.Count > 0;
    public bool HasUserDistributedLoads => UserDistributedLoads.Count > 0;
    public bool HasPointLoads => HasForces || HasMoments;

    public string RotationLeftHeader => RotationLeftHeaderText.PlainText;
    public TechnicalText RotationLeftHeaderText => (IsInstalled ? (TechnicalText)"ψz−" : TechnicalSymbols.Rotation("−")) + " [" + Analysis.Options.Profile[QuantityKind.Rotation].Symbol + "]";
    public string RotationRightHeader => RotationRightHeaderText.PlainText;
    public TechnicalText RotationRightHeaderText => (IsInstalled ? (TechnicalText)"ψz+" : TechnicalSymbols.Rotation("+")) + " [" + Analysis.Options.Profile[QuantityKind.Rotation].Symbol + "]";
    public string ReleaseShearHeader => ReleaseShearHeaderText.PlainText;
    public TechnicalText ReleaseShearHeaderText => (IsInstalled ? (TechnicalText)"Vz" : TechnicalSymbols.Shear) + " [" + Analysis.Options.Profile[QuantityKind.TransverseForce].Symbol + "]";
    public string ReactionXHeader => ReactionXHeaderText.PlainText;
    public TechnicalText ReactionXHeaderText => TechnicalSymbols.ReactionX + " [" + Analysis.Options.Profile[QuantityKind.AxialForce].Symbol + "]";
    public string ReactionYHeader => ReactionYHeaderText.PlainText;
    public TechnicalText ReactionYHeaderText => TechnicalSymbols.ReactionY + " [" + Analysis.Options.Profile[QuantityKind.TransverseForce].Symbol + "]";
    public string ReactionMomentHeader => ReactionMomentHeaderText.PlainText;
    public TechnicalText ReactionMomentHeaderText => TechnicalSymbols.Moment + " [" + Analysis.Options.Profile[QuantityKind.Moment].Symbol + "]";
    public TechnicalText ReactionZHeaderText => AxisSymbol("R", "z") + " [" + Analysis.Options.Profile[QuantityKind.TransverseForce].Symbol + "]";
    public TechnicalText ReactionMyHeaderText => AxisSymbol("M", "y") + " [" + Analysis.Options.Profile[QuantityKind.Moment].Symbol + "]";
    public TechnicalText ReactionMzHeaderText => AxisSymbol("M", "z") + " [" + Analysis.Options.Profile[QuantityKind.Moment].Symbol + "]";
    public string PositionHeader => string.Format(CultureInfo.CurrentUICulture, Strings.OverviewPosition,
        Analysis.Options.Profile[QuantityKind.BeamLength].Symbol);

    private static TechnicalText AxisSymbol(string symbol, string axis) => new(
        new TechnicalRun(symbol, Role: TechnicalRole.Variable),
        new TechnicalRun(axis, TechnicalPosition.Subscript, TechnicalRole.Variable));

    private string Reaction(double siValue, QuantityKind kind) => QuantityFormatter.FormatResultNumber(siValue, kind,
        Analysis.Options);

    private string Position(Length position) => QuantityFormatter.FormatInputNumber(position.Meters, Analysis.Options.Profile[QuantityKind.BeamLength],
        Analysis.Options);

    private string SupportTypeName(EditorSupport support) => support.Type switch
    {
        SupportType.Fixed => Strings.FixedSupport,
        SupportType.Pinned => Strings.PinnedSupport,
        SupportType.Roller => Strings.RollerSupport,
        SupportType.Spring => support.Spring!.Translational is not null && support.Spring.Rotational is not null ? Strings.SpringSupport
            : support.Spring.Rotational is not null ? Strings.RotationalSpringSupport : Strings.TranslationalSpringSupport,
        _ => throw new ArgumentOutOfRangeException(nameof(support))
    };

    /// <summary>The spring's rigid translation and stiffnesses in the display units, one line each.</summary>
    private IReadOnlyList<string> SpringDetails(SpringData spring)
    {
        var options = Analysis.Options;
        var details = new List<string>();
        if (spring.RigidTranslation) details.Add(Strings.SpringRigidTranslation);
        if (spring.Translational is { } translational)
            details.Add("k = " + QuantityFormatter.FormatInput(translational.NewtonsPerMeter,
                options.Profile[QuantityKind.TranslationalStiffness], options));
        if (spring.Rotational is { } rotational)
            details.Add("kθ = " + QuantityFormatter.FormatInput(rotational.NewtonMetersPerRadian,
                options.Profile[QuantityKind.RotationalStiffness], options));
        return details.AsReadOnly();
    }
}
