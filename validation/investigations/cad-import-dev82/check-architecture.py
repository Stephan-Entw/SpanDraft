"""Verify private architecture captures and report only aggregate evidence."""
from collections import Counter
from hashlib import sha256
from math import cos, isclose, pi, radians, remainder, sin
from pathlib import Path
import json
import sys


def dxf_records(path):
    lines = path.read_bytes().splitlines()
    pairs = list(zip(map(int, lines[::2]), (v.strip() for v in lines[1::2]), strict=True))
    starts = [i for i, (code, _) in enumerate(pairs) if code == 0] + [len(pairs)]
    section = b""
    for i, end in zip(starts, starts[1:]):
        kind = pairs[i][1]
        fields = pairs[i + 1:end]
        if kind == b"SECTION":
            section = fields[0][1]
        elif kind == b"ENDSEC":
            section = b""
        else:
            yield section, kind, fields


OBJECTS = {b"ACDBDETAILVIEWSTYLE", b"ACDBSECTIONVIEWSTYLE", b"CELLSTYLEMAP"}


def dxf_evidence(path):
    records = list(dxf_records(path))
    style = {}
    lines = {}
    dxf_handles = Counter()
    for section, kind, fields in records:
        values = dict(fields)
        handle = values.get(5)
        if handle is not None:
            dxf_handles[handle] += 1
        if kind in OBJECTS or kind == b"STYLE" and not values.get(2):
            assert section == (b"TABLES" if kind == b"STYLE" else b"OBJECTS")
            style[handle] = kind
        if section == b"ENTITIES" and kind == b"LINE":
            lines[int(handle, 16)] = tuple(tuple(float(values[c]) for c in codes)
                                            for codes in ((10, 20, 30), (11, 21, 31)))
    assert Counter(style.values()) == Counter(OBJECTS | {b"STYLE"})
    assert all(dxf_handles[handle] == 1 for handle in style)
    references = Counter()
    for section, kind, fields in records:
        for code, value in fields:
            if 330 <= code <= 369 and value in style:
                references[section, kind, code, style[value]] += 1
    assert references == {
        (b"TABLES", b"LTYPE", 340, b"STYLE"): 7,
        (b"OBJECTS", b"DICTIONARY", 350, b"ACDBDETAILVIEWSTYLE"): 1,
        (b"OBJECTS", b"DICTIONARY", 350, b"ACDBSECTIONVIEWSTYLE"): 1,
        (b"OBJECTS", b"DICTIONARY", 360, b"CELLSTYLEMAP"): 1,
    }
    return lines


def close(actual, expected, abs_tol):
    assert isclose(actual, expected, rel_tol=1e-8, abs_tol=abs_tol), (actual, expected)


def xyz(point):
    return tuple(point[k] for k in ("X", "Y", "Z"))


def check_a(attempt, document, lines, rotated):
    start = 0x370 if rotated else 0x18F
    handles = set(range(start, start + 4))
    source = {e["Id"]["Value"]: e["Origin"]["Handle"]["Value"] for e in document["Entities"]}
    snap = attempt["Snapshot"]
    segments = snap["Outer"]["Segments"]
    assert len(segments) == 4 and len(snap["Points"]) == 4 and not snap["Holes"]
    assert all(s["Arc"] is None and s["Gap"] is None for s in segments)
    assert {source[s["Source"]["Entity"]["Value"]] for s in segments} == handles
    assert attempt["Repeated"] and attempt["Core"] and "Error" not in attempt["Core"]
    summary = snap["Summary"]
    assert all(summary[k] == 0 for k in ("MergeCount", "GapCloseCount", "ApproximationSegmentCount"))
    frame = attempt["Candidate"]["Plane"]["Frame"]
    origin, u, v = map(xyz, (frame["Origin"], frame["XAxis"], frame["YAxis"]))
    expected_points = set()
    for seg in segments:
        expected = lines[source[seg["Source"]["Entity"]["Value"]]]
        expected_points.update(map(tuple, expected))
        actual = []
        for key in ("Start", "End"):
            p = snap["Points"][seg[key]["Value"]]
            actual.append(tuple(o + x * p["X"] * 1000 + y * p["Y"] * 1000 for o, x, y in zip(origin, u, v)))
        # Match both endpoints of the same stable source edge, allowing traversal reversal.
        for a, b in zip(sorted(actual), sorted(expected)):
            for x, y in zip(a, b):
                assert abs(x - y) <= 1e-6
    props = attempt["Core"]["GeometryProperties"]
    center_local = [props["Centroid"][key]["Millimeters"] for key in ("Y", "Z")]
    center_world = [o + x * center_local[0] + y * center_local[1] for o, x, y in zip(origin, u, v)]
    for a, coords in zip(center_world, zip(*expected_points)):
        assert abs(a - sum(coords) / 4) <= 1e-6

    angle = radians(17 if rotated else 0)
    iy, iz = 320000, 720000
    expected = (iy * cos(angle)**2 + iz * sin(angle)**2,
                iz * cos(angle)**2 + iy * sin(angle)**2,
                (iz - iy) * sin(angle) * cos(angle), iz, iy)
    # This fixture compares drawing-aligned tensors and direction.
    assert u == (1, 0, 0) and v == (0, 1, 0)
    for key, value in zip(("Iy", "Iz", "Iyz", "I1", "I2"), expected):
        close(props[key]["MillimetersToTheFourth"], value, 1e-8)
    close(props["Area"]["SquareMillimeters"], 2400, 1e-9)
    assert abs(remainder(props["PrincipalAxisAngleRadians"] - (angle + pi / 2), pi)) <= radians(0.01)
    axes = attempt["Core"]["Axes"]
    assert [a["AxisDesignation"] for a in axes] == (["U", "V"] if rotated else ["Y", "Z"])
    moduli = (24000, 16000) if rotated else (16000, 24000)
    for axis, value in zip(axes, moduli):
        for side in ("Positive", "Negative"):
            close(axis[side + "SectionModulus"]["CubicMillimeters"], value, 1e-8)


def outcome(trial):
    return trial["Status"], tuple(f["Issue"] for f in trial["Findings"])


VERIFIED = ("Verified", ())
BLOCKED = ("Blocked", ("CandidateBlocked",))
DECISION = ("DecisionRequired", ("CandidateUnresolved",))


def dwg_evidence(pair, document, geometry, decoded):
    assert decoded["HEADER"]["INSUNITS"] == 4
    objects = {o["handle"][-1]: o for o in decoded["OBJECTS"] if "handle" in o}
    for kind in ("SECTIONVIEWSTYLE", "DETAILVIEWSTYLE"):
        style, = (o for o in objects.values() if o.get("object") == kind)
        assert "entity" not in style
        h = style["handle"][-1]
        owner = objects[style["ownerhandle"][-1]]
        assert owner["object"] == "DICTIONARY" and h in [ref[-1] for ref in owner["items"].values()]
    selected = {
        "A": [*range(0x18F, 0x193), *range(0x370, 0x374)], "B": range(0x16F, 0x188),
        "C1": (0x16F, 0x170), "C2": (0x16F, 0x170), "D1": range(0x1BA, 0x1BD),
        "D2": range(0x1B6, 0x1BE),
    }[pair]
    product = {e["Origin"]["Handle"]["Value"]: e for e in document["Entities"] if e["Origin"]["Handle"]["HasValue"]}
    for handle in selected:
        e = product[handle]
        raw = geometry[str(e["Id"]["Value"])]
        native = objects[handle]
        kind = native["entity"]
        assert native["entmode"] == 2 and kind == e["Origin"]["SourceType"]
        if kind == "LINE":
            vector(xyz(raw["Start"]), native["start"])
            vector(xyz(raw["End"]), native["end"])
        if kind in ("ARC", "CIRCLE", "ELLIPSE"):
            vector(xyz(raw["Center"]), native["center"])
            vector(xyz(raw["Normal"]), native["extrusion"])
        if kind in ("ARC", "CIRCLE"):
            scalar(raw["Radius"], native["radius"])
        if kind == "ARC":
            scalar(raw["Start"]["Value"], native["start_angle"])
            scalar(raw["End"]["Value"], native["end_angle"])
        if kind == "ELLIPSE":
            vector(xyz(raw["MajorAxis"]), native["sm_axis"])
            scalar(raw["Ratio"], native["axis_ratio"])
            scalar(raw["StartParameter"], native["start_angle"])
            scalar(raw["EndParameter"], native["end_angle"])
        if kind == "SPLINE":
            assert raw["Degree"] == native["degree"] == 3 and not native["weighted"]
            assert len(raw["ControlPoints"]) == len(native["ctrl_pts"]) == 74
            assert len(raw["Knots"]) == len(native["knots"]) == 78
            vector(raw["Knots"], native["knots"])
            for a, b in zip(raw["ControlPoints"], native["ctrl_pts"]):
                vector(xyz(a), (b["x"], b["y"], b["z"]))
    symbols = {"D1": (0x84F, [0x848]), "D2": (0x1B5, [0x1A2, 0x1AE])}
    if pair in symbols:
        insert, handles = symbols[pair]
        occurrence = objects[insert]
        assert occurrence["entity"] == "INSERT"
        for handle in handles:
            solid = objects[handle]
            assert solid["entity"] == "SOLID" and solid["corner1"] == solid["corner4"]
            assert solid["ownerhandle"][-1] == occurrence["block_header"][-1]
    if pair == "D2":
        hatch = objects[0x1C7]
        assert hatch["entity"] == "HATCH" and hatch["style"] == 0
        assert [p["flag"] for p in hatch["paths"]] == [1, 0]
        segments = [(o["start"][:2], o["end"][:2]) for o in (objects[h] for h in selected)]
        assert sum(len(p["segs"]) for p in hatch["paths"]) == len(segments) == 8
        for path in hatch["paths"]:
            for edge in path["segs"]:
                assert edge["curve_type"] == 1
                stored = (edge["first_endpoint"], edge["second_endpoint"])
                match, = [s for s in segments if distance(s, stored) < 1e-10]
                segments.remove(match)

    return {h: (objects[h]["start"], objects[h]["end"]) for h in selected if objects[h]["entity"] == "LINE"}


def scalar(a, b):
    assert isclose(a, b, rel_tol=1e-12, abs_tol=1e-12), (a, b)


def vector(a, b):
    for x, y in zip(a, b, strict=True):
        scalar(x, y)


def distance(a, b):
    return min(max(abs(x - y) for p, q in zip(a, order) for x, y in zip(p, q)) for order in (b, b[::-1]))


def private_runs(originals, captures, decoded_dwg):
    manifest = {}
    for line in Path(__file__).with_name("INVENTOR-SHA256SUMS").read_text(encoding="utf-8").splitlines():
        digest, name = line.split(maxsplit=1)
        manifest[name] = digest.lower()
    assert len(manifest) == 12
    references = {p.name.split()[0]: dxf_evidence(p) for p in originals.glob("*.dxf")}
    assert set(references) == {"A", "B", "C1", "C2", "D1", "D2"}
    counts = Counter()
    for name, digest in manifest.items():
        path = originals / name
        assert sha256(path.read_bytes()).hexdigest() == digest
        report = json.loads((captures / (name + ".json")).read_bytes())
        assert report["Sha256"] == digest and report["Read"] == "Partial"
        pair, ext = name.split()[0], path.suffix
        lines = references[pair]
        if ext == ".dwg":
            decoded = json.loads((decoded_dwg / (pair + ".json")).read_bytes())
            lines = dwg_evidence(pair, report["Document"], report["RawGeometry"], decoded)
        expected_notices = 9 if ext == ".dxf" else 2
        assert sum(d["Code"] == "ReaderNotice" and d["Impact"] == "ContourCompletenessUncertain"
                   for d in report["Diagnostics"]) == expected_notices
        baseline = [a for a in report["Attempts"] if not a["Label"].startswith("DIAGNOSTIC ")]
        counts["baseline"] += len(baseline)
        counts["diagnostic"] += len(report["Attempts"]) - len(baseline)
        assert all(a["Snapshot"] is None for a in baseline)
        selected = [a for a in baseline if a["Label"].endswith(": selected entities")]
        assert selected and all(outcome(a) == BLOCKED for a in selected)
        by_label = {a["Label"]: a for a in report["Attempts"]}
        for a in selected:
            label = a["Label"]
            notice = by_label["DIAGNOSTIC notice isolation: " + label]
            joined = by_label["DIAGNOSTIC notice isolation: " + label.replace(
                "selected entities", "explicit close-pair joins")]
            if pair == "A":
                assert outcome(notice) == VERIFIED
                assert not any(e["Origin"]["SourceType"] == "SOLID"
                               for e in a["Candidate"]["Source"]["Elements"])
                check_a(notice, report["Document"], lines, label.startswith("rotated"))
            elif pair == "B" and label.startswith("C section"):
                assert outcome(notice) == DECISION
                assert outcome(joined) == (VERIFIED if ext == ".dwg" else ("Blocked", ("InvalidBoundary",)))
            elif pair in ("B", "C1", "C2"):
                assert outcome(notice) == VERIFIED and len(notice["Snapshot"]["Holes"]) == 1
            else:
                assert outcome(notice) == BLOCKED
                findings = Counter(f["Issue"] for f in notice["Candidate"]["Source"]["Findings"])
                for issue in ("InvalidClassification", "SourceUnavailable", "UnsupportedRelevance",
                              "SourceCompletenessUncertain"):
                    assert findings[issue] == (1 if pair == "D1" else 2)
                variant = by_label["DIAGNOSTIC symbol isolation: " + label]
                repaired = by_label["DIAGNOSTIC symbol isolation: " + label.replace(
                    "selected entities", "explicit close-pair joins")]
                if pair == "D1":
                    assert outcome(variant) == ("DecisionRequired", ("MaterialSelectionRequired",))
                    assert len(variant["Regions"]) == 2
                else:
                    assert outcome(variant) == (VERIFIED if ext == ".dxf" else DECISION)
                    assert outcome(repaired) == VERIFIED and len(repaired["Snapshot"]["Holes"]) == 1
                    close(repaired["Core"]["GeometryProperties"]["Area"]["SquareMillimeters"], 1075.2, 1e-9)
            print(pair, ext, label, "baseline", a["Status"], "diagnostic", outcome(notice), outcome(joined))
    assert counts == {"baseline": 116, "diagnostic": 40}
    print("All 12 hashes match. A agrees with the per-format line inventories and analytic rectangle references.")


def controls(captures):
    report = json.loads((captures / "architecture-control.dxf.json").read_bytes())
    assert report["Read"] == "Complete"
    trials = {a["Label"]: a for a in report["Attempts"]}
    paths = {
        "authored rectangle": VERIFIED, "with annotation": VERIFIED,
        "missing edge": DECISION, "real 0.5 micron gap": DECISION, "without scale confirmation": DECISION,
        "late outer choice with unrelated self-crossing ring": ("Blocked", ("InvalidBoundary",)),
        "late outer choice with remote elevated ring": BLOCKED,
        "outer with hole": VERIFIED, "explicitly omitting a potential hole changes area": VERIFIED,
        "located unsupported graphic": BLOCKED, "crop with distant unsupported graphic": BLOCKED,
        "DIAGNOSTIC distant graphic quarantined": VERIFIED, "unlocated possible missing hole": BLOCKED,
        "selected unavailable edge": BLOCKED, "analytic ellipse touches outer edge": VERIFIED,
        "analytic ellipse has positive clearance": VERIFIED,
        "analytic ellipse crosses outer edge": ("Blocked", ("BoundaryRelationshipUnproved",)),
    }
    assert trials.keys() == paths.keys()
    for name, expected in paths.items():
        assert outcome(trials[name]) == expected, (name, outcome(trials[name]))
    for name, value in (("authored rectangle", 2400), ("with annotation", 2400), ("outer with hole", 2300),
                        ("explicitly omitting a potential hole changes area", 2400)):
        close(trials[name]["Core"]["GeometryProperties"]["Area"]["SquareMillimeters"], value, 1e-9)
    touch = trials["analytic ellipse touches outer edge"]
    assert len(touch["Snapshot"]["Holes"]) == 1 and "Error" not in touch["Core"]
    assert 0 < touch["Snapshot"]["Summary"]["TotalBoundMeters"] <= 1e-5
    for case, expected in (("rectangle", VERIFIED), ("gap", DECISION), ("tangent", VERIFIED)):
        file = json.loads((captures / f"architecture-{case}.dxf.json").read_bytes())
        assert file["Read"] == "Complete"
        regular, = [a for a in file["Attempts"] if a["Label"].lower() == "*model_space confirmed scale"]
        assert outcome(regular) == expected
        if case == "tangent":
            original, isolated = regular["Snapshot"], touch["Snapshot"]
            assert original["Points"] == isolated["Points"] and original["Summary"] == isolated["Summary"]
            assert len(original["Holes"]) == 1 and len(original["Holes"][0]["Segments"]) == 128
            assert regular["Core"] == touch["Core"]
    print("All independent control outcomes reproduced, including the accepted polygon of the touching ellipse.")


if __name__ == "__main__":
    originals, captures, control_captures, decoded_dwg = map(Path, sys.argv[1:])
    private_runs(originals, captures, decoded_dwg)
    controls(control_captures)
