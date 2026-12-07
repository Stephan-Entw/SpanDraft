// DEV-96 block 6, B2-F2: scratch-only instrumentation for the direct legacy before/after comparison. Copied into two
// isolated source copies (baseline a4e9d7f and the final state); never part of the product worktree.
using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using SpanDraft.Core.Beams;
using SpanDraft.Core.Loads;
using SpanDraft.Core.Materials;
using SpanDraft.Core.Releases;
using SpanDraft.Core.Sections;
using SpanDraft.Core.Sections.Parametric;
using SpanDraft.Core.Supports;
using SpanDraft.Core.Units;

namespace SpanDraft.Solver.Kernel;

internal static class LegacyCapture
{
    private static readonly string? Root = Environment.GetEnvironmentVariable("SPANDRAFT_LEGACY_CAPTURE");
    private static readonly object Gate = new();
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> Properties = new();

    // Members that exist only in the final API; for a planar solution each must be null (BendingMode: PlanarAxis).
    private static readonly HashSet<string> FinalOnly =
    [
        "BendingMode", "LateralExtrema", "LateralSegmentExtrema", "DisplacementY", "DisplacementZ", "SlopeY", "SlopeZ",
        "SlopeLeftZ", "ReactionForceY", "ReactionForceZ", "ReactionMomentY", "ReactionMomentZ", "ShearForceY",
        "ShearForceZ", "BendingMomentY", "BendingMomentZ"
    ];

    private static double probeTiny = double.Epsilon, probeScale = 4503599627370496.0,
        probeLambda = 2.2250738585072014E-308, probeHalf = 0.5;

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    private static bool IsGradual() =>
        BitConverter.DoubleToUInt64Bits(Volatile.Read(ref probeTiny) * Volatile.Read(ref probeScale)) == 0x0010000000000000UL &&
        BitConverter.DoubleToUInt64Bits(Volatile.Read(ref probeLambda) * Volatile.Read(ref probeHalf)) == 0x0008000000000000UL;

    private sealed class Context
    {
        internal int Violations;
        internal readonly HashSet<object> Visiting = new(ReferenceEqualityComparer.Instance);
    }

    internal static BeamSolution Public(BeamModel beam, Func<BeamModel, BeamSolution> core)
    {
        if (Root is null || beam is null || !IsGradual() || beam.BendingMode != BendingMode.PlanarAxis)
            return core(beam!);
        var context = new Context();
        string input = "public|" + Dump(beam, context);
        var output = new StringBuilder();
        output.Append("adapter=");
        try
        {
            output.Append(DumpInput(BeamModelAdapter.Adapt(beam), context));
        }
        catch (Exception e)
        {
            output.Append(DumpException(e, context));
        }
        output.Append("\nsolution=");
        try
        {
            BeamSolution solution = core(beam);
            output.Append(DumpSolution(solution, context));
            Write("public", input, output.ToString(), context);
            return solution;
        }
        catch (Exception e)
        {
            output.Append(DumpException(e, context));
            Write("public", input, output.ToString(), context);
            throw;
        }
    }

    internal static BendingResult Kernel(MechanicalInput input, Func<MechanicalInput, BendingResult> core)
    {
        if (Root is null || input is null || !IsGradual())
            return core(input!);
        var context = new Context();
        string key = "kernel|" + DumpInput(input, context);
        try
        {
            BendingResult result = core(input);
            Write("kernel", key, DumpResult(result, context), context);
            return result;
        }
        catch (Exception e)
        {
            Write("kernel", key, DumpException(e, context), context);
            if (e is ArgumentOutOfRangeException or IndexOutOfRangeException)
                lock (Gate)
                    File.AppendAllText(Path.Combine(Root!, "stacks.txt"), Hash(key) + "\n" + e + "\n\n");
            throw;
        }
    }

    private static string DumpInput(MechanicalInput input, Context context)
    {
        var sb = new StringBuilder();
        foreach (var (name, value) in new (string, object?)[]
                 {
                     ("Length", input.Length), ("Sections", input.Sections), ("Restraints", input.Restraints),
                     ("ElasticRestraints", input.ElasticRestraints), ("MomentReleases", input.MomentReleases),
                     ("PointForces", input.PointForces), ("PointMoments", input.PointMoments), ("LineLoads", input.LineLoads)
                 })
        {
            sb.Append(name).Append('=');
            Dump(value, sb, 0, context);
            sb.Append(';');
        }
        return sb.ToString();
    }

    private static string DumpResult(BendingResult result, Context context)
    {
        var sb = new StringBuilder();
        Dump(result, sb, 0, context);
        sb.Append("\nsamples=");
        foreach (double x in Samples(result.Stations.Select(s => s.Position).ToArray()))
            foreach (FieldSide side in new[] { FieldSide.Left, FieldSide.Right })
            {
                sb.Append(Bits(x)).Append(side).Append(':');
                try
                {
                    Dump(result.EvaluateAt(x, side), sb, 0, context);
                }
                catch (Exception e)
                {
                    sb.Append(DumpException(e, context));
                }
                sb.Append('\n');
            }
        return sb.ToString();
    }

    private static string DumpSolution(BeamSolution solution, Context context)
    {
        var sb = new StringBuilder();
        Dump(solution, sb, 0, context);
        FieldInfo? field = typeof(BeamSolution).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .SingleOrDefault(f => f.FieldType == typeof(BendingResult));
        sb.Append("\nkernel=");
        if (field?.GetValue(solution) is BendingResult result)
            sb.Append(DumpResult(result, context));
        else
            sb.Append("<no kernel result field>");
        foreach (FieldInfo other in typeof(BeamSolution).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
            if (other.FieldType.Name == "InstalledResult" && other.GetValue(solution) is not null)
                context.Violations++;
        sb.Append("\npublicSamples=");
        foreach (double x in Samples(solution.Nodes.Select(n => n.Position.Meters).ToArray()))
            foreach (EvaluationSide side in new[] { EvaluationSide.Left, EvaluationSide.Right })
            {
                sb.Append(Bits(x)).Append(side).Append(':');
                try
                {
                    Dump(solution.EvaluateAt(Length.FromMeters(x), side), sb, 0, context);
                }
                catch (Exception e)
                {
                    sb.Append(DumpException(e, context));
                }
                sb.Append('\n');
            }
        return sb.ToString();
    }

    /// <summary>Every station and one third, the midpoint and nine tenths between consecutive stations.</summary>
    private static IEnumerable<double> Samples(double[] stations)
    {
        foreach (double x in stations)
            yield return x;
        for (int i = 1; i < stations.Length; i++)
            foreach (double share in new[] { 1.0 / 3, 0.5, 0.9 })
                yield return stations[i - 1] + (stations[i] - stations[i - 1]) * share;
    }

    private static string DumpException(Exception e, Context context)
    {
        var sb = new StringBuilder();
        sb.Append("throws ").Append(e.GetType().Name).Append(" \"").Append(e.Message).Append("\" {");
        foreach (PropertyInfo p in e.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public |
                     BindingFlags.NonPublic | BindingFlags.DeclaredOnly).OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            sb.Append(p.Name).Append('=');
            try
            {
                Dump(p.GetValue(e), sb, 0, context);
            }
            catch (TargetInvocationException t)
            {
                sb.Append("throws:").Append(t.InnerException?.GetType().Name);
            }
            sb.Append(';');
        }
        sb.Append('}');
        if (e.InnerException is { } inner)
            sb.Append(" inner: ").Append(DumpException(inner, context));
        return sb.ToString();
    }

    private static string Bits(double x) => BitConverter.DoubleToUInt64Bits(x).ToString("x16", CultureInfo.InvariantCulture);

    private static string Dump(object? value, Context context)
    {
        var sb = new StringBuilder();
        Dump(value, sb, 0, context);
        return sb.ToString();
    }

    private static void Dump(object? value, StringBuilder sb, int depth, Context context)
    {
        switch (value)
        {
            case null:
                sb.Append("null");
                return;
            case double d:
                sb.Append('d').Append(Bits(d));
                return;
            case float f:
                sb.Append('f').Append(BitConverter.SingleToUInt32Bits(f).ToString("x8", CultureInfo.InvariantCulture));
                return;
            case string s:
                sb.Append('"').Append(s).Append('"');
                return;
            case Enum e:
                sb.Append(e.GetType().Name).Append('.').Append(e.ToString());
                return;
            case bool or int or long or uint or ulong or short or ushort or byte or sbyte or char or decimal or BigInteger:
                sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                return;
            case Type or Delegate or MemberInfo or Assembly:
                sb.Append("<skip>");
                return;
        }
        if (depth > 16)
        {
            sb.Append("<deep>");
            return;
        }
        Type type = value.GetType();
        if (value is IEnumerable sequence)
        {
            var items = new List<object?>();
            try
            {
                foreach (object? item in sequence)
                    items.Add(item);
            }
            catch (Exception e)
            {
                sb.Append("<enumeration throws ").Append(e.GetType().Name).Append('>');
                return;
            }
            sb.Append('[');
            foreach (object? item in items)
            {
                Dump(item, sb, depth + 1, context);
                sb.Append(',');
            }
            sb.Append(']');
            return;
        }
        if (!type.IsValueType && !context.Visiting.Add(value))
        {
            sb.Append("<cycle>");
            return;
        }
        sb.Append(type.Name).Append('{');
        foreach (PropertyInfo p in Properties.GetOrAdd(type, t => t
                     .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                     .Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && p.Name != "EqualityContract" &&
                         !typeof(Delegate).IsAssignableFrom(p.PropertyType) &&
                         !(p.DeclaringType == typeof(BeamSolution) && p.Name == "Beam"))
                     .OrderBy(p => p.Name, StringComparer.Ordinal).ToArray()))
        {
            object? member;
            try
            {
                member = p.GetValue(value);
            }
            catch (TargetInvocationException e)
            {
                sb.Append(p.Name).Append("=throws:").Append(e.InnerException?.GetType().Name).Append(';');
                continue;
            }
            if (FinalOnly.Contains(p.Name))
            {
                if (member is not null && !(member is BendingMode mode && mode == BendingMode.PlanarAxis))
                    context.Violations++;
                continue;
            }
            sb.Append(p.Name).Append('=');
            Dump(member, sb, depth + 1, context);
            sb.Append(';');
        }
        sb.Append('}');
        if (!type.IsValueType)
            context.Visiting.Remove(value);
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static void Write(string kind, string input, string output, Context context)
    {
        string key = Hash(input), result = Hash(output);
        lock (Gate)
        {
            string blobs = Path.Combine(Root!, "blobs");
            Directory.CreateDirectory(blobs);
            foreach (var (hash, text) in new[] { (key, input), (result, output) })
            {
                string path = Path.Combine(blobs, hash + ".txt");
                if (!File.Exists(path))
                    File.WriteAllText(path, text);
            }
            File.AppendAllText(Path.Combine(Root!, "capture.tsv"), $"{kind}\t{key}\t{result}\t{context.Violations}\n");
        }
    }

    // ---- Seeded corpus of random planar beams and kernel inputs with adversarial positions -------------------------------

    internal static int RunCorpus(int seed, int count)
    {
        var random = new Random(seed);
        int solved = 0;
        for (int i = 0; i < count; i++)
        {
            BeamModel? beam = null;
            try
            {
                beam = RandomBeam(random);
            }
            catch (ArgumentException)
            {
            }
            if (beam is not null)
            {
                try
                {
                    new EulerBernoulliBeamSolver().Solve(beam);
                    solved++;
                }
                catch (Exception)
                {
                }
            }
            MechanicalInput? input = null;
            try
            {
                input = RandomInput(random);
            }
            catch (ArgumentException)
            {
            }
            if (input is not null)
            {
                try
                {
                    SolverKernel.Solve(input);
                    solved++;
                }
                catch (Exception)
                {
                }
            }
        }
        return solved;
    }

    /// <summary>
    /// The valid-biased corpus: sorted cuts, positions inside the beam (zeros, subnormal, bit-adjacent and coincident ones
    /// included), a statically determinate or indeterminate base support set and moderate, partly adversarial loads.
    /// </summary>
    internal static int RunValidCorpus(int seed, int count)
    {
        var random = new Random(seed);
        int solved = 0;
        for (int i = 0; i < count; i++)
        {
            BeamModel? beam = null;
            try
            {
                beam = ValidBeam(random);
            }
            catch (ArgumentException)
            {
            }
            if (beam is not null)
            {
                try
                {
                    new EulerBernoulliBeamSolver().Solve(beam);
                    solved++;
                }
                catch (Exception)
                {
                }
            }
        }
        return solved;
    }

    private static double Inside(Random random, double length, List<double> used)
    {
        double[] pool =
        [
            0, -0.0, length, length / 2, length / 3, 2 * length / 3, length / 4, Math.BitDecrement(length),
            Math.BitIncrement(length / 2), Math.BitDecrement(length / 2), random.NextDouble() * length,
            Math.Round(random.NextDouble() * length, 2), double.Epsilon, Lambda
        ];
        double x = used.Count > 0 && random.Next(4) == 0 ? Pick(random, used)
            : pool[random.Next(random.Next(8) == 0 ? pool.Length : pool.Length - 2)];
        used.Add(x);
        return x;
    }

    private static double Load(Random random)
    {
        double value = random.Next(10) == 0 ? Pick(random, new[] { 1e-300, double.Epsilon, 1e200, Lambda })
            : 0.5 + random.NextDouble() * 5000;
        return random.Next(4) == 0 ? value : -value;
    }

    private static BeamModel ValidBeam(Random random)
    {
        double length = Pick(random, new[] { 1.0, 2, 3.7, 10, 0.5 + random.NextDouble() * 20, 1e-2, 100 });
        var used = new List<double>();
        int segmentCount = 1 + random.Next(3);
        var cuts = new List<double> { 0, length };
        for (int i = 1; i < segmentCount; i++)
            cuts.Add(Inside(random, length, used));
        cuts.Sort();
        var segments = new List<BeamSegment>();
        for (int i = 0; i + 1 < cuts.Count; i++)
        {
            var material = new Material("M", Pressure.FromMegapascals(Pick(random, new[] { 210000.0, 70000, 11000 })),
                Pressure.FromMegapascals(235), MaterialStrengthType.Re);
            var section = new RectangleSectionGeometry(Length.FromMeters(Pick(random, new[] { 0.1, 0.05, 0.3 })),
                Length.FromMeters(Pick(random, new[] { 0.2, 0.3, 0.05 })));
            segments.Add(new BeamSegment(Length.FromMeters(cuts[i]), Length.FromMeters(cuts[i + 1]), material, section,
                random.Next(2) == 0 ? SectionAxisDesignation.Y : SectionAxisDesignation.Z));
        }
        var supports = new List<Support>();
        switch (random.Next(5))
        {
            case 0:
                supports.Add(new Support(Length.FromMeters(0), SupportType.Fixed));
                break;
            case 1:
                supports.Add(new Support(Length.FromMeters(0), SupportType.Pinned));
                supports.Add(new Support(Length.FromMeters(length), SupportType.Roller));
                break;
            case 2:
                supports.Add(new Support(Length.FromMeters(0), SupportType.Fixed));
                supports.Add(new Support(Length.FromMeters(length), SupportType.Fixed));
                break;
            case 3:
                supports.Add(new Support(Length.FromMeters(0), SupportType.Pinned));
                supports.Add(Support.CreateSpring(Length.FromMeters(length), TranslationalStiffness.FromNewtonsPerMeter(1e3 +
                    random.NextDouble() * 1e7), null));
                break;
            default:
                supports.Add(new Support(Length.FromMeters(0), SupportType.Fixed));
                supports.Add(Support.CreateSpring(Length.FromMeters(length), null,
                    RotationalStiffness.FromNewtonMetersPerRadian(1e3 + random.NextDouble() * 1e6), rigidTranslation: true));
                break;
        }
        int extra = random.Next(3);
        for (int i = 0; i < extra; i++)
            supports.Add(random.Next(3) == 0
                ? Support.CreateSpring(Length.FromMeters(Inside(random, length, used)),
                    TranslationalStiffness.FromNewtonsPerMeter(10 + random.NextDouble() * 1e6), null)
                : new Support(Length.FromMeters(Inside(random, length, used)), SupportType.Roller));
        var loads = new List<BeamLoad>();
        int loadCount = 1 + random.Next(4);
        for (int i = 0; i < loadCount; i++)
        {
            switch (random.Next(4))
            {
                case 0:
                    loads.Add(new PointForce(Length.FromMeters(Inside(random, length, used)), Force.FromNewtons(Load(random))));
                    break;
                case 1:
                    loads.Add(new PointMoment(Length.FromMeters(Inside(random, length, used)), Moment.FromNewtonMeters(Load(random))));
                    break;
                default:
                    double a = Inside(random, length, used), b = Inside(random, length, used);
                    if (a > b)
                        (a, b) = (b, a);
                    double q = Load(random);
                    loads.Add(random.Next(2) == 0
                        ? new DistributedLoad(Length.FromMeters(a), Length.FromMeters(b), ForcePerLength.FromNewtonsPerMeter(q))
                        : new DistributedLoad(Length.FromMeters(a), Length.FromMeters(b), ForcePerLength.FromNewtonsPerMeter(q),
                            ForcePerLength.FromNewtonsPerMeter(Load(random))));
                    break;
            }
        }
        var releases = new List<MomentRelease>();
        if (random.Next(4) == 0)
            releases.Add(new MomentRelease(Length.FromMeters(Inside(random, length, used))));
        return new BeamModel(Length.FromMeters(length), segments, supports, loads, releases);
    }

    /// <summary>Replays kernel inputs from their capture dumps (bits) through the instrumented kernel.</summary>
    internal static int Replay(string[] files)
    {
        int solved = 0;
        foreach (string file in files)
        {
            string text = File.ReadAllText(file);
            static double D(string bits) => BitConverter.UInt64BitsToDouble(Convert.ToUInt64(bits, 16));
            static IEnumerable<System.Text.RegularExpressions.Match> Items(string text, string list, string type) =>
                System.Text.RegularExpressions.Regex.Matches(Section(text, list), type + @"\{([^}]*)\}").Cast<System.Text.RegularExpressions.Match>();
            static string Section(string text, string list)
            {
                int start = text.IndexOf(list + "=[", StringComparison.Ordinal) + list.Length + 2;
                return text[start..text.IndexOf("];", start, StringComparison.Ordinal)];
            }
            static Dictionary<string, string> Fields(System.Text.RegularExpressions.Match m) => m.Groups[1].Value
                .Split(';', StringSplitOptions.RemoveEmptyEntries).Select(f => f.Split('=', 2)).ToDictionary(f => f[0], f => f[1]);
            static double V(Dictionary<string, string> f, string name) => D(f[name][1..]);
            double length = D(System.Text.RegularExpressions.Regex.Match(text, @"Length=d([0-9a-f]{16});").Groups[1].Value);
            var sections = Items(text, "Sections", "StiffnessSection").Select(Fields).Select(f => new StiffnessSection(V(f, "Start"), V(f, "End"), V(f, "EI")));
            var restraints = Items(text, "Restraints", "RigidRestraint").Select(Fields).Select(f => new RigidRestraint(V(f, "Position"),
                Enum.Parse<RestrainedDirections>(f["Directions"]["RestrainedDirections.".Length..])));
            var springs = Items(text, "ElasticRestraints", "ElasticRestraint").Select(Fields).Select(f => new ElasticRestraint(V(f, "Position"),
                V(f, "TranslationalStiffness"), V(f, "RotationalStiffness"), bool.Parse(f["RigidTranslation"])));
            var releases = Items(text, "MomentReleases", "InternalMomentRelease").Select(Fields).Select(f => new InternalMomentRelease(V(f, "Position")));
            var forces = Items(text, "PointForces", "TransversePointForce").Select(Fields).Select(f => new TransversePointForce(V(f, "Position"), V(f, "Newtons")));
            var moments = Items(text, "PointMoments", "AppliedPointMoment").Select(Fields).Select(f => new AppliedPointMoment(V(f, "Position"), V(f, "NewtonMeters")));
            var lines = Items(text, "LineLoads", "TransverseLineLoad").Select(Fields).Select(f => new TransverseLineLoad(V(f, "Start"), V(f, "End"),
                V(f, "StartNewtonsPerMeter"), V(f, "EndNewtonsPerMeter")));
            var input = new MechanicalInput(length, sections.ToArray(), restraints.ToArray(), forces.ToArray(), moments.ToArray(), lines.ToArray(),
                springs.ToArray(), releases.ToArray());
            if (DumpInput(input, new Context()) != text["kernel|".Length..])
                throw new InvalidOperationException("Replay does not reproduce the captured input: " + file);
            try
            {
                SolverKernel.Solve(input);
                solved++;
            }
            catch (Exception)
            {
            }
        }
        return solved;
    }

    private static readonly double Lambda = BitConverter.UInt64BitsToDouble(1UL << 52);

    private static T Pick<T>(Random random, IReadOnlyList<T> values) => values[random.Next(values.Count)];

    private static double Position(Random random, double length, List<double> used)
    {
        double[] pool =
        [
            0, -0.0, length, length / 2, length / 3, 2 * length / 3, length / 4, double.Epsilon, 2 * double.Epsilon, Lambda,
            Math.BitIncrement(Lambda), Math.BitDecrement(length), Math.BitIncrement(length / 2), Math.BitDecrement(length / 2),
            random.NextDouble() * length, Math.Round(random.NextDouble() * length, 2), Math.BitIncrement(length), -double.Epsilon
        ];
        double x = used.Count > 0 && random.Next(5) == 0 ? Pick(random, used) : pool[random.Next(random.Next(20) == 0 ? pool.Length : pool.Length - 2)];
        used.Add(x);
        return x;
    }

    private static double Magnitude(Random random)
    {
        double[] pool = [1, 1000, 2.5e5, 1e-300, double.Epsilon, Lambda, 1e300, Math.ScaleB(1, -1000), 0.1, 3];
        double value = random.Next(3) == 0 ? random.NextDouble() * 1000 : Pick(random, pool);
        return random.Next(2) == 0 ? -value : value;
    }

    private static double Positive(Random random)
    {
        double[] pool = [1, 210e3, 2.1e11 * 1e-6, 1e-300, Lambda, 1e300, Math.ScaleB(1, -1000), 50, 7, double.Epsilon];
        return random.Next(3) == 0 ? 0.1 + random.NextDouble() * 1e4 : Pick(random, pool);
    }

    private static BeamModel RandomBeam(Random random)
    {
        double length = Pick(random, new[] { 1.0, 2, 3.7, 10, 1e-3, 1e4, Math.ScaleB(1, -968), 0.5 + random.NextDouble() * 20 });
        var used = new List<double>();
        int segmentCount = 1 + random.Next(3);
        var cuts = new List<double> { 0 };
        for (int i = 1; i < segmentCount; i++)
            cuts.Add(Position(random, length, used));
        cuts.Add(length);
        if (random.Next(10) != 0)
            cuts.Sort();
        var segments = new List<BeamSegment>();
        for (int i = 0; i < segmentCount; i++)
        {
            var material = new Material("M", Pressure.FromMegapascals(Pick(random, new[] { 210000.0, 70000, 11000, 1e-6 })),
                Pressure.FromMegapascals(235), MaterialStrengthType.Re);
            var section = new RectangleSectionGeometry(Length.FromMeters(Pick(random, new[] { 0.1, 0.05, 0.3, 1e-3 })),
                Length.FromMeters(Pick(random, new[] { 0.2, 0.3, 0.05, 2e-3 })));
            segments.Add(new BeamSegment(Length.FromMeters(cuts[i]), Length.FromMeters(cuts[i + 1]), material, section,
                random.Next(2) == 0 ? SectionAxisDesignation.Y : SectionAxisDesignation.Z));
        }
        var supports = new List<Support>();
        int supportCount = random.Next(5);
        for (int i = 0; i < supportCount; i++)
        {
            double x = Position(random, length, used);
            int kind = random.Next(5);
            supports.Add(kind < 3
                ? new Support(Length.FromMeters(x), (SupportType)kind)
                : random.Next(3) switch
                {
                    0 => Support.CreateSpring(Length.FromMeters(x), TranslationalStiffness.FromNewtonsPerMeter(Positive(random)), null),
                    1 => Support.CreateSpring(Length.FromMeters(x), null, RotationalStiffness.FromNewtonMetersPerRadian(Positive(random)),
                        rigidTranslation: random.Next(2) == 0),
                    _ => Support.CreateSpring(Length.FromMeters(x), TranslationalStiffness.FromNewtonsPerMeter(Positive(random)),
                        RotationalStiffness.FromNewtonMetersPerRadian(Positive(random)))
                });
        }
        var loads = new List<BeamLoad>();
        int loadCount = random.Next(5);
        for (int i = 0; i < loadCount; i++)
        {
            switch (random.Next(4))
            {
                case 0:
                    loads.Add(new PointForce(Length.FromMeters(Position(random, length, used)), Force.FromNewtons(Magnitude(random))));
                    break;
                case 1:
                    loads.Add(new PointMoment(Length.FromMeters(Position(random, length, used)),
                        Moment.FromNewtonMeters(Magnitude(random))));
                    break;
                case 2:
                    loads.Add(new DistributedLoad(Length.FromMeters(Position(random, length, used)),
                        Length.FromMeters(Position(random, length, used)), ForcePerLength.FromNewtonsPerMeter(Magnitude(random))));
                    break;
                default:
                    loads.Add(new DistributedLoad(Length.FromMeters(Position(random, length, used)),
                        Length.FromMeters(Position(random, length, used)), ForcePerLength.FromNewtonsPerMeter(Magnitude(random)),
                        ForcePerLength.FromNewtonsPerMeter(Magnitude(random))));
                    break;
            }
        }
        var releases = new List<MomentRelease>();
        int releaseCount = random.Next(3) == 0 ? 1 + random.Next(2) : 0;
        for (int i = 0; i < releaseCount; i++)
            releases.Add(new MomentRelease(Length.FromMeters(Position(random, length, used))));
        return new BeamModel(Length.FromMeters(length), segments, supports, loads, releases);
    }

    private static MechanicalInput RandomInput(Random random)
    {
        double length = Pick(random, new[] { 1.0, 2, 3.7, 1e-3, 1e4, Math.ScaleB(1, -968), Math.ScaleB(1, 900), 0.5 + random.NextDouble() * 20 });
        var used = new List<double>();
        int sectionCount = 1 + random.Next(3);
        var cuts = new List<double> { 0 };
        for (int i = 1; i < sectionCount; i++)
            cuts.Add(Position(random, length, used));
        cuts.Add(length);
        if (random.Next(10) != 0)
            cuts.Sort();
        var sections = new List<StiffnessSection>();
        for (int i = 0; i < sectionCount; i++)
            sections.Add(new StiffnessSection(cuts[i], cuts[i + 1], Positive(random)));
        RestrainedDirections[] directions =
        [
            RestrainedDirections.U | RestrainedDirections.W | RestrainedDirections.Theta, RestrainedDirections.U | RestrainedDirections.W,
            RestrainedDirections.W, RestrainedDirections.W | RestrainedDirections.Theta, RestrainedDirections.U,
            RestrainedDirections.Theta
        ];
        var restraints = new List<RigidRestraint>();
        int restraintCount = random.Next(5);
        for (int i = 0; i < restraintCount; i++)
            restraints.Add(new RigidRestraint(Position(random, length, used), Pick(random, directions)));
        var springs = new List<ElasticRestraint>();
        int springCount = random.Next(3);
        for (int i = 0; i < springCount; i++)
        {
            bool rigid = random.Next(4) == 0;
            springs.Add(new ElasticRestraint(Position(random, length, used), rigid ? 0 : random.Next(3) == 0 ? 0 : Positive(random),
                random.Next(2) == 0 ? 0 : Positive(random), rigid));
        }
        var releases = new List<InternalMomentRelease>();
        if (random.Next(3) == 0)
            releases.Add(new InternalMomentRelease(Position(random, length, used)));
        var forces = new List<TransversePointForce>();
        var moments = new List<AppliedPointMoment>();
        var lines = new List<TransverseLineLoad>();
        int loadCount = random.Next(5);
        for (int i = 0; i < loadCount; i++)
        {
            switch (random.Next(3))
            {
                case 0:
                    forces.Add(new TransversePointForce(Position(random, length, used), Magnitude(random)));
                    break;
                case 1:
                    moments.Add(new AppliedPointMoment(Position(random, length, used), Magnitude(random)));
                    break;
                default:
                    double start = Position(random, length, used), end = Position(random, length, used);
                    double startIntensity = Magnitude(random);
                    lines.Add(new TransverseLineLoad(start, end, startIntensity,
                        random.Next(2) == 0 ? startIntensity : Magnitude(random)));
                    break;
            }
        }
        return new MechanicalInput(length, sections, restraints, forces, moments, lines, springs, releases);
    }
}
