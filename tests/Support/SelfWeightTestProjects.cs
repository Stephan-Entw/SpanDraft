using SpanDraft.Core.Materials;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Desktop.State;
using static SpanDraft.Tests.ProjectTestSupport;

namespace SpanDraft.Tests;

internal static class SelfWeightTestProjects
{
    internal static Material Steel(double? density = 7850) => new("Steel", Pressure.FromPascals(210e9),
        Pressure.FromPascals(235e6), MaterialStrengthType.Re,
        density is { } rho ? MassDensity.FromKilogramsPerCubicMeter(rho) : null, null);
    internal static EditorDocument Document(bool enabled = false) => new(M(3), Steel(),
        new SpanDraft.Core.Sections.Parametric.RectangleSectionGeometry(M(.1), M(.2)), SectionAxisDesignation.Y, [new(Guid.NewGuid(), M(0), SupportType.Fixed, "A")],
        selfWeight: enabled ? new(Guid.NewGuid(), true) : null);

    internal static readonly Guid ReservedSupport = Guid.NewGuid(), ReservedForce = Guid.NewGuid(), ReservedMoment = Guid.NewGuid(),
        ReservedLoad = Guid.NewGuid(), ReservedRelease = Guid.NewGuid(), LongName = Guid.NewGuid();

    /// <summary>One entity of every kind with a reserved name, plus unaffected names, one longer than three characters.</summary>
    internal static EditorDocument ReservedNames(bool? selfWeight = null, int segments = 1)
    {
        var segment = Document().Segments[0];
        var boundaries = Enumerable.Range(1, segments - 1).Select(i => M(i * 4.0 / segments));
        return new EditorDocument(M(4), boundaries, Enumerable.Range(0, segments).Select(_ => segment with { Id = Guid.NewGuid() }),
            [new(ReservedSupport, M(0), SupportType.Fixed, "g1"), new(LongName, M(4), SupportType.Roller, "Left end")],
            [new EditorPointForce(ReservedForce, M(1.25), Force.FromNewtons(-1000), "g2"),
                new EditorPointForce(Guid.NewGuid(), M(1.5), Force.FromNewtons(-500), "F1"),
                new EditorPointMoment(ReservedMoment, M(2), Moment.FromNewtonMeters(300), "g01")],
            new(nextForceNumber: 1, nextDistributedLoadNumber: 2),
            [new(ReservedLoad, M(0), M(2), ForcePerLength.FromNewtonsPerMeter(-200), "g99")],
            selfWeight is { } enabled ? new(Guid.NewGuid(), enabled) : null,
            [new(ReservedRelease, M(3), selfWeight == true ? "g7" : "g")]);
    }
}
