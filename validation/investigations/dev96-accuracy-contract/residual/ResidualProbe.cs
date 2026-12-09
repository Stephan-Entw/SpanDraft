using SpanDraft.Solver.Kernel;
using Q = SpanDraft.Solver.Kernel.CandidateFraction;

internal static class ResidualProbe
{
    private static readonly Q One = Q.Units(1, 0);
    private static Q Scale(Q value, int exponent) => value * Q.Units(1, exponent);
    private static Q Max(Q a, Q b) => Q.Compare(a, b) >= 0 ? a : b;

    internal static object Run(ManualCompatibleInput input, bool roundedResidual, bool collapse)
    {
        var plan = InstalledSolver.Prepare(input);
        var system = SolverKernel.BuildSystem(InstalledSolver.VerticalInput(input), plan.Scaling.Loads);
        var state = BendingStateSolver.Solve(system, out var context);
        var lu = context!.Lu;
        int n = system.Dimension;
        if (input.Sections.Length != 1 || system.Stations.Length != 3 || input.Primitives.PointMoments.Length != 0 ||
            plan.Scaling.Loads.LinePieces.Length != 0 ||
            system.Stations.Any(s => !s.ElasticW || s.ConstrainsTheta || s.Release))
            throw new InvalidOperationException("The diagnostic handles only the manual three-spring fixtures.");

        // Assemble only the equations of these fixtures, from the exact stored data in SI.
        // Match the existing station order and transform using the existing equilibration exponents.
        Q ei = Q.From(input.Sections[0].E) * Q.From(input.Sections[0].VerticalSecondMoment);
        Q[] a = Enumerable.Repeat(Q.Zero, n*n).ToArray();
        Q[] b = new Q[n];
        int row = 0;
        for (int i = 0; i < system.Stations.Length; i++)
        {
            var station = system.Stations[i];
            Q h = i == 0 ? Q.Zero : Q.From(station.Position) - Q.From(system.Stations[i - 1].Position);
            for (int q = i == 0 ? 2 : 0; q < 4; q++)
            {
                Put(i, q, One);
                if (q == 3)
                    Put(i, 0, Q.From(station.Springs.Translational));
                if (i > 0)
                {
                    Put(i - 1, q, -One);
                    if (q == 0)
                    {
                        Put(i - 1, 1, -h);
                        Put(i - 1, 2, -(h*h / (Q.Units(2, 0)*ei)));
                        Put(i - 1, 3, -(h*h*h / (Q.Units(6, 0)*ei)));
                    }
                    if (q == 1)
                    {
                        Put(i - 1, 2, -(h / ei));
                        Put(i - 1, 3, -(h*h / (Q.Units(2, 0)*ei)));
                    }
                    if (q == 2)
                        Put(i - 1, 3, -h);
                }
                b[row] = q == 3
                    ? Scale(plan.Scaling.Loads.Force(station.Position), state.RS[row] - system.StateExponents[q])
                    : Q.Zero;
                row++;
            }
        }
        if (row != n) throw new InvalidOperationException("Unexpected system dimension.");

        void Put(int station, int component, Q value)
        {
            int col = system.ReducedColumns[4*station + component];
            if (col >= 0)
            {
                int rowComponent = row < 2 ? row + 2 : (row - 2) % 4;
                a[row*n + col] = Scale(value, state.RS[row] + state.CS[col] +
                    system.StateExponents[component] - system.StateExponents[rowComponent]);
            }
        }

        Q[] y = state.Y.Select(Q.From).ToArray();
        Q[] Residual(Q[] matrix, Q[] rhs) => Enumerable.Range(0,n).Select(i =>
            Enumerable.Range(0,n).Aggregate(rhs[i], (r,j) => r - matrix[i*n+j]*y[j])).ToArray();
        var roundedA = state.S.Select(Q.From).ToArray();
        var roundedB = state.SB.Select(Q.From).ToArray();
        // One correction from the existing factorization. The exact sum retains both Binary64 parts.
        Q[] residual = roundedResidual ? Residual(roundedA, roundedB) : Residual(a,b);
        double[] correction = lu.Solve(residual.Select(r => r.Round()).ToArray());
        for (int i = 0; i < n; i++)
        {
            y[i] += Q.From(correction[i]);
            if (collapse) y[i] = Q.From(y[i].Round());
        }

        // Diagnostic inverse bound using existing LU basis solves. Certifies the exact model independently of
        // how the candidate was computed. This dense check is intentionally limited to the small fixtures.
        var inverseColumns = Enumerable.Range(0,n).Select(j =>
            lu.Solve(Enumerable.Range(0,n).Select(i => i == j ? 1d : 0d).ToArray()).Select(Q.From).ToArray()).ToArray();
        Q defect = Q.Zero, norm = Q.Zero;
        for (int i = 0; i < n; i++)
        {
            Q defectRow = Q.Zero, inverseRow = Q.Zero;
            for (int j = 0; j < n; j++)
            {
                var cell = Enumerable.Range(0,n).Aggregate(i == j ? One : Q.Zero,
                    (r,k) => r - inverseColumns[k][i]*a[k*n+j]);
                defectRow += cell.Abs();
                inverseRow += inverseColumns[j][i].Abs();
            }
            defect = Max(defect, defectRow);
            norm = Max(norm, inverseRow);
        }
        if (Q.Compare(defect, One) >= 0) throw new InvalidOperationException("Exact contraction failed.");
        Q error = norm * Residual(a,b).Select(r => r.Abs()).Aggregate(Max) / (One - defect);

        Q State(int station, int q, bool errorBound = false)
        {
            int col = system.ReducedColumns[4*station+q];
            return col < 0 ? Q.Zero : Scale(errorBound ? error : y[col], state.CS[col]+system.StateExponents[q]);
        }

        var moments = new List<(Q Value, Q Error)>();
        var shears = new List<(Q Value, Q Error)>();
        var displacements = new List<(Q Value, Q Error)>();
        var pieces = new List<object>();
        var resultantPieces = new List<ResultantPiece>();
        var stressPieces = new List<StressPiece>();
        Q modulus = Q.From(((ManualSection)input.Sections[0]).PositiveSectionModulus);
        bool monotone = true;
        for (int i = 0; i < 2; i++)
        {
            var h = Q.From(system.Stations[i+1].Position)-Q.From(system.Stations[i].Position);
            Q[] values = Enumerable.Range(0,4).Select(q => State(i,q)).ToArray();
            Q[] errors = Enumerable.Range(0,4).Select(q => State(i,q,true)).ToArray();
            var (w,t,m,v) = (values[0],values[1],values[2],values[3]);
            var (ew,et,em,ev) = (errors[0],errors[1],errors[2],errors[3]);
            moments.Add((m,em));
            moments.Add((m+h*v,em+h*ev));
            shears.Add((v,ev));
            displacements.Add((w,ew));
            Q h2 = h*h;
            displacements.Add((w+h*t+h2*m/(Q.Units(2,0)*ei)+h2*h*v/(Q.Units(6,0)*ei),
                ew+h*et+h2*em/(Q.Units(2,0)*ei)+h2*h*ev/(Q.Units(6,0)*ei)));
            monotone &= Q.Compare(t+et+(h*(m.Abs()+em)+h2*(v.Abs()+ev)/2)/ei,Q.Zero) < 0;
            double a0 = system.Stations[i].Position, b0 = system.Stations[i+1].Position;
            ExactInterval Box(Q value, Q bound) => new(value-bound,value+bound);
            ExactVector Vertical(Q value, Q bound) => new(ExactInterval.Zero,Box(value,bound));
            resultantPieces.Add(new(a0,b0,0,
                [Vertical(w,ew),Vertical(h*t,h*et),Vertical(h2*m/(Q.Units(2,0)*ei),h2*em/(Q.Units(2,0)*ei)),
                    Vertical(h2*h*v/(Q.Units(6,0)*ei),h2*h*ev/(Q.Units(6,0)*ei))],
                [Vertical(m,em),Vertical(h*v,h*ev)],[Vertical(v,ev)]));
            ExactVector ManualStress(Q value, Q bound) => new(Box(-value/modulus,bound/modulus),Box(value/modulus,bound/modulus));
            stressPieces.Add(new(a0,b0,[ManualStress(m,em),ManualStress(h*v,h*ev)],ManualSupport.Instance));
            pieces.Add(new { start=system.Stations[i].Position, end=system.Stations[i+1].Position,
                w=Raw(w), theta=Raw(t), m=Raw(m), v=Raw(v), errors=errors.Select(Raw) });
        }

        object? existingSearch = null;
        if (!roundedResidual && !collapse)
        {
            var fields = BendingFields.From(state);
            var reactions = BendingReactions.Calculate(state, context);
            var quality = BendingOutputQuality.Evaluate(state, fields, system.EventStations, reactions, context);
            Q Tolerance(int component) => Q.From(quality.ScalesLowSI[component]) / 100_000_000;
            var resultants = new[] { ResultantQuantity.Displacement, ResultantQuantity.ShearForce, ResultantQuantity.BendingMoment }
                .Zip(new[] { 0, 3, 2 }, (quantity, component) =>
                {
                    var c = ResultantSearch.Find(resultantPieces,Tolerance(component),ResultantSearch.SplitBudget(2),
                        quantity:quantity,accept:EngineeringAccuracy.RelativeWitness);
                    var p = resultantPieces[c.Piece];
                    Q local = (Q.From(c.Position)-Q.From(p.Start))/(Q.From(p.End)-Q.From(p.Start));
                    double nominal = ExactVector.Polynomial(p.Coefficients(quantity),local).Z.Midpoint.Abs().Round();
                    double lower = ResultantDisplacement.Roots(c.LowerSquared).Floor;
                    double upper = ResultantDisplacement.Roots(c.UpperSquared).Ceiling;
                    return new { lower, upper, nominal, c.Splits,
                        accepted=EngineeringAccuracy.RelativeMaximum(nominal,lower,upper) };
                }).ToArray();
            var stress = new[] { 1, -1 }.Select(sign =>
            {
                var c = StressSearch.Find(stressPieces,sign,Tolerance(2)/modulus,ResultantSearch.SplitBudget(2));
                var p = resultantPieces[c.Piece];
                Q local = (Q.From(c.Position)-Q.From(p.Start))/(Q.From(p.End)-Q.From(p.Start));
                double publishedMoment = ExactVector.Polynomial(p.Moment,local).Z.Midpoint.Round();
                var side = ((StressWitness.Manual)c.Witness).Side;
                Q stressAtPublishedMoment = Q.From(publishedMoment)/modulus;
                if (side == ManualStressSide.Positive) stressAtPublishedMoment = -stressAtPublishedMoment;
                return new { lower=Raw(c.Lower),upper=Raw(c.Upper),
                    nominal=(Q.Units(sign,0)*stressAtPublishedMoment).Round(), publishedMoment,
                    position=c.Position, fieldSide=c.Side.ToString(), c.Piece, side=side.ToString(), c.Splits };
            }).ToArray();
            existingSearch = new { resultants, stress };
        }

        return new { roundedResidual, collapse, defect=defect.Round(), stateError=error.Round(),
            roundedDifference = a.Zip(roundedA, (x,z) => (x-z).Abs()).Aggregate(Max).Round(),
            maxCorrection=correction.Select(Math.Abs).Max(), monotone, pieces, existingSearch,
            w=Certificate(displacements), m=Certificate(moments), v=Certificate(shears),
            stress=Certificate(moments.Select(p => (p.Value/modulus,p.Error/modulus))) };
    }

    private static string Raw(Q value) => $"{value.Numerator}/{value.Denominator}*2^{value.Exponent}";

    private static object Certificate(IEnumerable<(Q Value, Q Error)> samples)
    {
        var values = samples.ToArray();
        var winner = values.Select((p,i) => (p.Value,p.Error,i)).Aggregate((a,b) =>
            Q.Compare(b.Value.Abs()-b.Error,a.Value.Abs()-a.Error) > 0 ? b : a);
        Q lower = Max(Q.Zero,winner.Value.Abs()-winner.Error);
        Q upper = values.Select(p => p.Value.Abs()+p.Error).Aggregate(Max);
        return new { lower=Raw(lower), upper=Raw(upper), nominal=winner.Value.Abs().Round(), witness=winner.i };
    }
}
