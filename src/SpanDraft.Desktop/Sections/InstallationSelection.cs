using SpanDraft.Core.Beams;
using SpanDraft.Core.Sections;
using SpanDraft.Desktop.Presentation;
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

internal static class InstallationSelection
{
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
