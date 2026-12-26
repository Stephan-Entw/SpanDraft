using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Supports;
using System.Globalization;
using Avalonia.Threading;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.Resources;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;
using SpanDraft.Reporting;
using SpanDraft.Reporting.Notation;
using static SpanDraft.Reporting.ReportCellWrap;

namespace SpanDraft.Desktop.Reporting;

internal static class ProjectReport
{
    internal static ReportDocument Capture(EditorViewModel editor, DateTimeOffset? createdAt = null)
        => CaptureSource(editor, createdAt).CreateReport(true);

    internal static CapturedProjectReport CaptureSource(EditorViewModel editor, DateTimeOffset? createdAt = null)
    {
        Dispatcher.UIThread.VerifyAccess();
        if (!editor.Presentation.IsSuccess) throw new InvalidOperationException(Strings.CalculationUnavailable);
        var state = editor.Session.CurrentRevision.State;
        if (state.Document.Segments.Any(segment => segment.Material.StrengthType is null))
            throw new InvalidOperationException(Strings.MaterialStrengthResolve);
        var presentation = editor.Presentation;
        var overview = ProjectOverviewState.From(state.Document, presentation);
        var analysis = presentation.Result!;
        var resultants = analysis.Engineering.Resultants;
        bool global = resultants is not null;
        // The stress indicators describe the governing segment, which is the only one for a beam of one segment.
        // Every segment, the governing one included, gets the same detail block.
        bool several = state.Document.HasSeveralSegments;
        int governing = analysis.Engineering.GoverningSegmentIndex;
        var governingSegment = state.Document.Segments[governing];
        var strengthSymbol = MaterialStrengthDisplay.SymbolText(governingSegment.Material.StrengthType);
        var profile = presentation.Options.Profile;
        // Given: material values and stored section properties. Result: section properties derived
        // from geometry and the calculated positions of the critical values.
        TechnicalText Given(TechnicalText label, double si, QuantityKind kind) =>
            label + QuantityFormatter.FormatInputEquation("", si, profile[kind], presentation.Options);
        string Position(double meters) => QuantityFormatter.FormatResultNumber(meters, QuantityKind.BeamLength, presentation.Options);
        string Location(double meters, SpanDraft.Solver.EvaluationSide? side) =>
            string.Format(CultureInfo.CurrentUICulture, Strings.ReportPosition, Position(meters),
                profile[QuantityKind.BeamLength].Symbol, side is null ? "" : side == SpanDraft.Solver.EvaluationSide.Left ? " (x−)" : " (x+)");
        var metadata = new List<(string Label, string Value)>();
        if (state.Info is { } info)
        {
            if (info.CalculationTitle is { } title) metadata.Add((Strings.CalculationTitle, title));
            if (info.ProjectTitle is { } project) metadata.Add((Strings.Project, project));
            if (info.Reference is { } reference) metadata.Add((Strings.Reference, reference));
            if (info.Author is { } author) metadata.Add((Strings.Author, author));
        }
        var segments = state.Document.Segments.Select((segment, index) =>
        {
            var resolved = analysis.Beam.Segments[index];
            bool manual = SectionDefinitionCompatibility.Normalize(segment.Section) is ManualSectionDefinition;
            bool orientation = segment.Bending is SegmentBending.InstalledGeometry
                && SectionForms.Of(segment.Section) is not (SectionEditorType.Circle or SectionEditorType.CircularHollow);
            string SectionProperty(double si, QuantityKind kind) => SectionDisplay.Property(manual, si, kind, presentation.Options);
            TechnicalText SectionValue(TechnicalText label, double si, QuantityKind kind) =>
                manual ? Given(label, si, kind) : label + " = " + SectionProperty(si, kind);
            var sectionProperties = new List<TechnicalText>();
            // The sketch of a contour has no dimensions, and a chosen name does not state its size.
            if (segment.Section is ContourSectionDefinition contour && segment.SectionDisplayName is not null)
                sectionProperties.Add(Strings.CadImportExtent + " = " + SectionDisplay.Extent(contour, presentation.Options));
            if (global)
                sectionProperties.Add(SectionValue(TechnicalSymbols.Area, segment.Section.Area.SquareMeters, QuantityKind.Area));
            if (segment.Bending is SegmentBending.InstalledGeometry installed)
            {
                var tensor = resolved.InstalledTensor.Projection;
                if (orientation)
                    sectionProperties.Add(Strings.InstallationAngle + " = "
                        + QuantityFormatter.FormatInstallationAngle(installed.Installation.Radians, presentation.Options));
                sectionProperties.Add(SectionValue(TechnicalSymbols.Inertia("y"), tensor.Iy.MetersToTheFourth, QuantityKind.SecondMomentOfArea));
                sectionProperties.Add(SectionValue(TechnicalSymbols.Inertia("z"), tensor.Iz.MetersToTheFourth, QuantityKind.SecondMomentOfArea));
                sectionProperties.Add(SectionValue(TechnicalSymbols.Inertia() + new TechnicalText(new TechnicalRun("yz", TechnicalPosition.Subscript, TechnicalRole.Variable)), tensor.Iyz.MetersToTheFourth, QuantityKind.SecondMomentOfArea));
            }
            else
            {
                var axis = resolved.BendingAxisProperties;
                string axisName = segment.BendingAxis.ToString().ToLowerInvariant();
                sectionProperties.Add(SectionValue(TechnicalSymbols.Inertia(axisName), axis.SecondMomentOfArea.MetersToTheFourth, QuantityKind.SecondMomentOfArea));
                if (SectionProperty(axis.PositiveSectionModulus.CubicMeters, QuantityKind.SectionModulus)
                    == SectionProperty(axis.NegativeSectionModulus.CubicMeters, QuantityKind.SectionModulus))
                    sectionProperties.Add(SectionValue(TechnicalSymbols.Modulus(axisName), axis.PositiveSectionModulus.CubicMeters, QuantityKind.SectionModulus));
                else
                {
                    sectionProperties.Add(SectionValue(TechnicalSymbols.Modulus(axisName, 1), axis.PositiveSectionModulus.CubicMeters, QuantityKind.SectionModulus));
                    sectionProperties.Add(SectionValue(TechnicalSymbols.Modulus(axisName, -1), axis.NegativeSectionModulus.CubicMeters, QuantityKind.SectionModulus));
                }
            }
            return new ReportSegment(overview.Segments[index].Title, overview.Segments[index].Section, sectionProperties,
                overview.Segments[index].Material,
                [Given(Strings.MaterialYoungsModulus + " " + TechnicalSymbols.YoungsModulus, segment.Material.YoungsModulus.Pascals, QuantityKind.YoungsModulus),
                 Given(MaterialStrengthDisplay.LabelText(segment.Material.StrengthType), segment.Material.YieldStrength.Pascals, QuantityKind.MaterialStrength)], orientation, global && manual ? Strings.ReportManualSection : null);
        }).ToArray();
        var engineering = analysis.Engineering;
        var indicators = resultants is not null ? new List<ReportIndicator>
        {
            new(Strings.ReportResultantDeflection, presentation.Displacement,
                Location(resultants.Displacement.Position.Meters, resultants.Displacement.Side)),
            new(Strings.ReportResultantMoment, presentation.Moment,
                Location(resultants.BendingMoment.Position.Meters, resultants.BendingMoment.Side))
        } : new List<ReportIndicator>
        {
                new(Strings.ReportDeflection + " " + TechnicalSymbols.MaximumDisplacement, presentation.Displacement,
                    Location(engineering.CriticalTransverseDisplacement.Position.Meters, engineering.CriticalTransverseDisplacement.Side)),
                new(Strings.ReportMoment + " " + TechnicalSymbols.MaximumMoment, presentation.Moment,
                    Location(engineering.CriticalBendingMoment.Position.Meters, engineering.CriticalBendingMoment.Side)),
                new(Strings.ReportStress + " " + TechnicalSymbols.MaximumStress, presentation.Stress,
                    several ? Location(engineering.BendingStressPosition.Meters, engineering.BendingStressSide) : null),
                new(Strings.ReportSafety + " " + TechnicalSymbols.SafetyFactor + " = " + strengthSymbol + " / " + TechnicalSymbols.MaximumStress, presentation.SafetyFactor, null)
        };
        if (!global && several)
            indicators.Add(new(Strings.ReportGoverningSegment, (governing + 1).ToString(CultureInfo.CurrentUICulture), null));
        ReportTable? assessments = global ? new(Strings.ReportSegmentResults,
            [Strings.ReportSegmentColumn, Strings.OverviewMaximumBendingStress, Strings.SafetyFactorLabel],
            overview.SegmentAssessments.Select((a, i) => (IReadOnlyList<string>)
            [
                overview.Segments[i].Title + (a.IsGoverning ? " (" + Strings.OverviewGoverning + ")" : ""),
                a.Stress, a.SafetyFactor
            ]).ToArray(), CellWrap: [Text, Quantity, Quantity]) : null;
        var timestamp = createdAt ?? DateTimeOffset.Now;
        var positionHeader = TechnicalSymbols.Axis("x") + " [" + profile[QuantityKind.BeamLength].Symbol + "]";
        var data = new ReportData(state.Info?.CalculationTitle ?? Strings.ReportHeading, state.Info?.Author ?? "",
            ApplicationMetadata.Version, timestamp, timestamp.ToLocalTime().ToString("d", CultureInfo.CurrentCulture), metadata,
            segments,
            new ReportTable?[]
            {
                SegmentOverview(overview, segments),
                new(Strings.Supports, [Strings.OverviewName, Strings.OverviewType, positionHeader],
                    overview.Supports.Select(s => (IReadOnlyList<string>)new[] { s.Name, s.Description, s.Position }).ToArray(),
                    LeftAlignedColumn: 1, CellWrap: [Text, SupportDescription, Quantity], RowNotes: overview.Supports.Select(s => s.Note).ToArray()),
                new(Strings.MomentReleases, [Strings.OverviewName, Strings.OverviewType, positionHeader],
                    overview.MomentReleases.Select(r => (IReadOnlyList<string>)new[] { r.Name, r.Type, r.Position }).ToArray(),
                    LeftAlignedColumn: 1, CellWrap: [Text, Text, Quantity], RowNotes: overview.MomentReleases.Select(r => r.Note).ToArray()),
                new(Strings.Forces, [Strings.OverviewName, Strings.OverviewValue, positionHeader],
                    overview.Forces.Select(l => (IReadOnlyList<string>)new[] { l.Name, l.Value, l.Position }).ToArray(),
                    CellWrap: [Text, Quantity, Quantity], RowNotes: overview.Forces.Select(l => l.Note).ToArray()),
                new(Strings.Moments, [Strings.OverviewName, Strings.OverviewValue, positionHeader],
                    overview.Moments.Select(l => (IReadOnlyList<string>)new[] { l.Name, l.Value, l.Position }).ToArray(),
                    CellWrap: [Text, Quantity, Quantity], RowNotes: overview.Moments.Select(l => l.Note).ToArray()),
                new(Strings.DistributedLoads, [Strings.OverviewName, Strings.OverviewValue, positionHeader],
                    overview.DistributedLoads.Select(l => (IReadOnlyList<string>)new[] { l.Name, l.Value, l.Position }).ToArray(),
                    CellWrap: [Text, QuantityRange, QuantityRange], RowNotes: overview.DistributedLoads.Select(l => l.Note).ToArray()),
                global ? new(Strings.ReactionForces,
                    [Strings.Support, overview.ReactionXHeaderText, overview.ReactionYHeaderText, overview.ReactionZHeaderText],
                    overview.Reactions.Select(r => (IReadOnlyList<string>)new[] { r.Name, r.Rx, r.Ry, r.Rz }).ToArray(),
                    CellWrap: [SharedSupportName, Quantity, Quantity, Quantity])
                : new(Strings.Reactions, [Strings.Support, overview.ReactionXHeaderText, overview.ReactionYHeaderText, overview.ReactionMomentHeaderText],
                    overview.Reactions.Select(r => (IReadOnlyList<string>)new[]
                    { r.Name, Missing(r.Rx), Missing(r.Ry), Missing(r.Moment) }).ToArray(),
                    CellWrap: [SharedSupportName, Quantity, Quantity, Quantity]),
                overview.HasReactionMoments ? new(Strings.ReactionMoments,
                    [Strings.Support, overview.ReactionMyHeaderText, overview.ReactionMzHeaderText],
                    overview.Reactions.Select(r => (IReadOnlyList<string>)new[] { r.Name, r.My, r.Mz }).ToArray(),
                    CellWrap: [SharedSupportName, Quantity, Quantity]) : null,
                new(Strings.MomentReleaseResults,
                    [Strings.MomentRelease, overview.RotationLeftHeaderText, overview.RotationRightHeaderText, overview.ReleaseShearHeaderText],
                    overview.MomentReleaseResults.Select(r =>
                        (IReadOnlyList<string>)new[] { r.Name, r.RotationLeft, r.RotationRight, r.Shear }).ToArray(),
                    CellWrap: [Text, Quantity, Quantity, ShearPair])
            }.Where(t => t is { Rows.Count: > 0 }).Select(t => t!).ToArray(),
            indicators.ToArray(), new(Strings.ReportHeading.ToUpperInvariant(), Strings.ReportContinuation, Strings.ReportPage,
                Strings.Section, Strings.ReportMaterial,
                Strings.ReportSummary, Strings.ReportNotes, [Assumptions()],
                Strings.CalculationTitle, Strings.Project, Strings.Reference, Strings.Author,
                global ? Strings.ReportDimensions : null, global ? Strings.ReportOrientation : null), assessments);

        string Assumptions()
        {
            var notes = new List<string> { global ? Strings.ReportGlobalTheory : several ? Strings.ReportSegmentTheory : Strings.ReportTheory };
            if (state.Document.Supports.Any(s => s.Type == SupportType.Spring))
                notes.Add(global ? Strings.ReportGlobalSpringTheory : Strings.ReportSpringTheory);
            if (state.Document.MomentReleases.Count > 0)
                notes.Add(global ? Strings.ReportGlobalReleaseTheory : Strings.ReportMomentReleaseTheory);
            if (global && state.Document.Segments.Any(s => SectionDefinitionCompatibility.Normalize(s.Section) is ManualSectionDefinition))
                notes.Add(Strings.ManualIdealization);
            if (global && overview.SegmentAssessments.Any(a => a.HasStressBound))
                notes.Add(Strings.ReportStressBound);
            if (global && overview.SegmentAssessments.Any(a => a.HasSafetyBound))
                notes.Add(Strings.ReportSafetyBound);
            notes.Add(RoundingSentence(presentation.Options.SignificantDigits));
            return string.Join(" ", notes);
        }

        return new CapturedProjectReport(state, presentation, data, CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
    }

    // The overview of the beam model as in the project overview: every segment, also a single one, with its heading and the
    // complete description, wrapping instead of shortening. No positions; those belong to the beam drawing.
    private static ReportTable SegmentOverview(ProjectOverviewState overview, IReadOnlyList<ReportSegment> segments) =>
        new(Strings.SetupSegments, [], overview.Segments.Select((segment, i) =>
        {
            var display = segments[i].HasOrientation ? segment : segment with { Installation = null };
            return (IReadOnlyList<string>)new[] { display.Title + "\n" + display.Description };
        }).ToArray(), LeftAlignedColumn: 0, StrongFirstLine: true);

    private static string Missing(string value) => value.Length == 0 ? "-" : value;

    /// <summary>The sentence appended to the calculation-model paragraph that states the display rounding.</summary>
    internal static string RoundingSentence(int significantDigits) =>
        string.Format(CultureInfo.CurrentUICulture, Strings.ReportRounding, significantDigits);
}

internal sealed class CapturedProjectReport(ProjectState state, AnalysisPresentationState presentation, ReportData data,
    CultureInfo culture, CultureInfo uiCulture)
{
    private readonly CultureInfo culture = CultureInfo.ReadOnly((CultureInfo)culture.Clone());
    private readonly CultureInfo uiCulture = CultureInfo.ReadOnly((CultureInfo)uiCulture.Clone());
    internal bool HasObjectNotes => data.Tables.Any(table => table.RowNotes?.Any(note => note is not null) == true);

    internal ReportDocument CreateReport(bool includeObjectNotes)
    {
        var oldCulture = CultureInfo.CurrentCulture;
        var oldUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
            var variant = includeObjectNotes ? data : data with
            {
                Tables = data.Tables.Select(table => table with { RowNotes = null }).ToArray()
            };
            var visuals = new ReportVisuals(state, presentation, variant);
            var report = new ReportDocument(variant, visuals.Graphics);
            try { visuals.Freeze(report); return report; }
            catch { report.Dispose(); throw; }
        }
        finally
        {
            CultureInfo.CurrentCulture = oldCulture;
            CultureInfo.CurrentUICulture = oldUiCulture;
        }
    }
}
