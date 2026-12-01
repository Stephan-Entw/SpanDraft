import math
import ezdxf
from reference import check, dxf_fields, structure
from result import check_row, fit_result, PASS, FAIL, UNSUP, OPEN
from verify_acadsharp import best_error, circular, evaluate, xyz

def h(value):
    return f"{value:X}" if value is not None else ""


def point(value):
    return dict(zip("xyz",value)) if isinstance(value,(list,tuple)) and len(value)==3 else value


def cadkit_data(data):
    document=data["document"]
    entities=[]
    blocks=[]
    native={e["handle"]:e["fields"] for e in (data.get("nativeDwg") or {}).get("entities",[])}
    for b in document["models"]+document["blocks"]:
        scope="*Model_Space" if b.get("kind")=="model" else b["name"]
        blocks.append(dict(name=scope,handle=h(b.get("id")),base=b.get("base_point"),model=b.get("kind")))
        for e in b["entities"]:
            k=e["kind"]
            props=e["props"]
            kind=k["type"].upper()
            fields={key:k[key] for key in ("start","end","normal","thickness","center","radius","ratio","degree","knots","weights","scale","rows","columns","block") if key in k}
            for a,x in (("start_angle","startAngle"),("end_angle","endAngle"),("major_axis","major"),("start_param","startParameter"),
                        ("end_param","endParameter"),("position","point"),("rotation","angle"),("control_points","control"),("fit_points","fit")):
                if a in k:
                    fields[x]=k[a]
            if kind=="MTEXT" or kind=="M_TEXT": kind="MTEXT"
            if kind=="FACE" and k.get("filled"): kind="SOLID"
            if kind=="UNKNOWN": kind=k["type_name"].split(".")[-1].upper()
            if kind=="POLYLINE":
                fields["points"]=[v["position"] for v in k["vertices"]]
                fields["bulges"]=[v["bulge"] for v in k["vertices"]]
                fields["closed"]=k["closed"]
                if h(e["id"]) in native and "flags" in native[h(e["id"])]:
                    fields["flags"]=native[h(e["id"])]["flags"]
                if props.get("dxf.is_lwpolyline"):
                    kind="LWPOLYLINE"
            if kind=="DIMENSION":
                fields.update(text=k["text"],pictureBlock=k["block"],storedMeasurement=k["measurement"])
                roles=props.get("dxf.dim.roles") or props.get("dwg.dim_roles") or []
                if "10" in roles: fields["definitionPoint"]=k["points"][roles.index("10")]
            if kind=="SPLINE":
                if "dxf.spline.flags" in props: fields["flags"]=props["dxf.spline.flags"]
                for key in ("startTangent","endTangent"):
                    stored=native.get(h(e["id"]),{}).get(key)
                    if stored is not None: fields[key]=point(stored)
            entities.append(dict(handle=h(e["id"]),kind=kind,scope=scope,blockHandle=h(b.get("id")),layer=e["layer"],
                                 fields=fields,unknown=k["type"]=="unknown",attributes=e["attributes"]))
    data.update(entities=entities,blocks=blocks,notes=document["warnings"])
    return data


def groups(data):
    return {r["handle"]:r for r in data["entities"]}


class Compare:
    def __init__(self):
        self.rows=[]

    def row(self,b,file,domain,label,status,detail="",error="",tolerance="",expected="",actual=""):
        self.rows.append(check_row(b,file,domain,label,status,error,tolerance,detail,expected,actual))

    def numeric(self,b,f,domain,label,want,actual):
        okay,error=check(want,actual)
        details="" if okay else f"Expected {want!r}; actual {actual!r}"
        self.row(b,f,domain,label,PASS if okay else FAIL,details,"" if error is None else error)

    def fixtures(self,b,data,oracle,edge,fixture_dir):
        for f,d in data.items():
            if "invalid" in f:
                self.row(b,f,"Error isolation","Reader rejects invalid file",FAIL if d["ok"] else PASS,d.get("error",f"Accepted as {d.get('version')}"))
                continue
            if "libre-writer" in f:
                self.row(b,f,"External writer diagnostic","Diagnostic, invalid writer output",OPEN,
                    ("Accepted fixture with duplicate handles." if d["ok"] else d.get("error","Rejected")))
                continue
            if not d["ok"]:
                self.row(b,f,"Reader","Valid fixture",FAIL,d["error"])
                continue
            self.row(b,f,"Reader","File readable",PASS)
            if f.endswith(".dxf"):
                self.fixture_dxf(b,f,d,ezdxf.readfile(fixture_dir/f))
            if "proxy" in f:
                probe=[e for e in d["entities"] if e["kind"]=="ACAD_PROXY_ENTITY"]
                ordinary=any(e["kind"]=="LINE" for e in d["entities"])
                self.row(b,f,"Reader","Proxy and adjacent LINE",PASS if probe and ordinary else FAIL)
                diagnostic=any("proxy" in str(n).lower() for n in (d["notes"] if isinstance(d["notes"],list) else
                    d["notes"].get("items",[])+d.get("stats",{}).get("diagnostics",[])))
                self.row(b,f,"Reader diagnostic","Proxy diagnostic with type and handle",PASS if diagnostic else FAIL,
                         "" if diagnostic else "Unknown entity retained without a reader diagnostic")
                continue
            if "endpoints" in f:
                by_handle={q.get("handle"):q["shapes"][0] for q in d["probes"] if q["method"]=="Direct" and q["shapes"]}
                for a,i,z,j,k,dist in edge:
                    try:
                        measured=math.dist(evaluate(by_handle[a],i=="B"),evaluate(by_handle[z],j=="B"))
                        self.row(b,f,"Endpoint distances",k,PASS if measured==dist else FAIL,error=measured,tolerance=dist)
                    except KeyError:
                        self.row(b,f,"Endpoint distances",k,FAIL,"Source shape missing")
                continue
            expected=oracle[f]
            self.numeric(b,f,"Reader","$INSUNITS",expected["unit"],d["units"])
            self.numeric(b,f,"Reader","Format version",expected["version"],d["version"])
            dimension=next((e for e in d["entities"] if e["layer"]==expected["dimensionLayer"] and e["kind"]=="DIMENSION"),None)
            field=(dimension or {}).get("fields",{})
            measured=field.get("measurement",field.get("storedMeasurement"))
            if b=="cadkit" and dimension:
                self.row(b,f,"Computed dimension","DIMENSION.Measurement",UNSUP,"Definition present without recomputation")
                if measured not in (None,-1):
                    self.numeric(b,f,"Stored dimension versus reference","DIMENSION.Measurement",
                                 expected["measurement"],measured)
            else:
                self.row(b,f,"Computed dimension","DIMENSION.Measurement",PASS if measured==expected["measurement"] else FAIL,
                         expected=expected["measurement"],actual=measured)
            if "fit" in expected:
                fit=next((e for e in d["entities"] if e["layer"]=="FIT_ONLY"),None)
                fields=(fit or {}).get("fields",{})
                self.numeric(b,f,"Fit spline raw data","Fit points",expected["fit"],fields.get("fit"))
                for key in ("startTangent","endTangent"):
                    if key not in fields:
                        self.row(b,f,"Fit spline raw data",key,UNSUP,"Typed tangent field unavailable")
                        if b=="cadkit" and f.endswith(".dxf") and fit:
                            c=d.get("nativeDxf",{}).get("records",{}).get(fit["handle"],{})
                            codes=(12,22,32) if key=="startTangent" else (13,23,33)
                            self.numeric(b,f,"DXF group codes","FIT_ONLY / "+key,[1,0,0],[c.get(str(x)) for x in codes])
                    else:
                        self.numeric(b,f,"Fit spline raw data",key,[1,0,0],fields[key])
                trial=next((a for a in d.get("fitTrials",[]) if a["layer"]=="FIT_ONLY"),None)
                if trial and trial["samples"]:
                    if b=="cadkit":
                        control=trial["representation"]["control"]
                        pairs=[(xyz(control[0]),xyz(control[1])),(xyz(control[-2]),xyz(control[-1]))] if len(control)>=2 else []
                    else:
                        pairs=trial.get("tangents",[])
                    self.rows.extend(fit_result(b,f,trial["samples"],expected["fit"],pairs or []))
                else:
                    self.row(b,f,"Fit spline reconstruction","Fit-Spline",OPEN if b=="acadrust" else FAIL,"No usable evaluation result")
            for case in expected["geometry"]:
                layer,kind=case["layer"],case["kind"]
                methods=["Explode","ApplyTransform"] if layer.startswith("T_") else ["Direct"]
                if layer in ("T_NEST","T_SHEAR"): methods=["Explode"]
                if kind=="ARC" and layer.startswith(("T_M90","T_M270")): methods.append("Exact zero diagonal")
                if kind=="SPLINE" and b=="acadrust": methods=["Renderer-Spline"]
                for method in methods:
                    label=layer+" / "+kind
                    candidates=[s for probe in d["probes"] if probe["name"]==layer and probe["method"]==method
                                for s in probe["shapes"]]
                    allowed=[s for s in candidates if s["kind"]==kind or (
                        s["kind"]=="ELLIPSE" and kind in ("ARC","CIRCLE") and (case["circular"] is False or kind=="CIRCLE"))]
                    if not allowed:
                        self.row(b,f,method,label,OPEN if method=="Renderer-Spline" and not d.get("fitTrials") else FAIL,
                                 "Comparable geometry absent from result")
                        continue
                    numeric_method="Spline.PointOnSpline" if kind=="SPLINE" else method
                    error,orientation,s=min(((*best_error(case,s,numeric_method),s)
                                               for s in allowed),key=lambda x:x[0])
                    tolerance=128*math.ulp(max(1,*(abs(x) for p in case["points"] for x in p)))
                    is_circle=circular(s)
                    ok=error<=tolerance and (case["circular"] is None or case["circular"]==is_circle)
                    self.row(b,f,method,label,PASS if ok else FAIL,f"{s['kind']}, {orientation}, circular={is_circle}",error,tolerance)
                    if kind=="CIRCLE" and case["circular"] and method!="Direct":
                        self.row(b,f,method,label+"-type",PASS if s["kind"]=="CIRCLE" else FAIL,"Native type "+s["kind"])
                    if kind=="ARC" and method=="Direct" and layer in ("OCS_LW","LEGACY"):
                        signed,_=best_error(case,s,"Preview")
                        self.row(b,f,"Directed bulge segments",label,PASS if signed<=tolerance else FAIL,
                            "Native output traversal along the source polyline",signed,tolerance)

    def fixture_dxf(self,b,f,data,doc):
        observed=groups(data)
        for handle,(scope,e) in structure(doc).items():
            obs=observed.get(handle)
            kind=e.dxftype()
            label=f"{handle} {kind}"
            if obs is None:
                self.row(b,f,"Fixture DXF inventory",label,FAIL,"Source handle missing")
                continue
            same=obs["kind"]==kind or (b=="cadkit" and {obs["kind"],kind}=={"POLYLINE","LWPOLYLINE"})
            self.row(b,f,"Fixture DXF inventory",label,UNSUP if same and obs.get("unknown") else PASS if same else FAIL,obs["kind"])
            if not same: continue
            self.numeric(b,f,"Fixture DXF raw fields",label+" / layer",e.dxf.layer,obs.get("layer"))
            fields=dxf_fields(e)
            if kind=="LWPOLYLINE":
                vertices=list(e.get_points("xyb"))
                fields=dict(flags=e.dxf.flags,elevation=e.dxf.elevation,normal=tuple(e.dxf.extrusion),
                            points=[(x,y,0.) for x,y,_ in vertices],bulges=[z for _,_,z in vertices])
            if kind=="POLYLINE" and e.is_3d_polyline:
                fields=dict(flags=e.dxf.flags,points=[tuple(v.dxf.location) for v in e.vertices])
            for key,want in fields.items():
                if key=="measurement": continue
                label_key=f"{label} / {key}"
                if key not in obs["fields"]:
                    self.row(b,f,"Fixture DXF raw fields",label_key,UNSUP,"Field absent from the exposed entity")
                elif b=="cadkit" and ((kind in ("POLYLINE","LWPOLYLINE","ARC","CIRCLE","INSERT") and key in ("center","points","point")
                                       and ("normal" in fields and tuple(fields["normal"])!=(0,0,1) or fields.get("elevation",0.)!=0.))):
                    self.row(b,f,"Fixture DXF raw fields",label_key,UNSUP,"Neutral model exposes WCS instead of stored OCS")
                else:
                    got=obs["fields"][key]
                    if key=="pictureBlock":
                        want,got=want or None,got or None
                    self.numeric(b,f,"Fixture DXF raw fields",label_key,want,got)
