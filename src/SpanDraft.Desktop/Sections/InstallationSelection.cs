using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.Presentation;
using SpanDraft.Desktop.State;
using SpanDraft.Desktop.ViewModels;

namespace SpanDraft.Desktop.Sections;

/// <summary>
/// An installation that had to differ from the expected one, which is the present installation or 0° for a new section, because
/// another segment admits decoupled bending only.
/// </summary>
internal sealed record InstallationAdjustment(SectionInstallation From, SectionInstallation To)
{
    internal static InstallationAdjustment? Of(SectionInstallation? expected, SectionInstallation chosen) =>
        (expected ?? SectionInstallation.Zero) is var from && from != chosen ? new(from, chosen) : null;

    /// <summary>The announcement with both angles; null if they read the same, because then nothing visible has changed.</summary>
    internal string? Text(string format, ResultPresentationOptions presentation)
    {
        string from = QuantityFormatter.FormatInstallationAngle(From.Radians, presentation);
        string to = QuantityFormatter.FormatInstallationAngle(To.Radians, presentation);
        return from == to ? null : string.Format(System.Globalization.CultureInfo.CurrentCulture, format, from, to);
    }
}

/// <summary>An orientation offered with a picture of the section.</summary>
internal sealed record InstallationPreset(SectionInstallation Installation, string Label, bool IsAllowed);

internal static class InstallationSelection
{
    /// <summary>Whether turning a section changes anything, its picture or its bending. It does not for bars and concentric tubes.</summary>
    internal static bool IsRelevant(ISectionDefinition section) =>
        SectionDefinitionCompatibility.Normalize(section) is not IGeometricSectionDefinition geometry ||
        !RotationalSymmetry.Of(geometry).IsRound || !ContinuouslyCompatible(geometry);

    /// <summary>
    /// The number of quarter turns after which a section looks the same again: 1, 2 or 4.
    /// </summary>
    internal static int Period(IGeometricSectionDefinition geometry) => 4 / Math.Min(4, RotationalSymmetry.Of(geometry).Folds);

    /// <summary>
    /// The orientations worth a picture: those that differ to the eye, whatever form the section has. Every other angle
    /// can still be entered and stays as it is stored.
    /// </summary>
    /// <param name="isAllowed">Whether the other segments admit an orientation.</param>
    internal static IReadOnlyList<InstallationPreset> Presets(IGeometricSectionDefinition geometry, Func<SectionInstallation, bool> isAllowed)
    {
        var symmetry = RotationalSymmetry.Of(geometry);
        var candidates = Enumerable.Range(0, Period(geometry))
            .Select(turn => (Angle: SectionInstallation.Zero.AddQuarterTurns(turn), Label: $"{90 * turn}°")).ToList();
        if (symmetry.Folds >= 4) candidates.Add((SectionInstallation.FromRadians(Math.PI / 4), "45°"));
        // An angle section and a coupled contour are bent about their principal axes. In a shape that a quarter turn keeps, only
        // the rounding of its coordinates gives these axes a direction. It matters where nothing else is allowed.
        bool upright = isAllowed(SectionInstallation.Zero);
        if (symmetry.Folds < 4 || !upright)
            foreach (var axis in geometry.Axes.Select(axis => axis.AxisDesignation).Where(axis => axis is SectionAxisDesignation.U or SectionAxisDesignation.V))
                candidates.Add((SectionInstallation.FromPlanarAxis(geometry, axis), axis.ToString()));

        var presets = new List<InstallationPreset>();
        foreach (var (angle, label) in candidates)
        {
            var preset = new InstallationPreset(angle, label, isAllowed(angle));
            int same = presets.FindIndex(other => symmetry.Contains(angle.Radians - other.Installation.Radians));
            if (same < 0) presets.Add(preset);
            // Of two orientations that look the same, the one that can be chosen.
            else if (preset.IsAllowed && !presets[same].IsAllowed) presets[same] = preset;
        }
        return presets;
    }

    // A new form starts upright unless manual sections require principal-axis alignment.
    // Keep an existing compatible installation, including its exact quarter-turn parts.
    internal static SectionInstallation Initial(IGeometricSectionDefinition geometry, bool hasManual,
        SectionInstallation? existing = null)
    {
        var angle = existing ?? SectionInstallation.Zero;
        if (!hasManual || InstalledSectionTensor.For(geometry, angle).IsDecoupled) return angle;
        if (angle != SectionInstallation.Zero && InstalledSectionTensor.For(geometry, SectionInstallation.Zero).IsDecoupled)
            return SectionInstallation.Zero;
        return SectionInstallation.FromRadians(geometry.GeometryProperties.PrincipalAxisAngleRadians).Negated();
    }

    // The installation a definition gets without anybody choosing one: the standard orientation above, otherwise the first
    // decoupled one the chain accepts; null when the chain accepts none.
    internal static SectionInstallation? Compatible(IGeometricSectionDefinition geometry, bool hasManual,
        SectionInstallation? existing, Func<SectionInstallation, bool> fits)
    {
        var initial = Initial(geometry, hasManual, existing);
        if (fits(initial)) return initial;
        foreach (var candidate in Decoupled(geometry, existing)) if (fits(candidate)) return candidate;
        return null;
    }

    internal static bool RequiresDiscrete(bool hasManual, ISectionDefinition? section) =>
        hasManual && section is IGeometricSectionDefinition geometry && !ContinuouslyCompatible(geometry);

    private static bool ContinuouslyCompatible(IGeometricSectionDefinition section)
    {
        var tensor = InstalledSectionTensor.For(section, SectionInstallation.Zero);
        // The normalized coupling is largest at equal direction components.
        return InstalledSectionTensor.IsRoundoffCoupling(tensor.I1.MetersToTheFourth, tensor.I2.MetersToTheFourth, 1, 1);
    }

    internal static InstallationChoice Nearest(IReadOnlyList<InstallationChoice> choices, double degrees) =>
        choices.MinBy(c => Math.Abs(Math.IEEERemainder(c.Installation.Radians * 180 / Math.PI - degrees, 360)))!;

    internal static InstallationChoice Step(IReadOnlyList<InstallationChoice> choices, double current, int direction) =>
        direction > 0 ? choices.FirstOrDefault(c => c.Installation.Radians > current) ?? choices[0]
            : choices.LastOrDefault(c => c.Installation.Radians < current) ?? choices[^1];

    /// <summary>
    /// The angles a slider offers beside the whole degrees: the presets between them, which are the principal axes, and their quarter turns.
    /// </summary>
    internal static IReadOnlyList<SectionInstallation> SpecialAngles(IEnumerable<InstallationPreset> presets) =>
        [.. presets.Select(preset => preset.Installation).Where(angle => Math.Abs(Degrees(angle) - Math.Round(Degrees(angle))) > SameAngle)
            .SelectMany(angle => Enumerable.Range(0, 4).Select(angle.AddQuarterTurns))
            .DistinctBy(angle => angle.Radians).OrderBy(angle => angle.Radians)];

    /// <summary>
    /// The angle a slider stands for at this position: a whole degree or a special angle. The multiples of 15 degrees and the
    /// special angles attract the thumb within one pixel, because a short slider has less than one pixel for a degree.
    /// </summary>
    /// <param name="pixel">The degrees one pixel stands for; 0 without a pointer.</param>
    internal static SectionInstallation SliderAngle(IReadOnlyList<SectionInstallation> special, double degrees, double pixel)
    {
        var marked = Nearest(15);
        return Distance(marked) <= pixel ? marked : Nearest(1);

        double Distance(SectionInstallation angle) => Math.Abs(Math.IEEERemainder(Degrees(angle) - degrees, 360));
        SectionInstallation Nearest(int step) => special.Append(FromDegrees(Math.Round(degrees / step) * step)).MinBy(Distance);
    }

    /// <summary>The next whole degree or special angle in this direction, and the degrees it is shown with, at most 180.</summary>
    internal static (SectionInstallation Angle, double Degrees) NextSliderAngle(IReadOnlyList<SectionInstallation> special, double degrees, int direction)
    {
        double next = Math.Clamp(direction > 0 ? Math.Floor(degrees + SameAngle) + 1 : Math.Ceiling(degrees - SameAngle) - 1, -180, 180);
        foreach (var angle in direction > 0 ? special : special.Reverse())
            if ((Degrees(angle) - degrees) * direction > SameAngle && (next - Degrees(angle)) * direction > SameAngle)
                return (angle, Degrees(angle));
        return (FromDegrees(next), next);
    }

    // Far below every angle that can be told apart, and far above the rounding of a conversion.
    private const double SameAngle = 1e-9;
    private static double Degrees(SectionInstallation angle) => angle.Radians * 180 / Math.PI;
    // Converted like an entered number. A product of doubles would show some whole degrees with a remainder.
    private static SectionInstallation FromDegrees(double degrees) =>
        SectionInstallation.FromRadians((PresentationNumber.FromDouble(degrees) * UnitCatalog.Degree.Scale).ToDouble());

    // The other sections already form a valid chain with a manual section. Only
    // this tensor can introduce coupling. The full chain is checked on commit.
    internal static IReadOnlyList<InstallationChoice> Choices(IGeometricSectionDefinition geometric,
        SectionInstallation? existing, ResultPresentationOptions presentation) =>
        Decoupled(geometric, existing)
            .Select(angle => new InstallationChoice(angle, QuantityFormatter.FormatInstallationAngle(angle.Radians, presentation)))
            .ToArray();

    private static IEnumerable<SectionInstallation> Decoupled(IGeometricSectionDefinition geometric, SectionInstallation? existing)
    {
        var bases = geometric.Axes.Select(a => SectionInstallation.FromPlanarAxis(geometric, a.AxisDesignation))
            .Prepend(SectionInstallation.Zero);
        return (existing is { } current ? new[] { current } : [])
            .Concat(bases.SelectMany(angle => Enumerable.Range(0, 4).Select(angle.AddQuarterTurns)))
            .Distinct()
            .Where(angle => InstalledSectionTensor.For(geometric, angle).IsDecoupled)
            .OrderBy(installation => installation.Radians)
            .DistinctBy(installation => installation.Radians);
    }
}
