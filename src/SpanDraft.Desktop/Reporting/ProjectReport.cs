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
    {
        Dispatcher.UIThread.VerifyAccess();
        if (!editor.Presentation.IsSuccess) throw new InvalidOperationException(Strings.CalculationUnavailable);
        var state = editor.Session.CurrentRevision.State;
        // Global bending, manual sections included, has no report layout yet.
        if (state.Document.Mechanics != SpanDraft.Core.Beams.BeamMechanics.LegacyPlanar)
            throw new InvalidOperationException(Strings.CalculationUnavailable);
        if (state.Document.Segments.Any(segment => segment.Material.StrengthType is null))
            throw new InvalidOperationException(Strings.MaterialStrengthResolve);
        var presentation = editor.Presentation;
        var overview = ProjectOverviewState.From(state.Document, presentation);
        var analysis = presentation.Result!;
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
            metadata.Add((Strings.CalculationTitle, info.CalculationTitle));
            if (info.ProjectTitle is { } project) metadata.Add((Strings.Project, project));
            if (info.Reference is { } reference) metadata.Add((Strings.Reference, reference));
            if (info.Author is { } author) metadata.Add((Strings.Author, author));
        }
        var segments = state.Document.Segments.Select((segment, index) =>
        {
            // The values of the bending axis the segment is calculated with; unsymmetrical sections show both moduli.
            var axis = analysis.Beam.Segments[index].BendingAxisProperties;
            string axisName = segment.BendingAxis.ToString().ToLowerInvariant();
            bool givenSection = SectionDefinitionCompatibility.Normalize(segment.Section) is SpanDraft.Core.Sections.ManualSectionDefinition;
            string SectionProperty(double si, QuantityKind kind) => SectionDisplay.Property(givenSection, si, kind, presentation.Options);
            TechnicalText SectionValue(TechnicalText label, double si, QuantityKind kind) =>
                givenSection ? Given(label, si, kind) : label + " = " + SectionProperty(si, kind);
            var sectionProperties = new List<TechnicalText>
            { SectionValue(TechnicalSymbols.Inertia(axisName), axis.SecondMomentOfArea.MetersToTheFourth, QuantityKind.SecondMomentOfArea) };
            if (SectionProperty(axis.PositiveSectionModulus.CubicMeters, QuantityKind.SectionModulus)
                == SectionProperty(axis.NegativeSectionModulus.CubicMeters, QuantityKind.SectionModulus))
                sectionProperties.Add(SectionValue(TechnicalSymbols.Modulus(axisName), axis.PositiveSectionModulus.CubicMeters, QuantityKind.SectionModulus));
            else
            {
                sectionProperties.Add(SectionValue(TechnicalSymbols.Modulus(axisName, 1), axis.PositiveSectionModulus.CubicMeters, QuantityKind.SectionModulus));
                sectionProperties.Add(SectionValue(TechnicalSymbols.Modulus(axisName, -1), axis.NegativeSectionModulus.CubicMeters, QuantityKind.SectionModulus));
            }
            return new ReportSegment(overview.Segments[index].Title, overview.Segments[index].Section, sectionProperties,
                overview.Segments[index].Material,
                [Given(Strings.MaterialYoungsModulus + " " + TechnicalSymbols.YoungsModulus, segment.Material.YoungsModulus.Pascals, QuantityKind.YoungsModulus),
                 Given(MaterialStrengthDisplay.LabelText(segment.Material.StrengthType), segment.Material.YieldStrength.Pascals, QuantityKind.MaterialStrength)]);
        }).ToArray();
        var engineering = analysis.Engineering;
        var indicators = new List<ReportIndicator>
        {
                new(Strings.ReportDeflection + " " + TechnicalSymbols.MaximumDisplacement, presentation.Displacement,
                    Location(engineering.CriticalTransverseDisplacement.Position.Meters, engineering.CriticalTransverseDisplacement.Side)),
                new(Strings.ReportMoment + " " + TechnicalSymbols.MaximumMoment, presentation.Moment,
                    Location(engineering.CriticalBendingMoment.Position.Meters, engineering.CriticalBendingMoment.Side)),
                new(Strings.ReportStress + " " + TechnicalSymbols.MaximumStress, presentation.Stress,
                    several ? Location(engineering.BendingStressPosition.Meters, engineering.BendingStressSide) : null),
                new(Strings.ReportSafety + " " + TechnicalSymbols.SafetyFactor + " = " + strengthSymbol + " / " + TechnicalSymbols.MaximumStress, presentation.SafetyFactor, null)
        };
        if (several)
            indicators.Add(new(Strings.ReportGoverningSegment, (governing + 1).ToString(CultureInfo.CurrentUICulture), null));
        var timestamp = createdAt ?? DateTimeOffset.Now;
        var positionHeader = TechnicalSymbols.Axis("x") + " [" + profile[QuantityKind.BeamLength].Symbol + "]";
        var data = new ReportData(state.Info?.CalculationTitle ?? Strings.ReportHeading, state.Info?.Author ?? "",
            ApplicationMetadata.Version, timestamp, timestamp.ToLocalTime().ToString("d", CultureInfo.CurrentCulture), metadata,
            segments,
            new ReportTable?[]
            {
                SegmentOverview(overview),
                new(Strings.Supports, [Strings.OverviewName, Strings.OverviewType, positionHeader],
                    overview.Supports.Select(s => (IReadOnlyList<string>)new[] { s.Name, s.Description, s.Position }).ToArray(),
                    LeftAlignedColumn: 1, CellWrap: [Text, SupportDescription, Quantity]),
                new(Strings.MomentReleases, [Strings.OverviewName, Strings.OverviewType, positionHeader],
                    overview.MomentReleases.Select(r => (IReadOnlyList<string>)new[] { r.Name, r.Type, r.Position }).ToArray(),
                    LeftAlignedColumn: 1, CellWrap: [Text, Text, Quantity]),
                new(Strings.Forces, [Strings.OverviewName, Strings.OverviewValue, positionHeader],
                    overview.Forces.Select(l => (IReadOnlyList<string>)new[] { l.Name, l.Value, l.Position }).ToArray(),
                    CellWrap: [Text, Quantity, Quantity]),
                new(Strings.Moments, [Strings.OverviewName, Strings.OverviewValue, positionHeader],
                    overview.Moments.Select(l => (IReadOnlyList<string>)new[] { l.Name, l.Value, l.Position }).ToArray(),
                    CellWrap: [Text, Quantity, Quantity]),
                new(Strings.DistributedLoads, [Strings.OverviewName, Strings.OverviewValue, positionHeader],
                    overview.DistributedLoads.Select(l => (IReadOnlyList<string>)new[] { l.Name, l.Value, l.Position }).ToArray(),
                    CellWrap: [Text, QuantityRange, QuantityRange]),
                new(Strings.Reactions, [Strings.Support, overview.ReactionXHeaderText, overview.ReactionYHeaderText, overview.ReactionMomentHeaderText],
                    overview.Reactions.Select(r => (IReadOnlyList<string>)new[]
                    { r.Name, Missing(r.Rx), Missing(r.Ry), Missing(r.Moment) }).ToArray(),
                    CellWrap: [SharedSupportName, Quantity, Quantity, Quantity]),
                new(Strings.MomentReleaseResults,
                    [Strings.MomentRelease, overview.RotationLeftHeaderText, overview.RotationRightHeaderText, overview.ReleaseShearHeaderText],
                    overview.MomentReleaseResults.Select(r =>
                        (IReadOnlyList<string>)new[] { r.Name, r.RotationLeft, r.RotationRight, r.Shear }).ToArray(),
                    CellWrap: [Text, Quantity, Quantity, ShearPair])
            }.Where(t => t is { Rows.Count: > 0 }).Select(t => t!).ToArray(),
            indicators.ToArray(), new(Strings.ReportHeading.ToUpperInvariant(), Strings.ReportContinuation, Strings.ReportPage,
                Strings.Section, Strings.ReportMaterial,
                Strings.ReportSummary, Strings.ReportNotes, [(several ? Strings.ReportSegmentTheory : Strings.ReportTheory) + (state.Document.Supports.Any(s => s.Type == SupportType.Spring) ? " " + Strings.ReportSpringTheory : "")
                    + (state.Document.MomentReleases.Count > 0 ? " " + Strings.ReportMomentReleaseTheory : "")
                    + " " + RoundingSentence(presentation.Options.SignificantDigits)],
                Strings.CalculationTitle, Strings.Project, Strings.Reference, Strings.Author));
        var visuals = new ReportVisuals(state, presentation, data);
        var report = new ReportDocument(data, visuals.Graphics);
        try { visuals.Freeze(report); return report; }
        catch { report.Dispose(); throw; }
    }

    // The overview of the beam model as in the project overview: every segment, also a single one, with its heading and the
    // complete description, wrapping instead of shortening. No positions; those belong to the beam drawing.
    private static ReportTable SegmentOverview(ProjectOverviewState overview) => new(Strings.SetupSegments, [],
        overview.Segments.Select(segment => (IReadOnlyList<string>)new[] { segment.Title + "\n" + segment.Description }).ToArray(),
        LeftAlignedColumn: 0, StrongFirstLine: true);

    private static string Missing(string value) => value.Length == 0 ? "-" : value;

    /// <summary>The sentence appended to the calculation-model paragraph that states the display rounding.</summary>
    internal static string RoundingSentence(int significantDigits) =>
        string.Format(CultureInfo.CurrentUICulture, Strings.ReportRounding, significantDigits);
}
