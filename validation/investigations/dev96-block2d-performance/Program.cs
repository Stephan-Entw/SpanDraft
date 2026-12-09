using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using SpanDraft.Analysis;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Releases;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;
using SpanDraft.Engineering;
using SpanDraft.Solver;
using SpanDraft.Solver.Kernel;

// DEV-96 2D.2: opt-in, single-threaded, temporary investigative runner.
// Same source and input catalog in every detached checkout. No production instrumentation.
internal static class Program
{
    private sealed record Scenario(string Id, BeamModel Beam, string Kind, bool Measure, bool PrepareOnly = false);
    private sealed record Sample(double PrepareMs, long PrepareBytes, double SolveMs, long SolveBytes,
        double EngineeringMs, long EngineeringBytes, double TotalMs, long TotalBytes);
    private sealed record PrepSample(double Ms, long Bytes);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly EulerBernoulliBeamSolver Solver = new();
    private static Length L(double x) => Length.FromMeters(x);
    private static PointForce F(double x, double f) => new(L(x), Force.FromNewtons(f));
    private static PointMoment C(double x, double c) => new(L(x), Moment.FromNewtonMeters(c));
    private static DistributedLoad Q(double a, double b, double q0, double q1) => new(L(a), L(b),
        ForcePerLength.FromNewtonsPerMeter(q0), ForcePerLength.FromNewtonsPerMeter(q1));
    private static Support Spring(double x, double? kw, double? kr, bool rigid = false) => Support.CreateSpring(L(x),
        kw is double k ? TranslationalStiffness.FromNewtonsPerMeter(k) : null,
        kr is double r ? RotationalStiffness.FromNewtonMetersPerRadian(r) : null, rigid);
    private static Material Mat(double e = 210e9, double strength = 235e6) => new("Reference", Pressure.FromPascals(e),
        Pressure.FromPascals(strength), MaterialStrengthType.Re);
    private static ManualSectionDefinition Manual(double i, double w, double a = 1) => new(Area.FromSquareMeters(a),
        new ManualSectionAxis(SectionAxisDesignation.Y, SecondMomentOfArea.FromMetersToTheFourth(i), SectionModulus.FromCubicMeters(w)));
    private static BeamSegment Geom(double a, double b, Material mat, IGeometricSectionDefinition shape, double angle) =>
        new(L(a), L(b), mat, shape, new SegmentBending.InstalledGeometry(SectionInstallation.FromRadians(angle)));
    private static BeamSegment Tab(double a, double b, Material mat, ManualSectionDefinition shape) =>
        new(L(a), L(b), mat, shape, SectionAxisDesignation.Y);
    private static BeamModel Beam(double l, IEnumerable<BeamSegment> s, IEnumerable<Support> supports,
        IEnumerable<BeamLoad> loads, IEnumerable<MomentRelease>? releases = null) =>
        new(BeamMechanics.GlobalBending, L(l), s, supports, loads, releases);
    private static Support Fixed(double x) => new(L(x), SupportType.Fixed);
    private static Support Pin(double x) => new(L(x), SupportType.Pinned);
    private static Support Roll(double x) => new(L(x), SupportType.Roller);

    private static Scenario Ordinary(int n, string path)
    {
        double span = n == 1 ? 6 : n == 4 ? 3 : 1;
        double l = n * span;
        var segments = new List<BeamSegment>();
        var loads = new List<BeamLoad>();
        for (int i = 0; i < n; i++)
        {
            double a = i * span, b = (i + 1) * span;
            var shape = new RectangularHollowSectionGeometry(L(n == 14 ? .06 : .15),
                L((n == 14 ? .10 : .30) + (i % 2) * .02), L(.004), L(.006));
            // Fixed benchmark geometry; manually compatible cases use the same selected physical A/I/W.
            if (path == "manual" && (n == 1 || i % 2 == 0))
            {
                var axis = shape.GetAxis(SectionAxisDesignation.Y);
                segments.Add(Tab(a, b, Mat(), Manual(axis.SecondMomentOfArea.MetersToTheFourth,
                    Math.Min(axis.PositiveSectionModulus.CubicMeters, axis.NegativeSectionModulus.CubicMeters), shape.Area.SquareMeters)));
            }
            else segments.Add(Geom(a, b, Mat(), shape, path == "coupled" ? .4 + .05 * (i % 3) : 0));
            loads.Add(F(a + span / 2, -10000 - i * 500));
            loads.Add(Q(a + span / 8, b - span / 8, -2000 - i * 100, -1500 - i * 100));
            if (i % 2 == 1) loads.Add(C(a + span * .75, 2500));
        }
        return new($"ordinary-{n}-{path}", Beam(l, segments,
            Enumerable.Range(0, n + 1).Select(i => i == 0 ? Pin(0) : Roll(i * span)), loads), "ordinary", true);
    }

    private static Scenario ProofLong(int n)
    {
        // End springs; no net line load or off-support force. Rational compliance denominators grow.
        // Preparation only: these are cost/termination probes, not normal interactive beams.
        var segments = Enumerable.Range(0, n).Select(i => Geom(i, i + 1,
            Mat(210e9 + 1e6 * i), new RectangleSectionGeometry(L(.04 + i * .000125), L(.08 + i * .00025)),
            .13 + .011 * i)).ToArray();
        return new($"proof-{n}", Beam(n, segments,
            [Spring(0, null, 2e5, true), Spring(n, null, 3e5, true)], [C(0, -200), C(n, 240)]),
            "proof-cost", true, true);
    }

    private static Scenario EndSprings(string id, double rightK, double rightC, string kind, bool measure = false)
    {
        // E*I=8192, L=2; k_left=8192 and moments -16,+rightC. Exact dyadic inputs.
        // Same dimensionless problem as EI=1 but small deflections and realistic stiffness.
        var b = Beam(2, [Tab(0, 2, Mat(Math.ScaleB(1,37)), Manual(Math.ScaleB(1,-24), Math.ScaleB(1,-20), .002))],
            [Spring(0, null, 8192, true), Spring(2, null, rightK, true)], [C(0, -16), C(2, rightC)]);
        return new(id,b,kind,measure);
    }
    private static Scenario Affine(string id, string path, double delta = 0)
    {
        var mat = Mat(Math.ScaleB(1,37));
        BeamSegment segment = path == "manual" ? Tab(0, 2, mat, Manual(Math.ScaleB(1,-24), Math.ScaleB(1,-20), .002))
            : Geom(0, 2, mat, new RectangleSectionGeometry(L(.04), L(.08)), path == "coupled" ? .6 : 0);
        // Exactly prescribed spring translations -1/1024, -2/1024, -3/1024 when delta=0.
        double k = 1048576;
        return new(id, Beam(2, [segment], [Spring(0,k,null),Spring(1,k,null),Spring(2,k,null)],
            [F(0,-1024),F(1,-2048),F(2,-3072+delta)]), delta == 0 ? "required" : "boundary", false);
    }
    private static IEnumerable<Scenario> Cases()
    {
        foreach (int n in new[] {1,4,14}) foreach (string path in new[] {"scalar","coupled","manual"}) yield return Ordinary(n,path);
        var bar = Geom(0,2,Mat(),new RectangleSectionGeometry(L(.04),L(.08)),.6);
        var net = new BeamLoad[] {Q(0,2,-1,1)};
        double big = Math.ScaleB(1,55);
        yield return new("net-ramp",Beam(2,[bar],[Fixed(0)],net),"required",true);
        yield return new("cancel-ramp",Beam(2,[bar],[Fixed(0)],[Q(0,2,-big,-big),Q(0,2,big,big),..net]),"required",false);
        yield return new("overlapping-ramps",Beam(2,[bar],[Fixed(0)],
            [Q(0,2,-300,-500),Q(.25,1.5,120,-80),Q(.75,2,-40,80),F(1,-250),C(1.25,45)]),"required",true);
        yield return new("unloaded",Beam(2,[bar],[Fixed(0)],[]),"required",false);
        yield return new("rigid-support-load",Beam(2,[bar],[Fixed(0)],[F(0,-100),C(0,20)]),"required",false);
        yield return new("pure-bending",Beam(2,[bar],[Fixed(0)],[C(2,30)]),"required",false);
        yield return new("unloaded-tail",Beam(2,[Geom(0,1,Mat(),new RectangleSectionGeometry(L(.04),L(.08)),.6),
            Geom(1,2,Mat(),new RectangleSectionGeometry(L(.04),L(.08)),.6)],[Fixed(0)],[F(1,-1000)]),"required",false);
        yield return EndSprings("symmetric-springs",8192,16,"required",true);
        yield return EndSprings("asymmetric-balanced",16384,24,"required",true);
        yield return EndSprings("asymmetric-unbalanced",16384,16,"required");
        foreach (string p in new[] {"manual","scalar","coupled"}) yield return Affine($"affine-{p}",p);
        yield return new("hinge-affine",Beam(2,[bar],[Spring(0,1048576,null),Spring(1,1048576,null),Spring(2,1048576,null)],
            [F(0,-1024),F(1,-2048),F(2,-4096)],[new MomentRelease(L(1))]),"required",false);
        yield return ProofLong(16); yield return ProofLong(64);
        // Boundary families are measured once, never warmed/repeated; report typed refusals without hiding them.
        foreach (int p in new[] {10,20,30,40,52})
        {
            yield return EndSprings($"near-shear-{p}",8192 + Math.ScaleB(8192,-p),16,"boundary");
            yield return Affine($"near-moment-{p}","manual",Math.ScaleB(2048,-p));
        }
        // Asymmetric strength selection with same stress section, varying material strength.
        yield return new("strength-governance",Beam(2,[Tab(0,1,Mat(210e9,500e6),Manual(1e-6,1e-4,.004)),
            Tab(1,2,Mat(210e9,100e6),Manual(1e-6,1e-4,.004))],[Fixed(0)],[F(2,-1000)]),"required",false);
    }

    private static RegularInput Adapt(BeamModel b) => b.HasManualSection ? InstalledBeamModelAdapter.AdaptManualCompatible(b) : InstalledBeamModelAdapter.Adapt(b);
    private static object Prepare(RegularInput i) => i switch
    {
        InstalledMechanicalInput g => InstalledSolver.Prepare(g),
        ManualCompatibleInput m => InstalledSolver.Prepare(m),
        _ => throw new InvalidOperationException("Unknown input")
    };
    private static string PathOf(object p) => p is InstalledPlan g ? g.Path.ToString() : "ScalarWithManual";
    private static double Ms(long a,long b) => (b-a)*1000.0/Stopwatch.Frequency;
    private static PrepSample Prep(RegularInput i)
    {
        long bytes=GC.GetAllocatedBytesForCurrentThread(), t=Stopwatch.GetTimestamp();
        object p=Prepare(i); long end=Stopwatch.GetTimestamp(), b=GC.GetAllocatedBytesForCurrentThread();
        GC.KeepAlive(p); return new(Ms(t,end),b-bytes);
    }
    private static Sample Measure(Scenario s, RegularInput input)
    {
        var p=Prep(input); // separate preparation measurement; not part of or additive to the full solve time
        long b0=GC.GetAllocatedBytesForCurrentThread(), t0=Stopwatch.GetTimestamp();
        BeamSolution solution=Solver.Solve(s.Beam);
        long t1=Stopwatch.GetTimestamp(), b1=GC.GetAllocatedBytesForCurrentThread();
        BeamEngineeringResult r=BeamEngineeringAnalysis.Analyze(solution);
        long t2=Stopwatch.GetTimestamp(), b2=GC.GetAllocatedBytesForCurrentThread();
        GC.KeepAlive(r);
        return new(p.Ms,p.Bytes,Ms(t0,t1),b1-b0,Ms(t1,t2),b2-b1,Ms(t0,t2),b2-b0);
    }
    private static object? ProofDetails(RegularInput input,object p)
    {
#if CURRENT
        NetLoads net=p is InstalledPlan g ? g.Scaling.Loads : ((ManualPlan)p).Scaling.Loads;
        var st=input.Stations(); var events=st.EventStations;
        var forces=events.Where(e=>!net.Force(e.Position).IsZero).ToDictionary(e=>e.Position,e=>net.Force(e.Position),ExactPositionComparer.Instance);
        var moments=events.Where(e=>!net.Moment(e.Position).IsZero).ToDictionary(e=>e.Position,e=>net.Moment(e.Position),ExactPositionComparer.Instance);
        bool line=net.LinePieces.Length!=0;
        // Separate one-off diagnostic. Not necessarily the branch executed by Prepare (fast paths can skip it).
        var m=ZeroFieldProof.Moment(st,forces,moments,line);
        var v=ZeroFieldProof.Shear(st,input,forces,moments,line);
        return new {net.IsZeroBending,net.IsZeroMoment,net.IsZeroShear,diagnosticMoment=m.ToString(),diagnosticShear=v.ToString()};
#else
        return null;
#endif
    }
    private static object Certificate(double value,double lower,double upper,double position,EvaluationSide? side) =>
        new {value,lower,upper,position,side=side?.ToString()};
    private static object Snapshot(BeamAnalysisResult result)
    {
        var e=result.Engineering;
        var w=e.ResultantDisplacement!;
        var stress=e.SegmentAssessments.Select((a,i)=>new {index=i, value=a.MaximumBendingStress.Pascals,
            lower=a.InstalledStress!.MagnitudeLowerBound.Pascals,upper=a.InstalledStress.MagnitudeUpperBound.Pascals,
            strength=result.Beam.Segments[i].Material.YieldStrength.Pascals}).ToArray();
        object? v=null,m=null; int? maximumStressIndex=null;
#if FULL_RESULTANTS
        var r=e.Resultants!;
        v=Certificate(r.ShearForce.Value.Newtons,r.ShearForce.LowerBound.Newtons,r.ShearForce.UpperBound.Newtons,
            r.ShearForce.Position.Meters,r.ShearForce.Side);
        m=Certificate(r.BendingMoment.Value.NewtonMeters,r.BendingMoment.LowerBound.NewtonMeters,r.BendingMoment.UpperBound.NewtonMeters,
            r.BendingMoment.Position.Meters,r.BendingMoment.Side);
        maximumStressIndex=e.MaximumStressSegmentIndex;
#endif
        return new {w=Certificate(w.Value.Meters,w.LowerBound.Meters,w.UpperBound.Meters,w.Position.Meters,w.Side),v,m,
            stress, maximumStress=e.MaximumBendingStress.Pascals, maximumStressIndex, governing=e.GoverningSegmentIndex,
            safety=double.IsPositiveInfinity(e.SafetyFactor)?"Infinity":e.SafetyFactor.ToString("R",System.Globalization.CultureInfo.InvariantCulture)};
    }
    public static int Main(string[] args)
    {
        // One result file per invocation. 'perf' runs only measured fixtures; 'accept' only one analysis per fixture.
        string mode=args[0], output=args[1]; int warm=int.Parse(args[2]), count=int.Parse(args[3]); string filter=args[4];
        if(mode is not ("perf" or "accept") || warm<0 || count<1) throw new ArgumentException("Invalid arguments");
        var rows=new List<object>();
        foreach(var s in Cases().Where(s => (filter=="all"||filter=="standard"&&s.Kind!="boundary"||s.Id==filter) && (mode=="accept"||s.Measure)))
        {
            // Keep expected preparation failures in the report, rather than losing all other rows.
            RegularInput? input=null; object? p=null; string? preparationFailure=null;
            try { input=Adapt(s.Beam); p=Prepare(input); }
            catch (Exception ex) when (ex is KernelFailureException or NumericalRangeException or MechanicalMechanismException or InvalidMechanicalModelException)
            { preparationFailure=ex.GetType().Name+": "+ex.Message; }
            string? path=p is null?null:PathOf(p);
            if(s.PrepareOnly)
            {
                var prep=new List<PrepSample>();
                if(mode=="perf" && p is not null) { for(int i=0;i<warm;i++) Prep(input!); for(int i=0;i<count;i++) prep.Add(Prep(input!)); }
                rows.Add(new {s.Id,s.Kind,path,prepareOnly=true,preparationFailure,proof=mode=="accept"&&p is not null?ProofDetails(input!,p):null,prep});
                continue;
            }
            // For a timing row a preflight must succeed. No timing ratio for rejected cases.
            long t=Stopwatch.GetTimestamp(); var outcome=BeamAnalysis.Analyze(s.Beam,allowInstalledGeometry:true); double elapsed=Ms(t,Stopwatch.GetTimestamp());
            object? proof=mode=="accept" && p is not null && s.Id is ("symmetric-springs" or "asymmetric-balanced" or "asymmetric-unbalanced" or "hinge-affine" or "affine-coupled" or "near-shear-52" or "near-moment-52") ? ProofDetails(input!,p) : null;
            var samples=new List<Sample>(); var prepSamples=new List<PrepSample>();
            if(mode=="perf")
            {
                if(outcome.IsSuccess && p is not null) { for(int i=0;i<warm;i++) Measure(s,input!); for(int i=0;i<count;i++) samples.Add(Measure(s,input!)); }
                else if(p is not null) { for(int i=0;i<warm;i++) Prep(input!); for(int i=0;i<count;i++) prepSamples.Add(Prep(input!)); }
            }
            rows.Add(new {s.Id,s.Kind,path,prepareOnly=false,preparationFailure,success=outcome.IsSuccess,oneShotMs=elapsed,
                failure=outcome.Failure?.Code.ToString(),message=outcome.Failure?.TechnicalMessage,
                result=outcome.Result is {} ok ? Snapshot(ok) : null,proof,samples,prep=prepSamples});
        }
        if(rows.Count==0) throw new ArgumentException("No matching cases");
        using var f=new FileStream(output,FileMode.CreateNew,FileAccess.Write); JsonSerializer.Serialize(f,new {mode,warm,count,
            environment=new {runtime=RuntimeInformation.FrameworkDescription,architecture=RuntimeInformation.ProcessArchitecture.ToString(),
                os=RuntimeInformation.OSDescription,processors=Environment.ProcessorCount,serverGc=System.Runtime.GCSettings.IsServerGC},rows},Json);
        return 0;
    }
}
