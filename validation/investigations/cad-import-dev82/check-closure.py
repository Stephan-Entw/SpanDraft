"""Compare six selected original exports with the automatic product captures.

Usage: check-closure.py ORIGINALS LIBREDWG_JSON AUTOMATIC_HISTORY [TOLERANCE_MM]
All inputs and any redirected output stay outside the repository.
"""
import cmath
from collections import defaultdict
from dataclasses import dataclass
from hashlib import sha256
from importlib import import_module
import json
from math import atan2, cos, fsum, hypot, isclose, pi, radians, remainder, sin, tan, tau
from pathlib import Path
import sys

integrate = import_module("arc-approximation-reference").integrate
dxf_records = import_module("check-architecture").dxf_records
JOIN = 1e-6  # mm, see the closure comparison criteria


@dataclass(frozen=True)
class Curve:
    start: complex
    end: complex
    center: complex | None = None
    sweep: float = 0

    def at(self, t):
        if self.center is None:
            return self.start + t * (self.end - self.start)
        return self.center + (self.start - self.center) * cmath.exp(1j * t * self.sweep)

    def integral(self, origin):
        # Split circles and large arcs before using the existing Fourier integral.
        points = [self.at(i / 4) - origin for i in range(5)]
        return list(map(fsum, zip(*(integrate((a.real, a.imag, tan(self.sweep / 16)),
                                             (b.real, b.imag))
                                    for a, b in zip(points, points[1:])))))

    def support(self, normal):
        endpoints = max((p / normal).real for p in (self.start, self.end))
        if self.center is None:
            return endpoints
        radial = self.start - self.center
        angle = cmath.phase(normal / radial) % tau
        if angle <= self.sweep:
            return (self.center / normal).real + abs(radial)
        return endpoints


def arc(center, radius, start, sweep):
    a = center + radius * cmath.exp(1j * start)
    return Curve(a, a if sweep == tau else center + radius * cmath.exp(1j * (start + sweep)), center, sweep)


def xy(vector):
    assert abs(vector[2]) <= JOIN, vector
    return complex(*vector[:2])


def vector(fields):
    return tuple(fields[k] for k in ("X", "Y", "Z"))


def from_dxf(path, inserts):
    records = {int(f[5], 16): (section, kind, f)
               for section, kind, fields in dxf_records(path) if 5 in (f := dict(fields))}

    def point(fields, code=10):
        return xy([float(fields.get(code + axis, 0)) for axis in (0, 10, 20)])

    offset, owner = 0j, None
    for handle in inserts:
        _, kind, fields = records[handle]
        assert kind == b"INSERT"
        assert all(float(fields.get(code, 1)) == 1 for code in (41, 42, 43))
        assert float(fields.get(50, 0)) == 0
        block, = [f for _, k, f in records.values() if k == b"BLOCK" and f[2] == fields[2]]
        if owner is not None:
            assert int(fields[330], 16) == owner
        owner = int(block[330], 16)
        offset += point(fields) - point(block)
    result = {}
    for handle, (section, kind, fields) in records.items():
        in_scope = int(fields.get(330, b"0"), 16) == owner if inserts else section == b"ENTITIES"
        if not in_scope:
            continue
        if kind not in (b"LINE", b"ARC", b"CIRCLE") or fields.get(6) == b"DOT_CENTER":
            continue
        assert [float(fields.get(code, default)) for code, default in ((210, 0), (220, 0), (230, 1))] == [0, 0, 1]
        start = point(fields) + offset
        if kind == b"LINE":
            result[handle] = Curve(start, point(fields, 11) + offset)
        else:
            angle = radians(float(fields.get(50, 0)))
            sweep = tau if kind == b"CIRCLE" else (radians(float(fields[51])) - angle) % tau
            result[handle] = arc(start, float(fields[40]), angle, sweep)
    return result


def from_dwg(path, inserts):
    objects = json.loads(path.read_bytes())["OBJECTS"]
    records = {o["handle"][-1]: o for o in objects if "handle" in o}
    offset, owner = 0j, None
    for handle in inserts:
        insert = records[handle]
        assert insert["entity"] == "INSERT" and insert["scale"] == [1, 1, 1] and insert["rotation"] == 0
        assert insert["extrusion"] == [0, 0, 1]
        if owner is not None:
            assert insert["ownerhandle"][-1] == owner
        owner = insert["block_header"][-1]
        offset += xy(insert["ins_pt"]) - xy(records[owner]["base_pt"])
    if inserts:
        block = records[owner]
        first, last = (records[block[k][-1]]["index"] for k in ("first_entity", "last_entity"))
        selected = [(o["handle"][-1], o) for o in objects[first:last + 1]]
        assert all(o["ownerhandle"][-1] == owner for _, o in selected)
        # The six centre marks are the stored first six LINEs of this block.
        marks, selected = selected[:6], selected[6:]
        assert all(o["entity"] == "LINE" and o["ltype"] == marks[0][1]["ltype"] for _, o in marks)
    else:
        selected = [(h, records[h]) for h in range(0x1AD, 0x1C1)]
    result = {}
    for handle, obj in selected:
        assert obj["extrusion"] == [0, 0, 1]
        if obj["entity"] == "LINE":
            result[handle] = Curve(xy(obj["start"]) + offset, xy(obj["end"]) + offset)
        else:
            assert obj["entity"] in ("ARC", "CIRCLE")
            start = obj.get("start_angle", 0)
            sweep = tau if obj["entity"] == "CIRCLE" else (obj["end_angle"] - start) % tau
            result[handle] = arc(xy(obj["center"]) + offset, obj["radius"], start, sweep)
    return result


def closed_rings(curves, origin):
    remaining = set(curves)
    rings, max_join = {}, 0
    ends = {(h, i): p for h, curve in curves.items() if curve.sweep != tau
            for i, p in enumerate((curve.start, curve.end))}
    partners = {}
    for key, point in ends.items():
        partner, = [k for k, p in ends.items() if k[0] != key[0] and abs(point - p) <= JOIN]
        partners[key] = partner
        max_join = max(max_join, abs(point - ends[partner]))
    while remaining:
        first = h = min(remaining)
        i, handles, integrals, boundary = 0, [], [], []
        while True:
            remaining.remove(h)
            handles.append(h)
            curve = curves[h]
            integrals.append([m * (-1 if i else 1) for m in curve.integral(origin)])
            boundary.append((curve, i))
            if curve.sweep == tau:
                break
            leave = h, 1 - i
            h, i = partners[leave]
            connector = Curve(ends[leave], ends[h, i])
            integrals.append(connector.integral(origin))
            boundary.append((connector, 0))
            if (h, i) == (first, 0):
                break
        moments = list(map(fsum, zip(*integrals)))
        rings[frozenset(handles)] = (moments if moments[0] > 0 else [-m for m in moments], boundary)
    return rings, max_join


def contains(boundary, witness):
    angles = []
    for curve, reversed_direction in boundary:
        # A chord has the same winding contribution if its swept circular
        # segment cannot hit the witness. The distance test proves that.
        count = 64 if curve.center is not None else 1
        sagitta = (2 * abs(curve.start - curve.center) * sin(curve.sweep / (4 * count))**2
                   if curve.center is not None else 0)
        points = [curve.at(i / count) - witness for i in range(count + 1)]
        for a, b in zip(points, points[1:]):
            step = b - a
            t = min(1, max(0, -(a / step).real)) if step else 0
            assert abs(a + t * step) > sagitta + JOIN
            angle = cmath.phase(b / a)
            angles.append(-angle if reversed_direction else angle)
    turns = fsum(angles) / tau
    winding = round(turns)
    assert abs(turns - winding) < 1e-8 and winding in (-1, 0, 1)
    return winding != 0


def geometric_error(curve, pieces):
    if curve.center is None:
        (a, b, arc_data), = pieces
        assert arc_data is None
        return min(max(abs(a - curve.start), abs(b - curve.end)),
                   max(abs(a - curve.end), abs(b - curve.start)))
    radius = abs(curve.start - curve.center)
    if pieces[0][2] is not None:
        (a, b, data), = pieces
        c, r, full, ccw = data
        assert full == (curve.sweep == tau)
        if full:
            assert a == b and abs(abs(a - c) - r) <= JOIN
            return abs(c - curve.center) + abs(r - radius)
        if not ccw:
            a, b = b, a
        angles = [abs(cmath.phase(actual / expected)) for actual, expected in
                  ((a - c, curve.start - curve.center), (b - c, curve.end - curve.center))]
        sweep = cmath.phase((b - c) / (a - c)) % tau
        assert abs(sweep - curve.sweep) < JOIN / radius * 2
        parameter_bound = abs(c - curve.center) + abs(r - radius) + radius * max(angles)
        return max(parameter_bound, abs(a - curve.start), abs(b - curve.end))

    # Project each vertex onto the source circle. Verify directed angular coverage.
    # By linear interpolation, endpoint offsets plus circular sagitta bound each
    # final chord against the corresponding continuous source arc.
    assert all(data is None for _, _, data in pieces)
    if abs(pieces[0][0] - curve.end) < abs(pieces[0][0] - curve.start):
        pieces = [(b, a, None) for a, b, _ in reversed(pieces)]
    a0, b1 = pieces[0][0], pieces[-1][1]
    assert max(abs(a0 - curve.start), abs(b1 - curve.end)) <= JOIN
    assert all(b == a for (_, b, _), (a, _, _) in zip(pieces, pieces[1:]))
    steps = [cmath.phase((b - curve.center) / (a - curve.center)) for a, b, _ in pieces]
    assert all(0 < angle < pi for angle in steps) and abs(fsum(steps) - curve.sweep) < 2 * JOIN / radius
    radial = max(abs(abs(p - curve.center) - radius) for a, b, _ in pieces for p in (a, b))
    return radial + abs(a0 - curve.start) + abs(b1 - curve.end) + 2 * radius * sin(max(steps) / 4)**2


def compare(name, report, curves, label, expected_holes, tolerance):
    trial, = [t for t in report["Attempts"] if t["Label"] == label]
    assert trial["Status"] == "Verified" and trial["Repeated"]
    snapshot, props = trial["Snapshot"], trial["Core"]["GeometryProperties"]
    assert trial["Scale"]["MetersPerDrawingUnit"] == .001
    frame = trial["Candidate"]["Plane"]["Frame"]
    assert vector(frame["XAxis"]) == (1, 0, 0) and vector(frame["YAxis"]) == (0, 1, 0)
    origin = xy(vector(frame["Origin"]))
    rings, close_bound = closed_rings(curves, origin)
    outer = max(rings, key=lambda keys: rings[keys][0][0])
    assert len(rings) == len(snapshot["Holes"]) + 1 == expected_holes + 1
    for keys in rings:
        witness = curves[min(keys)].start
        assert all(contains(boundary, witness) == (other == outer)
                   for other, (_, boundary) in rings.items() if other != keys)
    identity = {e["Id"]["Value"]: e["Origin"]["Handle"]["Value"] for e in report["Document"]["Entities"]}

    def world(p):
        return origin + 1000 * complex(p["X"], p["Y"])

    bound, seen = 0, set()
    for index, ring in enumerate([snapshot["Outer"], *snapshot["Holes"]]):
        pieces = defaultdict(list)
        for segment in ring["Segments"]:
            handle = identity[segment["Source"]["Entity"]["Value"]]
            data = segment["Arc"]
            analytic = (world(data["Center"]), data["Radius"] * 1000, data["FullTurn"],
                        data["Counterclockwise"]) if data else None
            a, b = [world(snapshot["Points"][segment[k]["Value"]]) for k in ("Start", "End")]
            pieces[handle].append((a, b, analytic))
        keys = frozenset(pieces)
        assert keys in rings and keys not in seen and (keys == outer) == (index == 0)
        seen.add(keys)
        bound = max(bound, *(geometric_error(curves[h], parts) for h, parts in pieces.items()))
    bound += close_bound

    summary = snapshot["Summary"]
    approximate = bool(summary["ApproximationSegmentCount"])
    limit = .01 if approximate else JOIN
    assert summary["TotalBoundMeters"] <= summary["ContourToleranceMeters"] == tolerance / 1000
    relative = .001 if approximate else 1e-8
    assert bound <= (tolerance if approximate else limit), bound
    area, mx, my, iy, iz, iyz = [fsum(v if k == outer else -v for k, v in zip(rings, col))
                                 for col in zip(*(moments for moments, _ in rings.values()))]
    x, y = mx / area, my / area
    iy, iz, iyz = iy - area*y*y, iz - area*x*x, iyz - area*x*y
    gap = hypot(iy - iz, 2 * iyz)
    i1, i2 = (iy + iz + gap) / 2, (iy + iz - gap) / 2
    reference = dict(Area=area, Iy=iy, Iz=iz, Iyz=iyz, I1=i1, I2=i2)
    delta = {}
    for key, expected in reference.items():
        measured = props[key]["SquareMillimeters" if key == "Area" else "MillimetersToTheFourth"]
        floor = 1e-9 if key == "Area" else (i1 * relative if approximate and key == "Iyz" else 1e-8)
        assert isclose(measured, expected, rel_tol=relative, abs_tol=floor), (key, measured, expected)
        delta[key] = measured - expected
    assert abs(complex(*(props["Centroid"][k]["Millimeters"] for k in ("Y", "Z"))) - complex(x, y)) <= limit
    reference_angle = atan2(-2 * iyz, iy - iz) / 2
    angle = props["PrincipalAxisAngleRadians"]
    perturbation = hypot(delta["Iy"] - delta["Iz"], 2 * delta["Iyz"])
    # Include the exact-comparison numerical floor in the angle conditioning check.
    score_angle = gap > max(perturbation, 1e-8) / sin(radians(.02))
    if score_angle:
        assert abs(remainder(angle - reference_angle, pi)) <= radians(.01)
        if cos(angle - reference_angle) < 0:
            reference_angle += pi
    else:
        reference_angle = angle
    moduli = {}
    for axis, (moment, direction) in enumerate(((i1, 1j), (i2, 1)), 1):
        normal = direction * cmath.exp(1j * reference_angle)
        if not score_angle:
            moment = iy * normal.imag**2 + iz * normal.real**2 + 2 * iyz * normal.real * normal.imag
        for side, n in (("Positive", normal), ("Negative", -normal)):
            distance = max(curves[h].support(n) for h in outer) - ((origin + complex(x, y)) / n).real
            key = f"W{axis}{side}"
            expected = moment / distance
            measured = props[key]["CubicMillimeters"]
            assert isclose(measured, expected, rel_tol=.002 if approximate else relative, abs_tol=1e-8)
            moduli[key] = [expected, measured - expected]
    print(json.dumps(dict(file=name, holes=expected_holes, source_join=close_bound, continuous_error=bound,
                          reference=reference, delta=delta, centroid=[origin.real + x, origin.imag + y],
                          centroid_error=[props["Centroid"]["Y"]["Millimeters"] - x,
                                          props["Centroid"]["Z"]["Millimeters"] - y],
                          eigenvalue_gap=gap, scored_direction=score_angle, moduli=moduli)))


def main():
    originals, decoded, captures = map(Path, sys.argv[1:4])
    tolerance = float(sys.argv[4]) if len(sys.argv) == 5 else .01
    hashes = {name: digest for digest, name in
              (line.split(maxsplit=1) for line in Path(__file__).with_name("ORIGINAL-SHA256SUMS").read_text().splitlines())}
    for name, inserts, holes, label in (
        ("C-Profil-Inventor.dwg", (), 0, "right-hand C section: tolerance connections"),
        ("Profil.dxf", (0x89, 0x7E), 13, "front material contours: tolerance connections"),
        ("Profil.dwg", (0x89, 0x7E), 13, "front material contours: tolerance connections"),
        ("Profil ohne Rahmen.dxf", (0x79, 0x76), 13, "front material contours: tolerance connections"),
        ("Profil_ohne Rahmen.dwg", (0x79, 0x76), 13, "front material contours: tolerance connections"),
        ("1108061.dxf", (), 5, "explicitly selected contour: tolerance connections"),
    ):
        original = originals / name
        report = json.loads((captures / (name + ".json")).read_bytes())
        assert sha256(original.read_bytes()).hexdigest() == hashes[name] == report["Sha256"].lower()
        curves = (from_dwg(decoded / (name + ".json"), inserts) if original.suffix == ".dwg"
                  else from_dxf(original, inserts))
        compare(name, report, curves, label, holes, tolerance)


if __name__ == "__main__":
    main()
