namespace SpanDraft.Core.Beams;

/// <summary>The bending representation of one segment, or of the results of one beam (<see cref="BeamModel.BendingMode"/>).</summary>
public enum BendingMode
{
    /// <summary>Scalar bending about one selected section axis in the common plane.</summary>
    PlanarAxis,

    /// <summary>The complete section geometry installed about global x; bending couples y and z.</summary>
    InstalledGeometry
}
