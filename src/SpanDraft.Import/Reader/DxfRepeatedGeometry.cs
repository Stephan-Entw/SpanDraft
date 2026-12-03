namespace SpanDraft.Import.Reader;

// Tracks group association and inventory, without decoding coordinates or curve geometry.
internal sealed class DxfRepeatedGeometry(bool lightweight)
{
    private PointGroups vertices;
    private PointGroups fits;
    private int? declaredVertices;
    private int? declaredKnots;
    private int? declaredFits;
    private int knots;
    private int weights;

    public bool OrphanSplineComponent { get; private set; }

    public bool Accept(int code, double value, string? subclass)
    {
        bool correctScope = subclass is null || subclass == (lightweight ? "AcDbPolyline" : "AcDbSpline");
        if (lightweight)
            return code switch
            {
                90 => correctScope && Declare(ref declaredVertices, value),
                10 => correctScope && vertices.Start(required: 1),
                20 => correctScope && vertices.Component(1),
                40 => correctScope && vertices.Component(2),
                41 => correctScope && vertices.Component(4),
                42 => correctScope && vertices.Component(8),
                91 => correctScope && vertices.Component(16),
                50 => correctScope && vertices.Component(32),
                _ => true,
            };

        if (code is 20 or 30 && vertices.Count == 0 || code is 21 or 31 && fits.Count == 0)
            OrphanSplineComponent = true;
        if (!correctScope && code is 10 or 20 or 30 or 11 or 21 or 31 or 40 or 41 or 72 or 73 or 74)
            return false;
        switch (code)
        {
            case 72: return Declare(ref declaredKnots, value);
            case 73: return Declare(ref declaredVertices, value);
            case 74: return Declare(ref declaredFits, value);
            case 10: return vertices.Start(required: 3);
            case 20: return vertices.Component(1);
            case 30: return vertices.Component(2);
            case 11: return fits.Start(required: 3);
            case 21: return fits.Component(1);
            case 31: return fits.Component(2);
            case 40: knots++; return true;
            case 41: weights++; return true;
            default: return true;
        }
    }

    public int? Check(int decodedPoints, int decodedKnots = 0, int decodedFits = 0, int decodedWeights = 0)
    {
        if (!vertices.Complete(lightweight ? 1 : 3))
            return lightweight ? 20 : 10;
        if (declaredVertices != vertices.Count || vertices.Count != decodedPoints)
            return lightweight ? 90 : 73;
        if (lightweight)
            return null;
        if (declaredKnots != knots || knots != decodedKnots)
            return 72;
        if (!fits.Complete(required: 3))
            return 11;
        if ((declaredFits ?? 0) != fits.Count || fits.Count != decodedFits)
            return 74;
        // DXF omits the entire weight series when weights default to unity.
        return (weights != 0 && weights != vertices.Count) || weights != decodedWeights ? 41 : null;
    }

    private static bool Declare(ref int? count, double value)
    {
        if (count.HasValue || !double.IsFinite(value) || value < 0)
            return false;
        count = (int)value;
        return true;
    }

    private struct PointGroups
    {
        public int Count { get; private set; }
        private int components;

        public readonly bool Complete(int required) => Count == 0 || (components & required) == required;

        public bool Start(int required)
        {
            bool complete = Complete(required);
            Count++;
            components = 0;
            return complete;
        }

        public bool Component(int component)
        {
            if (Count == 0 || (components & component) != 0)
                return false;
            components |= component;
            return true;
        }
    }
}
