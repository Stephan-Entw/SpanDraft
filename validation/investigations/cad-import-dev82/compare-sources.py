"""Cross-check selected Stage 1 claims from original DXF and independent DWG captures."""
import json
import math
import sys
from collections import Counter
from decimal import Decimal, localcontext
from pathlib import Path

import ezdxf

originals, captures, dwg_json = map(Path, sys.argv[1:])
outline_types = {"LINE", "ARC", "CIRCLE", "SPLINE", "POLYLINE", "LWPOLYLINE", "INSERT", "SOLID"}


def capture(name):
    return json.loads((captures / (name + ".json")).read_bytes())


def load_dxf(name):
    return ezdxf.readfile(originals / name)


def point(value):
    return tuple(value[k] for k in ("X", "Y", "Z"))


def close(actual, expected):
    # Comparison for these axis-aligned line snapshots, in SI or radians.
    assert math.isclose(actual, expected, rel_tol=1e-12, abs_tol=1e-15), (actual, expected)


for name, first in (
    ("Zwei Viereckprofil mit Rahmen.dxf", 0xEC),
    ("Zwei Viereckprofile Zwei Viereckprofile.dxf", 0xEC),
    ("Zwei Viereckprofile.dxf", 0x72),
):
    doc = load_dxf(name)
    report = capture(name)
    for trial in report["Attempts"]:
        if trial["Label"] not in ("50 x 60 rectangular profile", "other rectangular profile",
                                  "50 x 60 rectangular profile by crop"):
            continue
        offset = 4 if trial["Label"].startswith("other") else 0
        reference_handles = {first + offset + i for i in range(4)}
        lines = [doc.entitydb[f"{handle:X}"] for handle in reference_handles]
        endpoints = {tuple(p) for line in lines for p in (line.dxf.start, line.dxf.end)}
        x, y = [sorted({p[i] for p in endpoints}) for i in range(2)]
        assert len(x) == len(y) == 2 and len(endpoints) == 4
        assert all(sum(a != b for a, b in zip(line.dxf.start, line.dxf.end)) == 1 for line in lines)
        width, height = (x[1] - x[0]) / 1000, (y[1] - y[0]) / 1000
        iy, iz = width * height**3 / 12, height * width**3 / 12
        wy, wz = iy / (height / 2), iz / (width / 2)
        assert trial["Status"] == "Verified" and trial["Repeated"]
        snapshot = trial["Snapshot"]
        segments = snapshot["Outer"]["Segments"]
        assert not snapshot["Holes"] and len(segments) == 4
        assert all(segment["Arc"] is None for segment in segments)
        elements = {e["Id"]["Value"]: e for e in report["Document"]["Entities"]}
        actual_handles = {elements[s["Source"]["Entity"]["Value"]]["Origin"]["Handle"]["Value"] for s in segments}
        assert actual_handles == reference_handles
        frame = trial["Candidate"]["Plane"]["Frame"]
        assert point(frame["XAxis"]) == (1, 0, 0) and point(frame["YAxis"]) == (0, 1, 0)
        origin = point(frame["Origin"])
        vertices = sorted((((u - origin[0]) / 1000, (v - origin[1]) / 1000) for u, v, _ in endpoints))
        for actual, expected in zip(sorted((p["X"], p["Y"]) for p in snapshot["Points"]), vertices):
            close(actual[0], expected[0])
            close(actual[1], expected[1])
        props = trial["Core"]["GeometryProperties"]
        close(props["Area"]["SquareMeters"], width * height)
        close(props["Centroid"]["Y"]["Meters"], (vertices[0][0] + vertices[-1][0]) / 2)
        close(props["Centroid"]["Z"]["Meters"], (vertices[0][1] + vertices[-1][1]) / 2)
        for key, expected in (("Iy", iy), ("Iz", iz), ("Iyz", 0), ("I1", max(iy, iz)), ("I2", min(iy, iz))):
            close(props[key]["MetersToTheFourth"], expected)
        close(props["PrincipalAxisAngleRadians"], 0 if iy > iz else -math.pi / 2)
        for axis, modulus in zip(trial["Core"]["Axes"], (wy, wz)):
            for field in ("PositiveSectionModulus", "NegativeSectionModulus"):
                close(axis[field]["CubicMeters"], modulus)
        assert [axis["AxisDesignation"] for axis in trial["Core"]["Axes"]] == ["Y", "Z"]
        print(name, trial["Label"], "analytic line rectangle agrees")


dxf = load_dxf("Profil.dxf")
for name in sorted(p.name for p in originals.glob("*.dwg")):
    decoded = json.loads((dwg_json / (name + ".json")).read_bytes())
    objects = {o["handle"][-1]: o for o in decoded["OBJECTS"] if "handle" in o}
    product = capture(name)
    lines = {e["Origin"]["Handle"]["Value"]: e["Origin"]["SourceType"] for e in product["Document"]["Entities"]
             if e["Origin"]["SourceType"] in outline_types and e["Origin"]["Handle"]["HasValue"]}
    source_lines = {h: o["entity"].replace("POLYLINE_2D", "POLYLINE") for h, o in objects.items()
                    if o.get("entity") in outline_types | {"POLYLINE_2D"}}
    print(name, "outline/placement/SOLID handles", len(lines), len(source_lines),
          "product-only", sorted(lines.keys() - source_lines.keys()),
          "decoder-only", sorted(source_lines.keys() - lines.keys()),
          "type mismatches", [(h, t, source_lines[h]) for h, t in lines.items() if h in source_lines and source_lines[h] != t])
    if name == "C-Profil-Inventor.dwg":
        print(" view-style object handles", [(h, o["object"]) for h, o in objects.items()
                                             if o.get("object") in ("SECTIONVIEWSTYLE", "DETAILVIEWSTYLE")])
        continue
    record = {"Profil.dwg": 476, "Profil_ohne Rahmen.dwg": 253, "Zwei Viereckprofile.dwg": 175}[name]
    assert objects[record]["object"] == "XRECORD"
    assert [360, 105] in objects[record]["xdata"] and objects[105]["object"] == "SUN"
    assert objects[105]["ownerhandle"][-1] == record
    print(" XRecord/SUN confirmed", record, 105)

    if name == "Profil.dwg":
        splines = [o for o in objects.values() if o.get("entity") == "SPLINE"]
        counts = Counter()
        maximum = 0
        for o in splines:
            dxf_curve = dxf.entitydb[f"{o['handle'][-1]:X}"]
            assert len(dxf_curve.fit_points) == len(o["fit_pts"])
            maximum = max(maximum, *(math.dist(p, q) for p, q in zip(dxf_curve.fit_points, o["fit_pts"])))
            counts[(o["scenario"], o["degree"], tuple(o["beg_tan_vec"]), tuple(o["end_tan_vec"]),
                    len(o.get("ctrl_pts", [])), len(o.get("knots", [])),
                    "knotparam" in o)] += 1
        print(" SPLINE variants", dict(counts), "max paired fit-point delta in drawing units", maximum)

legacy = load_dxf("8080.dxf")
elevations = sorted((p.dxf.handle, p.dxf.elevation.z) for p in legacy.modelspace().query("POLYLINE"))
print("8080.dxf independent POLYLINE elevation groups", elevations)
manufacturer = load_dxf("1108061.dxf")
arc = manufacturer.entitydb["172"]
line = manufacturer.entitydb["12C"]
delta = math.dist(tuple(arc.end_point), tuple(line.dxf.start))
print("1108061.dxf ARC 172 angular end and line 12C endpoint delta (drawing units)", arc.dxf.end_angle, delta)

# Report the original ASCII spelling, including precision visible in the ARC group.
records = (originals / "1108061.dxf").read_bytes().splitlines()
pairs = [(int(code), value.strip().decode("latin1")) for code, value in zip(records[::2], records[1::2])]
start = next(i for i, pair in enumerate(pairs) if pair == (5, "172"))
end = next(i for i, pair in enumerate(pairs[start + 1:], start + 1) if pair[0] == 0)
print(" ARC 172 degree tokens", [(code, value, Decimal(value).as_tuple().exponent)
                                 for code, value in pairs[start:end] if code in (50, 51)])

# Recompute the analytic-radius refusal independently from the stored candidate
# joint, translation and confirmed scale. Float conversion mirrors SI rounding;
# Decimal evaluates the radial relation between the resulting binary64 points.
report = capture("1108061.dxf")
trial = next(a for a in report["Attempts"] if a["Label"] == "explicit joins on the selected contour")
finding, = trial["Findings"]
assert finding["Issue"] == "InsufficientPrecision"
arc_id = finding["Subject"]["Entity"]["Value"]
arc = report["RawGeometry"][str(arc_id)]
frame = trial["Candidate"]["Plane"]["Frame"]
assert point(frame["XAxis"]) == (1, 0, 0) and point(frame["YAxis"]) == (0, 1, 0)
scale = trial["Scale"]["MetersPerDrawingUnit"]

def meter_xy(p):
    return [Decimal((p[k] - frame["Origin"][k]) * scale) for k in ("X", "Y")]


with localcontext() as ctx:
    ctx.prec = 70
    radius = Decimal(arc["Radius"] * scale)
    center = meter_xy(arc["Center"])
    for node in trial["Candidate"]["Nodes"]:
        if any(e["Segment"] == finding["Subject"] for e in node["Endpoints"]):
            length = sum((x - y)**2 for x, y in zip(meter_xy(node["Point"]), center)).sqrt()
            limit = min(radius, length) * Decimal(2)**-47
            print("1108061.dxf ARC 163 radius residual / guard (m)", float(abs(length - radius)), float(limit))
