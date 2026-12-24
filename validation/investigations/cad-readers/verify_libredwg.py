"""Compare GNU LibreDWG 0.15 fixture output with independent DXF and analytical references."""
import json
import math

from reference import check, dxf_fields, structure
from result import check_row, PASS, FAIL, UNSUP, OPEN

LIB = "LibreDWG"


def handle(e):
    k=e.get("handle") if isinstance(e,dict) else e
    return f"{k[-1]:X}" if k else ""


def kind(e):
    k=e["entity"]
    return "DIMENSION" if k.startswith("DIMENSION_") else "POLYLINE" if k in ("POLYLINE_2D","POLYLINE_3D") else k


def field_map(e, own, typed):
    k=kind(e)
    m={key:e[key] for key in ("start","end","center","radius","thickness","degree","knots") if key in e}
    for label,key in (("normal","extrusion"),("startAngle","start_angle"),("endAngle","end_angle"),
                      ("startParameter","start_angle"),("endParameter","end_angle"),("major","sm_axis"),
                      ("ratio","axis_ratio"),("angle","rotation"),("scale","scale"),("point","ins_pt"),
                      ("definitionPoint","def_pt"),("text","user_text")):
        if key in e: m[label]=e[key]
    if k=="INSERT":
        m["block"]=own.get(handle(e.get("block_header")),{}).get("name")
    if k=="DIMENSION":
        m["pictureBlock"]=own.get(handle(e.get("block")),{}).get("name")
        # The stored field can be absent or a sentinel. It is not a computed length.
        if "act_measurement" in e: m["storedMeasurement"]=e["act_measurement"]
    if k=="POLYLINE" and typed:
        for key in ("flags","elevation","normal"):
            m[key]=typed[key]
        m["points"]=[[x,y,0] for x,y,_ in typed["vertices"]]
        m["bulges"]=[b for _,_,b in typed["vertices"]]
    if k=="SPLINE":
        c=e.get("ctrl_pts",[])
        m.update(control=[[v[x] for x in "xyz"] if isinstance(v,dict) else v[:3] for v in c],
                 fit=e.get("fit_pts",[]),knots=e.get("knots",[]))
        if typed: m.update({key:typed[key] for key in ("startTangent","endTangent")})
        m["weights"]=[v.get("w",1.) if isinstance(v,dict) else v[3] for v in c if isinstance(v,dict) or len(v)>3]
        if typed:
            m.update({key:typed[key] for key in ("fit","knots","weights")})
            if not e.get("rational"): m["weights"]=[]
    if typed:
        m.update({key:typed[key] for key in ("start","end","radius") if key in typed})
    return m


class Compare:
    def __init__(self):
        self.rows=[]
        self.files=[]

    def row(self,f,section,label,status,source,detail="",err="",limit="",want="",got=""):
        self.rows.append(check_row(LIB,f,section,label,status,err,limit,detail,want,got,source))

    def num(self,f,section,label,want,got,source,budget=0.,detail=""):
        ok,err=check(want,got,budget)
        self.row(f,section,label,PASS if ok else FAIL,source,detail,"" if err is None else err,
                 "8 ULP" if not budget else f"8 ULP + {budget:g}",json.dumps(want) if not ok else "",json.dumps(got) if not ok else "")

    def samples(self,f,domain,label,expected,actual,source):
        if not actual or len(expected)!=len(actual) or any(p is None for p in actual):
            self.row(f,domain,label,FAIL,source,"Incomplete native output")
            return
        err=max(math.dist(a,b) for a,b in zip(expected,actual))
        tol=128*math.ulp(max(1,*(abs(x) for p in expected for x in p)))
        self.row(f,domain,label,PASS if err<=tol else FAIL,source,err=err,limit=tol)

    def reader(self,f,d,typed,doc,source):
        self.num(f,"Reader","$INSUNITS",doc.units,d["HEADER"].get("INSUNITS",0),source)
        self.num(f,"Reader","Formatcode",doc.dxfversion,d["FILEHEADER"]["version"],source)
        objects={handle(e):e for e in d["OBJECTS"] if handle(e)}
        entities={h:e for h,e in objects.items() if "entity" in e and
                  e["entity"] not in ("VERTEX_2D","VERTEX_3D","SEQEND","ATTRIB","BLOCK","ENDBLK")}
        native={e["handle"]:e for e in typed if e["handle"]!="0"}
        orig=structure(doc)
        for h,(scope,ref) in orig.items():
            e=entities.get(h)
            label=f"{h} {ref.dxftype()}"
            if not e:
                self.row(f,"Raw inventory",label,FAIL,source,"Entity absent from the reader dump")
                continue
            self.num(f,"Raw inventory",label,ref.dxftype(),"ACAD_PROXY_ENTITY" if kind(e)=="PROXY_ENTITY" else kind(e),source)
            owner_id=handle(e.get("ownerhandle"))
            owner=objects.get(owner_id,{}).get("name")
            if not owner and e.get("entmode")==2: owner="*Model_Space"
            if owner:
                self.num(f,"Block ownership",label,scope.casefold(),owner.casefold(),source)
            else:
                self.row(f,"Block ownership",label,OPEN,source,"No resolved owner in the dump")
            expected=dxf_fields(ref)
            got=field_map(e,objects,native.get(h))
            for key,want in expected.items():
                if key=="measurement":
                    val=got.get("storedMeasurement")
                    self.row(f,"Dimension","Computation "+label,UNSUP,source,f"Stored measurement {val!r}; no recomputation")
                    continue
                if key not in got:
                    self.row(f,"Raw fields",label+" / "+key,OPEN,source,"Field was not verified through this output path")
                    continue
                val=got[key]
                if key=="pictureBlock": want,val=want or None,val or None
                elif key=="block" and isinstance(val,str): val=val.casefold(); want=want.casefold()
                if kind(e)=="SPLINE" and key=="weights" and not want and val and all(w==1 for w in val): val=[]
                self.num(f,"Raw fields",label+" / "+key,want,val,source,
                         5.000001e-15 if key in ("startAngle","endAngle","angle","startParameter","endParameter") else 0.)
        for h,e in sorted(entities.items()):
            if h not in orig:
                self.row(f,"Raw inventory",h+" "+kind(e),FAIL,source,"Additional object in reader dump")
        for b in doc.blocks:
            if b.name.lower().startswith(("*model_space","*paper_space")):
                continue
            records=[e for e in objects.values() if e.get("object")=="BLOCK_HEADER" and b.name.casefold()==e.get("name","").casefold()]
            if len(records)==1 and "base_pt" in records[0]:
                self.num(f,"Blocks",b.name,tuple(b.block.dxf.base_point),records[0]["base_pt"],source)
            else:
                self.row(f,"Blocks",b.name,OPEN,source,"No matching named block base point")

    def analytic(self,f,d,typed,oracle):
        src="Original analytical DEV-79 oracle"
        self.num(f,"Reader","Format version",oracle["version"],d["FILEHEADER"]["version"],src)
        self.num(f,"Reader","$INSUNITS",oracle["unit"],d["HEADER"].get("INSUNITS",0),src)
        objects={handle(e):e for e in d["OBJECTS"] if handle(e)}
        native={}
        for probe in typed:
            layer=probe.get("layer") or objects.get(handle(objects.get(probe["handle"],{}).get("layer")),{}).get("name","")
            native[layer]=probe
        for case in oracle["geometry"]:
            layer,k=case["layer"],case["kind"]
            label=layer+" / "+k
            if layer.startswith("T_"):
                self.row(f,"Explode",label,UNSUP,src,"No analytical INSERT expansion entity API")
                if layer not in ("T_NEST","T_SHEAR"):
                    self.row(f,"ApplyTransform",label,UNSUP,src,"No general affine entity transform")
                if k=="ARC" and layer.startswith(("T_M90","T_M270")):
                    self.row(f,"Exact zero diagonal",label,UNSUP,src,"No general affine entity transform")
                continue
            p=native.get(layer)
            if k in ("ARC","CIRCLE") and layer in ("OCS_ARC","OCS_CIR"):
                self.samples(f,"OCS/WCS",label,case["points"],(p or {}).get("samples"),src)
            elif k=="SPLINE":
                samples=(p or {}).get("samples")
                self.samples(f,"Spline evaluation",label,case["points"],
                             samples[::256] if samples else None,src)
            else:
                self.row(f,"Direct geometry",label,OPEN,src,"This run sampled OCS and spline functions")
        if "fit" in oracle:
            p=native.get("FIT_ONLY",{})
            self.num(f,"Fit spline raw data","Fit points",oracle["fit"],p.get("fit"),src)
            for k in ("startTangent","endTangent"):
                self.num(f,"Fit spline raw data",k,[1,0,0],p.get(k),src)
            s=p.get("samples")
            self.samples(f,"Fit spline reconstruction","Three fit points",oracle["fit"],s[::512] if s else None,src)
            c=p.get("control",[])
            if p.get("reconstructed") and len(c)>1:
                tangents=[]
                for a,b in ((c[0],c[1]),(c[-2],c[-1])):
                    delta=[y-x for x,y in zip(a,b)]
                    scale=math.hypot(*delta)
                    tangents.append([x/scale for x in delta] if scale else delta)
                self.samples(f,"Fit spline reconstruction","Endpoint tangent directions",[[1,0,0]]*2,tangents,src)
            else:
                self.row(f,"Fit spline reconstruction","Endpoint tangent directions",FAIL,src,"No usable native reconstruction")
