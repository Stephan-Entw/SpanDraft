import math
from verify_acadsharp import xyz

CURVES = {"LINE","ARC","CIRCLE","SPLINE","ELLIPSE","INSERT","DIMENSION","LWPOLYLINE","POLYLINE"}


def structure(doc):
    return {e.dxf.handle.upper(): (b.name,e) for b in doc.blocks for e in b}


def dxf_fields(e):
    a=e.dxf
    k=e.dxftype()
    common={"normal":tuple(a.get("extrusion",(0,0,1)))} if k in {"LINE","ARC","CIRCLE","ELLIPSE","INSERT","DIMENSION"} else {}
    if k=="LINE":
        return common | {"start":tuple(a.start),"end":tuple(a.end),"thickness":a.thickness}
    if k in {"ARC","CIRCLE"}:
        fields=common | {"center":tuple(a.center),"radius":a.radius,"thickness":a.thickness}
        return fields | ({"startAngle":math.radians(a.start_angle),"endAngle":math.radians(a.end_angle)} if k=="ARC" else {})
    if k=="ELLIPSE":
        return common | {"center":tuple(a.center),"major":tuple(a.major_axis),"ratio":a.ratio,
                         "startParameter":a.start_param,"endParameter":a.end_param}
    if k=="INSERT":
        return common | {"block":a.name,"point":tuple(a.insert),"angle":math.radians(a.rotation),
                         "scale":(a.xscale,a.yscale,a.zscale),"rows":a.row_count,"columns":a.column_count}
    if k=="SPLINE":
        return {"degree":a.degree,"flags":a.flags,"control":[tuple(p) for p in e.control_points],
                "fit":[tuple(p) for p in e.fit_points],"knots":list(e.knots),"weights":list(e.weights),
                "startTangent":tuple(a.get("start_tangent",(0,0,0))),"endTangent":tuple(a.get("end_tangent",(0,0,0)))}
    if k=="POLYLINE" and e.is_2d_polyline:
        return {"flags":a.flags,"elevation":a.elevation.z,"normal":tuple(a.extrusion),
                "points":[tuple(v.dxf.location) for v in e.vertices],"bulges":[v.dxf.bulge for v in e.vertices]}
    if k=="DIMENSION":
        measurement=e.get_measurement()
        if a.dimtype&15 in (2,5):
            measurement=math.radians(measurement)
        return common | {"measurement":measurement,"text":a.text,"definitionPoint":tuple(a.defpoint),"pictureBlock":a.get("geometry")}
    return {}


def flatten(value):
    if isinstance(value,dict) and set(value)=={"x","y","z"}:
        yield from xyz(value)
    elif isinstance(value,(list,tuple)):
        for i in value:
            yield from flatten(i)
    else:
        yield value


def check(a,b, decimal_error=0):
    a,b=list(flatten(a)),list(flatten(b))
    if len(a)!=len(b):
        return False,None
    numerical=all(isinstance(x,(int,float)) for x in a+b)
    if not numerical or not a:
        return a==b,None
    error=max(abs(x-y) for x,y in zip(a,b))
    return all(abs(x-y)<=decimal_error+8*math.ulp(max(1,abs(x),abs(y))) for x,y in zip(a,b)),error
