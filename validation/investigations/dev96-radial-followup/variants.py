from pathlib import Path
import sys
p=Path(sys.argv[1])/'src/SpanDraft.Solver/Kernel/Stress/ContourSupport.cs'
s=p.read_text()
reuse='''        CandidateFraction a = Point.Dot(gradient);
        if (!IsRadial)
            return ExactInterval.Point(a);
        if (Direction == gradient)
            return AlgebraicBracket.Of(a, RadiusSquared * DirectionSquared, 1);
        CandidateFraction v = Direction.Dot(gradient);
        return AlgebraicBracket.Of(a, RadiusSquared * v * v / DirectionSquared, v.Sign < 0 ? -1 : 1);'''
s=s.replace('    internal bool IsRadial', '    private CandidateFraction DirectionSquared { get; } = Direction.Dot(Direction);\n\n    internal bool IsRadial',1)
if sys.argv[2]=='reuse':
 start=s.index('        CandidateFraction a = Point.Dot(gradient);')
 end=s.index('\n    }',start)
 s=s[:start]+reuse+s[end:]
else:
 start=s.index('        CandidateFraction v = Direction.Dot(gradient);')
 end=s.index('\n    }',start)
 s=s[:start]+'''        bool aligned = Direction == gradient;
        CandidateFraction v = aligned ? DirectionSquared : Direction.Dot(gradient);
        int sign = v.Sign < 0 ? -1 : 1;
        if (threshold is { } limit && sign < 0 && CandidateFraction.Compare(a, limit) <= 0)
            return null;

        CandidateFraction numerator = aligned ? RadiusSquared * DirectionSquared : RadiusSquared * v * v;
        CandidateFraction denominator = aligned ? CandidateFraction.Units(1, 0) : DirectionSquared;
        if (threshold is { } bound && AlgebraicBracket.AtMost(a, numerator, denominator, sign, bound))
            return null;
        return AlgebraicBracket.Of(a, aligned ? numerator : numerator / denominator, sign);'''+s[end:]
p.write_text(s)
