namespace SpanDraft.Core.Beams;

/// <summary>The mechanical bending representation shared by all segments of one beam.</summary>
public enum BendingMode
{
    /// <summary>Scalar bending about one selected section axis in the common plane.</summary>
    PlanarAxis,

    /// <summary>The complete section geometry installed about global x; bending couples y and z.</summary>
    InstalledGeometry
}
