from pathlib import Path
import sys
p=Path(sys.argv[1])/'src/SpanDraft.Solver/Kernel/Stress/AlgebraicBracket.cs'
s=p.read_text()
needle='    private const int Precision = 96;'
s=s.replace(needle,needle+'''

    private static long ticks, bytes, calls, rejected, brackets;
    static AlgebraicBracket() => AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        Console.Error.WriteLine($"calls={calls} rejected={rejected} brackets={brackets} test_ticks={ticks} test_bytes={bytes} frequency={System.Diagnostics.Stopwatch.Frequency}");
''')
needle='''        CandidateFraction delta = threshold - a;'''
s=s.replace(needle,'''        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var result = CompareRadial(a, squareNumerator, squareDenominator, sign, threshold);
        ticks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
        bytes += GC.GetAllocatedBytesForCurrentThread() - allocated;
        calls++;
        if (result) rejected++;
        return result;
    }

    private static bool CompareRadial(CandidateFraction a, CandidateFraction squareNumerator,
        CandidateFraction squareDenominator, int sign, CandidateFraction threshold)
    {
'''+needle,1)
s=s.replace('        KernelFailureException.Require(q.Sign', '        brackets++;\n        KernelFailureException.Require(q.Sign',1)
p.write_text(s)
