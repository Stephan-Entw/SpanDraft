using SpanDraft.Core.Sections;

namespace SpanDraft.Core.Beams;

/// <summary>One confirmed section of a beam: its definition and its mechanical bending state.</summary>
public readonly record struct SectionDescription(ISectionDefinition Section, SegmentBending Bending);

/// <summary>Why a section description does not belong to a beam contract.</summary>
public enum BendingIncompatibility
{
    UnknownMechanics,
    /// <summary>The description is missing, or its bending state is of an unknown kind.</summary>
    UnsupportedDescription,
    /// <summary>The section does not provide the selected axis.</summary>
    MissingAxis,
    /// <summary>Global bending knows an axis description only for a manual section.</summary>
    AxisSectionNotManual,
    InstalledSectionNotGeometric,
    InstalledInLegacyPlanar,
    /// <summary>A coupled geometric section next to a manual one: the model lacks the lateral data of the latter.</summary>
    CoupledWithManual
}

/// <summary>One reason with the zero-based index of the description, -1 for a reason of the whole beam.</summary>
public readonly record struct BendingIssue(BendingIncompatibility Reason, int Index);

/// <summary>
/// The single compatibility rule of a beam contract (docs/AUTOMATIC_BENDING_COMPATIBILITY.md, sections 1 and 3.1),
/// shared by the domain, persistence and the editor. It reads only the confirmed section descriptions: no loads,
/// supports, solve or numerical range. The coupling of a geometric section is the structural state of its authoritative
/// installed tensor, never a projected product moment or a tolerance. An empty chain is unconstrained.
/// </summary>
public sealed class BendingCompatibility
{
    private BendingCompatibility(List<BendingIssue> issues, bool hasManual, bool hasCoupled)
    {
        Issues = issues.AsReadOnly();
        HasManual = hasManual;
        HasCoupled = hasCoupled;
    }

    public IReadOnlyList<BendingIssue> Issues { get; }
    public bool IsValid => Issues.Count == 0;
    /// <summary>Global bending only: at least one section is manual.</summary>
    public bool HasManual { get; }
    /// <summary>Global bending only: at least one geometric section couples y and z.</summary>
    public bool HasCoupled { get; }

    public static BendingCompatibility Evaluate(BeamMechanics mechanics, IEnumerable<SectionDescription> sections)
    {
        ArgumentNullException.ThrowIfNull(sections);
        var issues = new List<BendingIssue>();
        if (!Enum.IsDefined(mechanics))
        {
            issues.Add(new(BendingIncompatibility.UnknownMechanics, -1));
            return new(issues, false, false);
        }

        bool hasManual = false;
        var coupled = new List<int>();
        int index = 0;
        foreach (SectionDescription description in sections)
        {
            switch (description.Bending)
            {
                case SegmentBending.PlanarAxis planar when description.Section is not null:
                    if (description.Section.Axes.All(axis => axis.AxisDesignation != planar.Axis))
                        issues.Add(new(BendingIncompatibility.MissingAxis, index));
                    else if (mechanics == BeamMechanics.GlobalBending)
                    {
                        if (IsManual(description.Section))
                            hasManual = true;
                        else
                            issues.Add(new(BendingIncompatibility.AxisSectionNotManual, index));
                    }
                    break;
                case SegmentBending.InstalledGeometry installed when description.Section is not null:
                    if (mechanics == BeamMechanics.LegacyPlanar)
                        issues.Add(new(BendingIncompatibility.InstalledInLegacyPlanar, index));
                    else if (description.Section is not IGeometricSectionDefinition geometric)
                        issues.Add(new(BendingIncompatibility.InstalledSectionNotGeometric, index));
                    else if (!InstalledSectionTensor.For(geometric, installed.Installation).IsDecoupled)
                        coupled.Add(index);
                    break;
                default:
                    issues.Add(new(BendingIncompatibility.UnsupportedDescription, index));
                    break;
            }
            index++;
        }

        if (hasManual)
            issues.AddRange(coupled.Select(i => new BendingIssue(BendingIncompatibility.CoupledWithManual, i)));
        return new(issues, hasManual, coupled.Count > 0);
    }

    /// <summary>
    /// A genuinely manual section: supplied properties without geometry. The historical <see cref="CustomSection"/> is
    /// the one-axis form of it; the other historical section types describe shapes and are not manual.
    /// </summary>
    public static bool IsManual(ISectionDefinition section) => section is ManualSectionDefinition or CustomSection;
}
