using SpanDraft.Core.Units;
using SpanDraft.Solver.Kernel;

namespace SpanDraft.Solver;

/// <summary>A one-sided limit at a node. Both sides agree in an element's interior.</summary>
public enum EvaluationSide { Left, Right }

/// <summary>
/// Analytical fields at x: u rightwards, w upwards, θ = dw/dx in radians.
/// N is positive in tension; M is positive in sagging; V = dM/dx.
/// These internal signs are distinct from the signs of applied forces and moments.
/// </summary>
public sealed class BeamSectionResult
{
    internal BeamSectionResult(Length position, double axialDisplacement, double transverseDisplacement,
        double rotationRadians, double axialForce, double shearForce, double bendingMoment)
    {
        NumericalGuard.AllFinite([axialDisplacement, transverseDisplacement, rotationRadians,
            axialForce, shearForce, bendingMoment], "Section result");
        Position = position;
        AxialDisplacement = Displacement.FromMeters(axialDisplacement);
        TransverseDisplacement = Displacement.FromMeters(transverseDisplacement);
        RotationRadians = rotationRadians;
        AxialForce = Force.FromNewtons(axialForce);
        ShearForce = Force.FromNewtons(shearForce);
        BendingMoment = Moment.FromNewtonMeters(bendingMoment);
    }

    /// <summary>
    /// The fields of an installed beam at x: the historical members are the vertical aliases (w = wz, rotation = psiZ,
    /// V = Vz, M = My) and the directional members hold both directions. u and N are exactly zero.
    /// </summary>
    internal BeamSectionResult(Length position, CoupledOutputField field)
        : this(position, 0, field[CoupledComponent.Wz].Value, field[CoupledComponent.PsiZ].Value, 0,
            field[CoupledComponent.Vz].Value, field[CoupledComponent.My].Value)
    {
        NumericalGuard.AllFinite(field.Components.Select(c => c.Value), "Section result");
        DisplacementY = Displacement.FromMeters(field[CoupledComponent.Wy].Value);
        DisplacementZ = TransverseDisplacement;
        SlopeY = field[CoupledComponent.PsiY].Value;
        SlopeZ = RotationRadians;
        ShearForceY = Force.FromNewtons(field[CoupledComponent.Vy].Value);
        ShearForceZ = ShearForce;
        BendingMomentZ = Moment.FromNewtonMeters(field[CoupledComponent.Mz].Value);
        BendingMomentY = BendingMoment;
    }

    public Length Position { get; }
    public Displacement AxialDisplacement { get; }
    public Displacement TransverseDisplacement { get; }
    public double RotationRadians { get; }
    public Force AxialForce { get; }
    public Force ShearForce { get; }
    public Moment BendingMoment { get; }

    /// <summary>The lateral displacement wy of an installed beam; null for a planar beam, where it is not modeled.</summary>
    public Displacement? DisplacementY { get; }

    /// <summary>The vertical displacement wz of an installed beam; null for a planar beam.</summary>
    public Displacement? DisplacementZ { get; }

    /// <summary>The slope psiY = dwy/dx in radians of an installed beam; null for a planar beam.</summary>
    public double? SlopeY { get; }

    /// <summary>The slope psiZ = dwz/dx in radians of an installed beam; null for a planar beam.</summary>
    public double? SlopeZ { get; }

    /// <summary>The lateral shear force Vy = dMz/dx of an installed beam; null for a planar beam.</summary>
    public Force? ShearForceY { get; }

    /// <summary>The vertical shear force Vz = dMy/dx of an installed beam; null for a planar beam.</summary>
    public Force? ShearForceZ { get; }

    /// <summary>The bending moment Mz of the lateral bending (m_y) of an installed beam; null for a planar beam.</summary>
    public Moment? BendingMomentZ { get; }

    /// <summary>The bending moment My of the vertical bending (m_z) of an installed beam; null for a planar beam.</summary>
    public Moment? BendingMomentY { get; }
}
