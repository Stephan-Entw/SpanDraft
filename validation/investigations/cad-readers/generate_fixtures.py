"""Create independent fixtures and closed-form reference data. Requires ezdxf 1.4.3."""
import argparse
from math import cos, sin, sqrt, pi, tau
from pathlib import Path
import json
import subprocess
import shutil

import ezdxf
from ezdxf.entities import factory
from ezdxf.lldxf.extendedtags import ExtendedTags

P = (0, .25, .5, .75, 1)


def build(folder, oda=None, libre=None):
    folder.mkdir(parents=True, exist_ok=True)
    doc = ezdxf.new("R2018")
    doc.units = 1
    model = doc.modelspace()
    expected = []

    def contour(layer, kind, points, *, closed=False, circular=None):
        expected.append(dict(layer=layer, kind=kind, points=points, closed=closed, circular=circular))

    def attr(layer):
        if layer not in doc.layers:
            doc.layers.new(layer)
        return {"layer": layer}

    block = doc.blocks.new("CURVES")
    block.add_line((1, 2), (4, 3), dxfattribs=attr("LEAF"))
    block.add_arc((2, 1), 3, 10, 112, dxfattribs=attr("LEAF"))
    block.add_circle((-3, 2), 2, dxfattribs=attr("LEAF"))
    block.add_ellipse((3, -1), major_axis=(4, 3, 0), ratio=.4, start_param=.2, end_param=2.1, dxfattribs=attr("LEAF"))

    def block_values(tag, f, is_circle):
        contour(tag, "LINE", [f(1+3*t, 2+t, 0) for t in P])
        contour(tag, "ARC", [f(2+3*cos((10+102*t)*pi/180), 1+3*sin((10+102*t)*pi/180), 0) for t in P], circular=is_circle)
        contour(tag, "CIRCLE", [f(-3+2*cos(t*tau), 2+2*sin(t*tau), 0) for t in P], closed=True, circular=is_circle)
        contour(tag, "ELLIPSE", [
            f(3+4*cos(.2+1.9*t)-1.2*sin(.2+1.9*t), -1+3*cos(.2+1.9*t)+1.6*sin(.2+1.9*t), 0) for t in P
        ], circular=False)

    for tag, angle, c, s, sx, sy, tx, ty in [
        ("T_R15",15,(sqrt(6)+sqrt(2))/4,(sqrt(6)-sqrt(2))/4,1,1,15,12),
        ("T_R45",45,sqrt(.5),sqrt(.5),1,1,33,12),
        ("T_R90",90,0,1,1,1,51,12),
        ("T_M90",90,0,1,-1,1,69,12),
        ("T_M270",270,0,-1,-1,1,87,12),
        ("T_UNI",45,sqrt(.5),sqrt(.5),2,2,105,12),
        ("T_ANI",45,sqrt(.5),sqrt(.5),2,.5,130,12),
        ("T_SHIFT",0,1,0,1,1,150,12),
        ("T_R45_ORIGIN",45,sqrt(.5),sqrt(.5),1,1,0,0),
    ]:
        model.add_blockref("CURVES", (tx,ty), dxfattribs=attr(tag) | {"rotation":angle,"xscale":sx,"yscale":sy})
        block_values(tag, lambda x,y,z: (tx+c*sx*x-s*sy*y, ty+s*sx*x+c*sy*y, z), abs(sx)==abs(sy))

    ellipse_block=doc.blocks.new("ELL")
    ellipse_block.add_ellipse((0,0),major_axis=(4,0,0),ratio=.5,start_param=.1,end_param=1.5)
    for tag,y in [("T_E_ID",0),("T_E_SHIFT",-1)]:
        model.add_blockref("ELL",(0,y),dxfattribs=attr(tag))
        contour(tag,"ELLIPSE",[(4*cos(.1+1.4*t),y+2*sin(.1+1.4*t),0) for t in P],circular=False)
    centered=doc.blocks.new("ARC_AT_ORIGIN")
    centered.add_arc((0,0),3,10,112)
    for angle,sign in [(90,-1),(270,1)]:
        tag=f"T_M{angle}_ORIGIN"
        model.add_blockref("ARC_AT_ORIGIN",(0,0),dxfattribs=attr(tag)|{"rotation":angle,"xscale":-1})
        contour(tag,"ARC",[(sign*3*sin((10+102*t)*pi/180),sign*3*cos((10+102*t)*pi/180),0) for t in P],circular=True)

    # Explicit expanded formulas: inner 90° mirror around (2,1) then outer 90° around (1,2), or an anisotropic 45° outer.
    inner = doc.blocks.new("INNER", base_point=(2,1))
    inner.add_line((3,1), (3,4), dxfattribs=attr("LEAF"))
    inner.add_arc((3,1), 2, 0, 90, dxfattribs=attr("LEAF"))
    parent = doc.blocks.new("PARENT", base_point=(1,2))
    parent.add_blockref("INNER", (5,7), dxfattribs={"xscale":-1, "rotation":90})
    model.add_blockref("PARENT", (10,20), dxfattribs=attr("T_NEST") | {"rotation":90, "xscale":2, "yscale":2})
    contour("T_NEST", "LINE", [(2,28-6*t,0) for t in P])
    contour("T_NEST", "ARC", [(2+4*cos(t*pi/2),28-4*sin(t*pi/2),0) for t in P], circular=True)
    inner2 = doc.blocks.new("INNER_DIAGONAL")
    inner2.add_blockref("CURVES", (2,3), dxfattribs={"rotation":45})
    model.add_blockref("INNER_DIAGONAL", (30,40), dxfattribs=attr("T_SHEAR") | {"xscale":2,"yscale":.5})
    block_values("T_SHEAR", lambda x,y,z: (34+sqrt(2)*(x-y),41.5+sqrt(.125)*(x+y),z), False)

    # N=(0,.6,.8), arbitrary axis basis X=(-1,0,0), Y=(0,-.8,.6).
    normal = (0,.6,.8)
    ocs = lambda x,y,z: (-x, -.8*y+.6*z, .6*y+.8*z)
    model.add_arc((2,3,4), 2, 0, 90, dxfattribs=attr("OCS_ARC")|{"extrusion":normal})
    contour("OCS_ARC","ARC",[ocs(2+2*cos(t*pi/2),3+2*sin(t*pi/2),4) for t in P], circular=True)
    model.add_circle((2,3,4), 2, dxfattribs=attr("OCS_CIR")|{"extrusion":normal})
    contour("OCS_CIR","CIRCLE",[ocs(2+2*cos(t*tau),3+2*sin(t*tau),4) for t in P], circular=True, closed=True)
    model.add_ellipse((2,3,4), major_axis=(2,0,0), ratio=.5, start_param=0, end_param=pi,
                      dxfattribs=attr("OCS_ELL")|{"extrusion":normal})
    contour("OCS_ELL","ELLIPSE",[(2+2*cos(t*pi),3+.8*sin(t*pi),4-.6*sin(t*pi)) for t in P], circular=False)
    model.add_line((2,3,4),(5,8,2), dxfattribs=attr("OCS_LIN")|{"extrusion":normal})
    contour("OCS_LIN","LINE",[(2+3*t,3+5*t,4-2*t) for t in P])
    model.add_blockref("CURVES",(6,8,2),dxfattribs=attr("T_OCS")|{"rotation":90,"extrusion":normal})
    block_values("T_OCS",lambda x,y,z: ocs(6-y,8+x,2+z),True)

    model.add_lwpolyline([(0,0,1),(4,0,0),(4,3,-1)], format="xyb", close=True,
                         dxfattribs=attr("OCS_LW")|{"extrusion":normal,"elevation":2})
    contour("OCS_LW","ARC",[ocs(2-2*cos(t*pi),-2*sin(t*pi),2) for t in P], circular=True)
    contour("OCS_LW","LINE",[ocs(4,3*t,2) for t in P])
    contour("OCS_LW","ARC",[ocs(2+2*cos(t*pi)+1.5*sin(t*pi),1.5+1.5*cos(t*pi)-2*sin(t*pi),2) for t in P], circular=True)
    model.add_polyline2d([(0,0,-1),(4,0,0),(4,3,0)],format="xyb",dxfattribs=attr("LEGACY")|{"elevation":(0,0,3)})
    contour("LEGACY","ARC",[(2-2*cos(t*pi),2*sin(t*pi),3) for t in P], circular=True)
    contour("LEGACY","LINE",[(4,3*t,3) for t in P])
    model.add_polyline3d([(0,1,2),(4,3,6)],dxfattribs=attr("POLY3D"))
    contour("POLY3D","LINE",[(4*t,1+2*t,2+4*t) for t in P])

    weights = (1,sqrt(.5),1)
    model.add_rational_spline([(2,0),(2,2),(0,2)], weights, degree=2, knots=[0,0,0,1,1,1], dxfattribs=attr("RATIONAL"))
    def rational(t):
        a = (1-t)**2
        b = 2*t*(1-t)*sqrt(.5)
        c = t*t
        return (2*(a+b)/(a+b+c),2*(b+c)/(a+b+c),0)
    contour("RATIONAL","SPLINE",[rational(t) for t in P])
    fit = model.add_spline([(10,0),(12,2),(14,0)],dxfattribs=attr("FIT_ONLY"))
    fit.dxf.start_tangent = (1,0,0)
    fit.dxf.end_tangent = (1,0,0)
    dimension = model.add_aligned_dim((1,1),(4,5),2,text="override",dxfattribs=attr("MEASUREMENT"))
    dimension.render()
    doc.saveas(folder/"01-transform.dxf")
    doc.saveas(folder/"06-transform-binary.dxf",fmt="bin")

    old = ezdxf.new("R2000")
    old.units = 1
    model = old.modelspace()
    # Isolated independent R2000 fixture convertible to DWG, including a nonzero rotation/base.
    base = old.blocks.new("BASE",base_point=(1,2))
    base.add_line((1,2),(4,6))
    base.add_arc((2,2),2,0,90)
    base.add_circle((4,4),2)
    for layer in ("T_OLD","DWG_DIM"):
        old.layers.new(layer)
    model.add_blockref("BASE",(16,24),dxfattribs={"layer":"T_OLD","rotation":90,"xscale":-2,"yscale":2})
    model.add_aligned_dim((1,1),(4,5),2,dxfattribs={"layer":"DWG_DIM"})
    path = folder/"02-inch-R2000.dxf"
    old.saveas(path)
    old_expected = [
        dict(layer="T_OLD",kind="LINE",points=[(16-8*t,24-6*t,0) for t in P],closed=False,circular=None),
        dict(layer="T_OLD",kind="ARC",points=[(16-4*sin(t*pi/2),22-4*cos(t*pi/2),0) for t in P],closed=False,circular=True),
        dict(layer="T_OLD",kind="CIRCLE",points=[(12-4*sin(t*tau),18-4*cos(t*tau),0) for t in P],closed=True,circular=True),
    ]
    if libre:
        log = subprocess.run([str(libre),"--as","r2000","-y","-o",str(folder/"03-libre-writer-diagnostic.dwg"),str(path)],
                             capture_output=True,check=True,timeout=60)
        (folder/"dwg-generation.log").write_bytes(log.stdout+log.stderr)
    (folder/"00-invalid.dwg").write_bytes(b"AC1015"+bytes(7))
    (folder/"04-invalid.dxf").write_text("0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC9999\n0\nENDSEC\n0\nEOF\n",encoding="ascii")

    # A registered ezdxf ACAD_PROXY_ENTITY with no geometry payload, plus a regular line.
    proxy = ezdxf.new("R2000")
    p = factory.load(ExtendedTags.from_text(
        "0\nACAD_PROXY_ENTITY\n100\nAcDbEntity\n8\n0\n100\nAcDbProxyEntity\n90\n498\n91\n501\n92\n0\n93\n0\n95\n0\n70\n0\n"))
    proxy.modelspace().add_entity(p)
    proxy.modelspace().add_line((0,0),(1,1))
    proxy.saveas(folder/"05-proxy.dxf")

    gap = ezdxf.new("R2000")
    m = gap.modelspace()
    a=m.add_line((0,0),(1,0))
    b=m.add_line((1+2**-42,0),(2,0))
    c=m.add_line((20,0),(21,0))
    d=m.add_arc((20,0),1,0,45)
    e=m.add_arc((40,0),1,0,45)
    f=m.add_arc((39,0),2,0,120)
    gap.saveas(folder/"10-endpoints.dxf")
    (folder/"endpoint-oracle.json").write_text(json.dumps([
        [a.dxf.handle,"B",b.dxf.handle,"A","LINE–LINE",2**-42],
        [c.dxf.handle,"B",d.dxf.handle,"A","LINE–ARC",0],
        [e.dxf.handle,"A",f.dxf.handle,"A","ARC–ARC",0]
    ],ensure_ascii=False,indent=2),encoding="utf-8",newline="\n")

    transform={"geometry":expected, "unit":1, "dimensionLayer":"MEASUREMENT", "measurement":5, "fit":[(10,0,0),(12,2,0),(14,0,0)],
               "version":"AC1032"}
    old_reference={"geometry":old_expected,"unit":1,"dimensionLayer":"DWG_DIM","measurement":5,"version":"AC1015"}
    oracle={"01-transform.dxf":transform, "02-inch-R2000.dxf":old_reference,"06-transform-binary.dxf":transform}
    oracle["07-oda-transform-2018.dwg"]=transform
    oracle["08-oda-inch-2000.dwg"]=old_reference
    oracle["09-oda-R14.dwg"]=old_reference | {"unit":0,"version":"AC1014"}
    if oda:
        for src,ver,output in [("01-transform.dxf","ACAD2018","07-oda-transform-2018.dwg"),
                               ("02-inch-R2000.dxf","ACAD2000","08-oda-inch-2000.dwg"),
                               ("02-inch-R2000.dxf","ACAD14","09-oda-R14.dwg")]:
            exported=folder.parent/f"oda-{ver}"
            exported.mkdir(exist_ok=True)
            subprocess.run([str(oda),str(folder),str(exported),ver,"DWG","0","0",src],check=True,timeout=60)
            shutil.copyfile(exported/Path(src).with_suffix(".dwg").name, folder/output)
    (folder/"oracle.json").write_text(json.dumps(oracle,indent=2),encoding="utf-8",newline="\n")


if __name__ == "__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output",type=Path)
    parser.add_argument("--oda",type=Path,help="ODA File Converter executable for optional local DWGs")
    parser.add_argument("--libre-writer",type=Path,help="Optional LibreDWG 0.14 dxf2dwg executable")
    args=parser.parse_args()
    build(args.output.resolve(),args.oda.resolve() if args.oda else None,
          args.libre_writer.resolve() if args.libre_writer else None)
