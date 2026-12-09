namespace SpanDraft.Solver.Kernel;

internal readonly record struct ResultantAccuracyScales(CandidateFraction Displacement, CandidateFraction Shear, CandidateFraction Moment)
{
    internal static ResultantAccuracyScales Create(InstalledResult result)
    {
        var input = result.Snapshot;
        var length = CandidateFraction.From(input.Length);
        var excitation = result.Loads.EffectiveExcitation(input.Length, input.Stations());
        var stiffness = CandidateFraction.Zero;
        void Include(double e, double i)
        {
            var value = CandidateFraction.From(e) * CandidateFraction.From(i);
            if (CandidateFraction.Compare(value, stiffness) > 0) stiffness = value;
        }
        if (input is ManualCompatibleInput manual)
            foreach (var section in manual.Sections) Include(section.E, section.VerticalSecondMoment);
        else
            foreach (var section in ((InstalledMechanicalInput)input).Sections)
            {
                if (result.Path == InstalledPath.Coupled) { Include(section.E, section.I1); Include(section.E, section.I2); }
                else Include(section.E, InstalledClassification.VerticalSecondMoment(section));
            }
        return new(excitation * length * length * length / stiffness, excitation, excitation * length);
    }
}
