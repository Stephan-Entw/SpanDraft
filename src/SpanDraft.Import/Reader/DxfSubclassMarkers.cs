namespace SpanDraft.Import.Reader;

// From R13 on, ACadSharp 3.8.60 assigns the groups of a record by its subclass markers and silently drops those it
// cannot assign. This checks the markers of the records whose geometry SpanDraft places. No group value is read.
internal sealed class DxfSubclassMarkers
{
    private static readonly string[][] Line = [["AcDbLine"]];
    private static readonly string[][] Circle = [["AcDbCircle"]];
    private static readonly string[][] Arc = [["AcDbCircle"], ["AcDbArc"]];
    private static readonly string[][] Ellipse = [["AcDbEllipse"]];
    private static readonly string[][] LightPolyline = [["AcDbPolyline"]];
    private static readonly string[][] Insert = [["AcDbBlockReference", "AcDbMInsertBlock"]];
    private static readonly string[][] Polyline =
        [["AcDb2dPolyline", "AcDb3dPolyline", "AcDbPolygonMesh", "AcDbPolyFaceMesh"]];
    private static readonly string[][] Vertex =
        [["AcDb2dVertex", "AcDb3dPolylineVertex", "AcDbPolygonMeshVertex", "AcDbPolyFaceMeshVertex", "AcDbFaceRecord"]];
    private static readonly string[][] Block = [["AcDbBlockBegin"]];

    // The type markers in their required order; each position names its alternatives.
    private readonly string[][] required;
    private int matched;
    private bool entity;
    private bool vertex;
    private bool violated;

    private DxfSubclassMarkers(string[][] required) => this.required = required;

    public static DxfSubclassMarkers? For(string type) => type switch
    {
        "LINE" => new(Line),
        "CIRCLE" => new(Circle),
        "ARC" => new(Arc),
        "ELLIPSE" => new(Ellipse),
        "LWPOLYLINE" => new(LightPolyline),
        "INSERT" or "MINSERT" => new(Insert),
        "POLYLINE" => new(Polyline),
        "VERTEX" => new(Vertex),
        "BLOCK" => new(Block),
        _ => null,
    };

    public bool Satisfied => !violated && matched == required.Length;

    public void Marker(string name)
    {
        if (matched < required.Length && required[matched].Contains(name))
            matched++;
        // The base class markers are not needed to assign geometry, but they cannot repeat or follow a type marker.
        else if (matched == 0 && !entity && !vertex && name == "AcDbEntity")
            entity = true;
        else if (matched == 0 && !vertex && required == Vertex && name == "AcDbVertex")
            vertex = true;
        else
            violated = true;
    }

    // A geometry group ahead of its type marker is dropped like one without any marker.
    public void Group(int code)
    {
        if (code is (>= 10 and <= 13) or (>= 20 and <= 23) or (>= 30 and <= 33) or (>= 38 and <= 45) or 50 or 51 or
                (>= 70 and <= 75) or 90 or 91 or 210 or 220 or 230 &&
            matched < (required == Arc && code is 50 or 51 ? 2 : 1))
            violated = true;
    }
}
