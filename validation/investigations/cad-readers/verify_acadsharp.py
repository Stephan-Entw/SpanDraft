"""Compare audit output to independently authored fixture oracles."""
import json
from result import check_row, fit_result
from math import cos, sin, dist, hypot, ulp
from pathlib import Path

FRACTIONS = (0, .25, .5, .75, 1)


def xyz(p):
    return tuple(p[k] for k in ("x", "y", "z"))


def lerp(a,b,t):
    return tuple(x+t*(y-x) for x,y in zip(a,b))


def evaluate(shape, t):
    if shape["samples"]:
        samples = shape["samples"]
        i = t*(len(samples)-1)
        return lerp(xyz(samples[int(i)]),xyz(samples[min(int(i)+1,len(samples)-1)]),i%1)
    if shape["center"]:
        angle = shape["start"] + t*shape["sweep"]
        return tuple(c+cos(angle)*u+sin(angle)*v for c,u,v in zip(xyz(shape["center"]),xyz(shape["u"]),xyz(shape["v"])))
    return lerp(xyz(shape["a"]),xyz(shape["b"]),t)


def circular(shape):
    if not shape["center"]:
        return None
    u,v = xyz(shape["u"]),xyz(shape["v"])
    radius = max(hypot(*u),hypot(*v))
    return abs(hypot(*u)-hypot(*v)) <= 32*ulp(radius) and abs(sum(a*b for a,b in zip(u,v))) <= 32*ulp(radius*radius)


def best_error(expect, shape, variant):
    target = expect["points"]
    actual = [evaluate(shape,t) for t in FRACTIONS]
    forward = max(dist(a,b) for a,b in zip(actual,target))
    if variant in ("Preview","Spline.PointOnSpline") or expect["kind"] == "LINE":
        return forward, "forward"
    if expect["closed"] and shape["center"]:
        # Compare full conics independent of their choice of conjugate basis and start point.
        center = lerp(target[0],target[2],.5)
        u = [a-b for a,b in zip(target[0],center)]
        v = [a-b for a,b in zip(target[1],center)]
        actual_u,actual_v = xyz(shape["u"]),xyz(shape["v"])
        square = max(hypot(*u),hypot(*v),hypot(*actual_u),hypot(*actual_v))
        axes_error = max(abs(u[i]*u[j]+v[i]*v[j]-actual_u[i]*actual_u[j]-actual_v[i]*actual_v[j])
                         for i in range(3) for j in range(3))/square
        is_full = shape["closed"]
        return max(dist(center,xyz(shape["center"])),axes_error) if is_full else float("inf"), "full conic locus"
    backwards = max(dist(a,b) for a,b in zip(actual,reversed(target)))
    return (backwards,"reversed") if backwards < forward else (forward,"forward")


def acadsharp_results(results, oracle, gap_cases):
    out = []

    def row(file, variant, check, status, value="", tol="", detail=""):
        out.append(check_row("ACadSharp", file, variant, check, status, value, tol, detail))

    def compare(file, variant, case, shapes, exception="", require_kind=True):
        desired = case["kind"]
        allowed = [s for s in shapes if s["kind"] == desired or (desired == "CIRCLE" and s["kind"] == "ELLIPSE")]
        if not allowed or exception:
            row(file,variant,f"{case['layer']} / {desired}","Fail",detail=exception or "Curve missing")
            return
        error,orientation,shape = min(((*best_error(case,s,variant),s) for s in allowed),key=lambda p:p[0])
        # Five analytically defined points, 128 ulps at max coordinate scale covers composed binary64 operations.
        tolerance = 128*ulp(max(1,*(abs(x) for p in case["points"] for x in p)))
        cls = circular(shape)
        good = error <= tolerance and (case["circular"] is None or cls == case["circular"])
        if variant == "Preview" and desired != shape["kind"]:
            good = False
        note = f"{shape['kind']}; {orientation}; " + (f"circular locus={cls}" if cls is not None else "non-conic")
        # Partial reflected arcs may be represented by geometric reversal if explicitly accounted for.
        row(file,variant,f"{case['layer']} / {desired}","Pass" if good else "Fail",error,tolerance,note)
        if require_kind and variant not in ("Preview","Spline.PointOnSpline") and desired=="CIRCLE" and case["circular"] and shape["kind"]!="CIRCLE":
            row(file,variant,f"{case['layer']} / CIRCLE-type","Fail",detail="Uniformly transformed CIRCLE returned as ELLIPSE")

    entries = {d["file"]:d for p in results.glob("cad-*.json") for d in [json.loads(p.read_text(encoding="utf-8"))]}
    for file, d in sorted(entries.items()):
        if "invalid" in file:
            row(file,"Error isolation","Reader rejects invalid file","Pass" if not d["readOk"] and d["stage"]=="Reader" else "Fail",
                detail=d["error"].splitlines()[0] if d["error"] else "")
        elif "proxy" in file:
            proxy = [e for e in d["entities"] if e["kind"]=="ACAD_PROXY_ENTITY"]
            graphical = [s for s in d["shapes"] if s["kind"]=="LINE"]
            detected = bool(proxy and graphical and any(
                n["handle"]==proxy[0]["handle"] and n["entity"]=="ACAD_PROXY_ENTITY" for n in d["notices"]))
            row(file,"Reader + audit","Proxy and adjacent LINE","Pass" if detected else "Fail",
                detail=f"Proxy handle {proxy[0]['handle']}" if proxy else "Proxy absent from object model")
        elif "libre-writer" in file:
            row(file,"External writer diagnostic","LibreDWG writer attempt","Fail",detail=(
                d["error"].splitlines()[0] if d["error"] else "Writer reported duplicate handles"))
        elif "endpoints" in file:
            for h1,end1,h2,end2,kind,distance in gap_cases:
                options=[g for g in d["gaps"] if g["pair"]==kind and
                         g["from"].endswith(f"/{h1}#0:{end1}") and g["to"].endswith(f"/{h2}#0:{end2}")]
                actual=options[0]["distance"] if options else None
                row(file,"Endpoint distances",kind,"Pass" if distance==actual else "Fail",actual,distance)
        elif file in oracle and not d["readOk"]:
            row(file,"Reader","Read independent fixture","Fail",detail=d["error"].splitlines()[0])
        elif file in oracle:
            o = oracle[file]
            row(file,"Reader","$INSUNITS","Pass" if d["insUnits"]==o["unit"] else "Fail",detail=d["insUnits"])
            row(file,"Reader","Format version","Pass" if d["readerVersion"]==o["version"] else "Fail",detail=d["readerVersion"])
            dims=[e for e in d["entities"] if e["layer"]==o["dimensionLayer"] and "measurement" in e["fields"]]
            dim = dims[0]["fields"]["measurement"] if len(dims)==1 else None
            row(file,"Reader","DIMENSION.Measurement","Pass" if dim==o["measurement"] else "Fail",detail=dim)
            for case in o["geometry"]:
                layer = case["layer"]
                top_insert = next((e for e in d["entities"] if e["layer"]==layer and e["kind"]=="INSERT"),None)
                shapes = [s for s in d["shapes"] if s["layer"]==layer or
                          (top_insert and len(s["path"].split("/"))>1 and s["path"].split("/")[1].startswith(top_insert["handle"]+":"))]
                compare(file,"Preview",case,shapes)
                for p in [x for x in d["probes"] if x["name"]==layer]:
                    method=p["method"]
                    if "exact zero diagonal" in method and case["kind"]!="ARC":
                        continue
                    if layer in ("T_NEST","T_SHEAR") and method=="ApplyTransform":
                        continue
                    compare(file,method,case,p["shapes"],p["error"].splitlines()[0] if p["error"] else "")
            if "fit" in o:
                entity=next(e for e in d["entities"] if e["layer"]=="FIT_ONLY")
                fit=entity["fields"]
                good=[xyz(p) for p in fit["fit"]]==list(map(tuple,o["fit"])) and not fit["control"] and xyz(fit["startTangent"])==(1,0,0) and xyz(fit["endTangent"])==(1,0,0)
                row(file,"Reader","Fit points and tangents","Pass" if good else "Fail")
                p=next(x for x in d["probes"] if x["name"]=="FIT_ONLY")
                row(file,p["method"],"Fit spline without control polygon","Fail" if p["error"] else "Pass",
                    detail=p["error"].splitlines()[0] if p["error"] else "")
                trial=next((x for x in d["fitTrials"] if x["handle"]==entity["handle"]), {})
                pairs=[[xyz(p) for p in pair] for pair in (trial.get("tangentPairs") or [])]
                out.extend(fit_result("ACadSharp",file,[xyz(p) for p in trial.get("samples",[])],o["fit"],pairs))
    return out
