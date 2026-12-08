using System.Collections.Immutable;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Units;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;

namespace SpanDraft.Engineering;

/// <summary>Elastic bending postprocessing of an existing solution; not a normative strength assessment.</summary>
public static class BeamEngineeringAnalysis
{
    /// <summary>
    /// For a planar beam: uses only analytical extrema and the section and material of each segment. The governing
    /// segment has the smallest safety factor; a tie goes to the smaller index, whose critical moment lies at a position that is
    /// not larger. Stress and safety factor of the result are those of that segment. Notch effects and local stresses
    /// at a change of section are not assessed. An installed beam is assessed from its certified resultant displacement
    /// and signed bending stresses, with a conservative safety factor and an exact choice of the governing segment
    /// (docs/ENGINEERING.md); no scalar section property is read.
    /// </summary>
    /// <exception cref="BeamSolverException">A certificate of an installed beam cannot be established; there is no
    /// partial result.</exception>
    public static BeamEngineeringResult Analyze(BeamSolution solution)
    {
        ArgumentNullException.ThrowIfNull(solution);
        if (solution.BendingMode == BendingMode.InstalledGeometry)
            return AnalyzeInstalled(solution);

        BeamExtrema extrema = solution.Extrema;
        var displacement = SelectMaximumAbsolute(extrema.MinimumTransverseDisplacement,
            extrema.MaximumTransverseDisplacement, value => value.Meters);
        var moment = SelectMaximumAbsolute(extrema.MinimumBendingMoment,
            extrema.MaximumBendingMoment, value => value.NewtonMeters);
        var assessments = new BeamSegmentAssessment[solution.Beam.Segments.Count];
        for (int i = 0; i < assessments.Length; i++)
        {
            BeamSegment segment = solution.Beam.Segments[i];
            BeamExtrema own = solution.SegmentExtrema[i];
            var segmentMoment = SelectMaximumAbsolute(own.MinimumBendingMoment, own.MaximumBendingMoment,
                value => value.NewtonMeters);
            var axis = segment.BendingAxisProperties;
            double governingModulus = Math.Min(axis.PositiveSectionModulus.CubicMeters,
                axis.NegativeSectionModulus.CubicMeters);
            var stress = Pressure.FromPascals(Math.Abs(segmentMoment.Value.NewtonMeters) / governingModulus);
            double safetyFactor = stress.Pascals == 0 ? double.PositiveInfinity :
                segment.Material.YieldStrength.Pascals / stress.Pascals;
            assessments[i] = new BeamSegmentAssessment(i, segmentMoment, stress, safetyFactor);
        }

        return new BeamEngineeringResult(displacement, moment, assessments, Governing(assessments));
    }

    // The component extrema of the solution are the vertical ones here (wz and My); stress and safety factor come from
    // the certificates alone.
    private static BeamEngineeringResult AnalyzeInstalled(BeamSolution solution)
    {
        ResultantMaximum resultant = solution.FindInstalledResultantMaximum()
            ?? throw new InvalidOperationException("An installed solution has no resultant displacement.");
        ImmutableArray<SegmentBendingStress> stresses = solution.FindInstalledBendingStress()
            ?? throw new InvalidOperationException("An installed solution has no bending stress.");
        IReadOnlyList<BeamSegment> segments = solution.Beam.Segments;
        if (stresses.Length != segments.Count)
            throw new InvalidOperationException("Every beam segment needs its own stress certificates.");

        var displacement = SelectMaximumAbsolute(solution.Extrema.MinimumTransverseDisplacement,
            solution.Extrema.MaximumTransverseDisplacement, value => value.Meters);
        var moment = SelectMaximumAbsolute(solution.Extrema.MinimumBendingMoment,
            solution.Extrema.MaximumBendingMoment, value => value.NewtonMeters);
        var assessments = new BeamSegmentAssessment[segments.Count];
        var ratios = new (double Strength, double Upper)[segments.Count];
        for (int i = 0; i < assessments.Length; i++)
        {
            if (stresses[i].Segment != i)
                throw new InvalidOperationException("The stress certificates are not in segment order.");
            BeamExtrema own = solution.SegmentExtrema[i];
            var segmentMoment = SelectMaximumAbsolute(own.MinimumBendingMoment, own.MaximumBendingMoment,
                value => value.NewtonMeters);
            var stress = new InstalledSegmentStress(
                new CertifiedBendingStressExtremum(stresses[i].MaximumTensileStress),
                new CertifiedBendingStressExtremum(stresses[i].MinimumCompressiveStress));
            ratios[i] = (segments[i].Material.YieldStrength.Pascals, stress.MagnitudeUpperBound.Pascals);
            assessments[i] = new BeamSegmentAssessment(i, segmentMoment, stress.MagnitudeUpperBound,
                InstalledBendingAssessment.LowerSafety(ratios[i].Strength, ratios[i].Upper), stress);
        }

        return new BeamEngineeringResult(displacement, moment, assessments,
            InstalledBendingAssessment.Governing(ratios), new CertifiedResultantDisplacement(resultant));
    }

    private static int Governing(BeamSegmentAssessment[] assessments)
    {
        int governing = 0;
        for (int i = 1; i < assessments.Length; i++)
            if (SmallerSafety(assessments[i], assessments[governing]))
                governing = i;
        return governing;
    }

    private static bool SmallerSafety(BeamSegmentAssessment candidate, BeamSegmentAssessment current)
    {
        double a = candidate.SafetyFactor, b = current.SafetyFactor;
        // Segments are visited in order and later ones lie further right, so on a tie the earlier segment, whose
        // critical position is not larger, is kept.
        return !IsTied(a, b) && a < b;
    }

    // Same relative roundoff order as the frozen solver, without an absolute SI floor.
    // double.Epsilon is not the relative precision of double.
    private const double RelativeRoundoff = 64 * 2.2204460492503131e-16;

    private static bool IsTied(double a, double b) =>
        a == b || double.IsFinite(a) && double.IsFinite(b) &&
            Math.Abs(a - b) <= RelativeRoundoff * Math.Max(Math.Abs(a), Math.Abs(b));

    internal static BeamExtremum<T> SelectMaximumAbsolute<T>(BeamExtremum<T> minimum,
        BeamExtremum<T> maximum, Func<T, double> scalar)
    {
        double a = Math.Abs(scalar(minimum.Value)), b = Math.Abs(scalar(maximum.Value));
        if (!IsTied(a, b)) return a > b ? minimum : maximum;

        bool maximumPrecedes = maximum.Position.Meters < minimum.Position.Meters ||
            (maximum.Position == minimum.Position &&
                maximum.Side.GetValueOrDefault() < minimum.Side.GetValueOrDefault());
        return maximumPrecedes ? maximum : minimum;
    }
}
