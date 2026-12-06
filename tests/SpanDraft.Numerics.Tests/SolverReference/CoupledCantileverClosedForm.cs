namespace SpanDraft.Tests.SolverReference;

/// <summary>One cantilever segment ending at <paramref name="End"/> with constant E and section tensor J.</summary>
internal sealed record CantileverSegment(SolverExactNumber End, SolverExactNumber YoungsModulus, Symmetric2 J);

/// <summary>
/// Independent closed form for a cantilever fixed at x = 0 and free at x = L with tip force p and tip moment c
/// (docs/COUPLED_BENDING.md). From the jump conditions at the free end, m(x) = p (L − x) + c. On each segment
/// psi' = (E J)⁻¹ m is integrated as an exact polynomial, so no finite-element interpolation is involved.
/// </summary>
internal static class CoupledCantileverClosedForm
{
    internal static (CoupledVector W, CoupledVector Psi) At(IReadOnlyList<CantileverSegment> segments,
        CoupledVector tipForce, CoupledVector tipMoment, SolverExactNumber x)
    {
        if (segments.Count == 0)
            throw new ArgumentException("A cantilever needs at least one segment.", nameof(segments));
        SolverExactNumber length = segments[^1].End;
        if (x.CompareTo(ExactRational.Zero) < 0 || x.CompareTo(length) > 0)
            throw new ArgumentOutOfRangeException(nameof(x));

        CoupledVector w = CoupledVector.Zero, psi = CoupledVector.Zero;
        SolverExactNumber start = ExactRational.Zero;
        foreach (CantileverSegment segment in segments)
        {
            if (segment.End.CompareTo(start) <= 0)
                throw new ArgumentException("Segment ends must increase strictly from zero.", nameof(segments));
            if (start.CompareTo(x) >= 0)
                break;
            SolverExactNumber end = segment.End.CompareTo(x) < 0 ? segment.End : x;
            SolverExactNumber h = ExactRational.Reduced(end - start);
            Symmetric2 flexibility = segment.J.Inverse().Scale(ExactRational.One / segment.YoungsModulus);

            // With s measured from the segment start: m(s) = m0 − p s, m0 = p (L − start) + c.
            CoupledVector m0 = ExactRational.Reduced(length - start) * tipForce + tipMoment;
            SolverExactNumber h2 = ExactRational.Reduced(h * h), h3 = ExactRational.Reduced(h2 * h);
            CoupledVector integral = h * m0 - (h2 / ExactRational.R(2)) * tipForce;
            CoupledVector doubleIntegral = (h2 / ExactRational.R(2)) * m0 - (h3 / ExactRational.R(6)) * tipForce;

            w = w + h * psi + flexibility * doubleIntegral;
            psi = psi + flexibility * integral;
            start = segment.End;
        }
        return (w, psi);
    }

    internal static (CoupledVector W, CoupledVector Psi) Tip(IReadOnlyList<CantileverSegment> segments,
        CoupledVector tipForce, CoupledVector tipMoment) =>
        At(segments, tipForce, tipMoment, segments[^1].End);
}
