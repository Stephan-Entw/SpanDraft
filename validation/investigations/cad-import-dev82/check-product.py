"""Verify unmodified product captures against independent ASCII DXF references."""

from fractions import Fraction
from hashlib import sha256
from math import atan2, comb, cos, hypot, isclose, pi, radians, remainder, sin
from pathlib import Path
import json
import sys

from importlib import import_module

_reference = import_module("check-architecture")


def stored_entities(path):
    return {
        int(dict(fields)[5], 16): (kind, fields)
        for section, kind, fields in _reference.dxf_records(path)
        if section == b"ENTITIES" and 5 in dict(fields)
    }


def point(fields, code=10):
    return tuple(Fraction(fields.get(code + axis, b"0").decode()) for axis in (0, 10))


def multiply(a, b):
    result = [Fraction(0)] * (len(a) + len(b) - 1)
    for i, x in enumerate(a):
        for j, y in enumerate(b):
            result[i + j] += x * y
    return result


def spline_moments(record, origin):
    """Exact piecewise polynomial Green integrals of the saved, unit-weight spline."""
    data = dict(record)
    degree = int(data[71])
    assert degree <= 3 and not int(data[70]) & 4
    assert all(Fraction(v.decode()) == 1 for c, v in record if c == 41)
    knots = [Fraction(v.decode()) for c, v in record if c == 40]
    points = list(zip(*(tuple(Fraction(v.decode()) - shift for c, v in record if c == code)
                        for code, shift in zip((10, 20), origin)), strict=True))
    assert points[0] == points[-1] and len(knots) == len(points) + degree + 1
    totals = [Fraction(0)] * 6
    for span in range(degree, len(points)):
        left, right = knots[span:span + 2]
        if left == right:
            continue
        x, y = polynomial(points, knots, span, degree, left, right - left)
        y_derivative = [i * c for i, c in enumerate(y) if i]
        x2, y2 = multiply(x, x), multiply(y, y)
        terms = (x, x2, multiply(x, y), multiply(x, y2), multiply(x2, x), multiply(x2, y))
        for i, term in enumerate(terms):
            totals[i] += sum(c / j for j, c in enumerate(multiply(term, y_derivative), 1))
    orientation = 1 if totals[0] > 0 else -1
    return tuple(float(value * orientation / divisor)
                 for value, divisor in zip(totals, (1, 2, 1, 1, 3, 2)))


def polynomial(points, knots, span, degree, left, width):
    work = [[[axis] for axis in point] for point in points[span - degree:span + 1]]
    for order in range(1, degree + 1):
        for k in range(degree, order - 1, -1):
            index = span - degree + k
            length = knots[index + degree - order + 1] - knots[index]
            t, u = (left - knots[index]) / length, width / length
            work[k] = [list(map(sum, zip(multiply(a, [1 - t, -u]), multiply(b, [t, u]), strict=True)))
                       for a, b in zip(work[k - 1], work[k], strict=True)]
    return work[-1]


def ellipse(record, origin):
    fields = dict(record)
    center = tuple(float(v - o) for v, o in zip(point(fields), origin, strict=True))
    u = tuple(map(float, point(fields, 11)))
    ratio = float(fields[40])
    v = (-u[1] * ratio, u[0] * ratio)
    assert abs(float(fields.get(41, 0))) < 1e-14 and abs(float(fields[42]) - 2 * pi) < 1e-14
    area = pi * (u[0] * v[1] - u[1] * v[0])
    return (at_center(area, center, area * (u[1] ** 2 + v[1] ** 2) / 4,
                     area * (u[0] ** 2 + v[0] ** 2) / 4, area * (u[0] * u[1] + v[0] * v[1]) / 4),
            lambda nx, ny: hypot(nx * u[0] + ny * u[1], nx * v[0] + ny * v[1]))


def at_center(a, center, iy, iz, iyz=0):
    x, y = center
    return a, a * x, a * y, iy + a * y * y, iz + a * x * x, iyz + a * x * y


def subtraction(outer, hole):
    return tuple(a - b for a, b in zip(outer, hole, strict=True))


def rectangular(records, handles, origin, scale):
    bounds = [point(dict(records[handle][1]), code) for handle in handles for code in (10, 11)]
    left, right = min(p[0] for p in bounds), max(p[0] for p in bounds)
    down, up = min(p[1] for p in bounds), max(p[1] for p in bounds)
    w, h = float((right - left) * scale), float((up - down) * scale)
    center = (float(((left + right) / 2 - origin[0]) * scale), float(((down + up) / 2 - origin[1]) * scale))
    return at_center(w * h, center, w * h ** 3 / 12, h * w ** 3 / 12), center, w, h


def check_section(report, trial, handles, origin, scale, raw, support, support_center, approximate,
                  hole_count=1, repaired=False):
    assert trial["Status"] == "Verified" and trial["Repeated"] and "Error" not in trial["Core"], trial["Findings"]
    snapshot = trial["Snapshot"]
    assert len(snapshot["Holes"]) == hole_count
    chosen = [s for ring in [snapshot["Outer"], *snapshot["Holes"]] for s in ring["Segments"]]
    identity = {e["Id"]["Value"]: e["Origin"]["Handle"]["Value"] for e in report["Document"]["Entities"]}
    assert {identity[s["Source"]["Entity"]["Value"]] for s in chosen} == set(handles)
    summary = snapshot["Summary"]
    assert trial["Scale"]["MetersPerDrawingUnit"] == float(scale) / 1000
    assert summary["TotalBoundMeters"] <= summary["ContourToleranceMeters"]
    assert (summary["RepairBoundMeters"] > 0) == repaired
    assert bool(summary["ApproximationSegmentCount"]) == approximate
    frame = trial["Candidate"]["Plane"]["Frame"]
    assert _reference.xyz(frame["XAxis"]) == (1, 0, 0) and _reference.xyz(frame["YAxis"]) == (0, 1, 0)
    a, sx, sy, iy, iz, iyz = raw
    x, y = sx / a, sy / a
    iy, iz, iyz = iy - a * y * y, iz - a * x * x, iyz - a * x * y
    d = hypot((iy - iz) / 2, iyz)
    principal = (iy + iz) / 2 + d, (iy + iz) / 2 - d
    angle = atan2(-2 * iyz, iy - iz) / 2
    props = trial["Core"]["GeometryProperties"]
    relative = .001 if approximate else 1e-8
    centroid_limit = .01 if approximate else 1e-6
    assert isclose(props["Area"]["SquareMillimeters"], a, rel_tol=relative, abs_tol=1e-9), (
        "area", props["Area"]["SquareMillimeters"], a)
    for i, (axis, coordinate) in enumerate(zip(("Y", "Z"), (x, y), strict=True)):
        actual = props["Centroid"][axis]["Millimeters"] + (_reference.xyz(frame["Origin"])[i] - float(origin[i])) * float(scale)
        assert abs(actual - coordinate) <= centroid_limit
    errors = [abs(props["Area"]["SquareMillimeters"] / a - 1)]
    for key, value in zip(("Iy", "Iz", "Iyz", "I1", "I2"), (iy, iz, iyz, *principal), strict=True):
        observed = props[key]["MillimetersToTheFourth"]
        allowed = max(1e-8, max(principal) * relative) if key == "Iyz" and approximate else 1e-8
        assert isclose(observed, value, rel_tol=relative, abs_tol=allowed), (key, observed, value)
        errors.append(abs(observed - value) / max(principal))
    assert abs(remainder(props["PrincipalAxisAngleRadians"] - angle, pi)) <= radians(.01)
    # Extremal support is carried entirely by the independently enclosed outer boundary.
    # Use the measured axis sign to align the positive/negative convention modulo pi.
    if cos(props["PrincipalAxisAngleRadians"] - angle) < 0:
        angle += pi
    normals = ((-sin(angle), cos(angle)), (cos(angle), sin(angle)))
    for i, (moment, (nx, ny)) in enumerate(zip(principal, normals, strict=True), 1):
        eccentricity = nx * (x - support_center[0]) + ny * (y - support_center[1])
        for side, distance in (("Positive", support(nx, ny) - eccentricity),
                               ("Negative", support(-nx, -ny) + eccentricity)):
            actual = props[f"W{i}{side}"]["CubicMillimeters"]
            expected = moment / distance
            assert isclose(actual, expected, rel_tol=.002 if approximate else 1e-8, abs_tol=1e-8), (
                i, side, actual, expected)
    return errors


def green_line(a, b):
    x, y = ([p, q - p] for p, q in zip(a, b, strict=True))
    x2, y2 = multiply(x, x), multiply(y, y)
    terms = (x, x2, multiply(x, y), multiply(x, y2), multiply(x2, x), multiply(x2, y))
    return [y[1] * sum(c / i for i, c in enumerate(term, 1)) / divisor
            for term, divisor in zip(terms, (1, 2, 1, 1, 3, 2), strict=True)]


def quarter_integral(p, q):
    if p >= 2:
        return (p - 1) / (p + q) * quarter_integral(p - 2, q)
    if q >= 2:
        return (q - 1) / (p + q) * quarter_integral(p, q - 2)
    return ((pi / 2, 1), (1, .5))[p][q]


def green_quarter(center, radius, quadrant):
    x, y = map(float, center)
    r = float(radius)
    s, t = ((1, 1), (-1, 1), (-1, -1), (1, -1))[quadrant]
    return [sum(comb(m, i) * comb(n, j) * x ** (m - i) * y ** (n - j) *
                r ** (i + j + 1) * s ** (i + 1) * t ** j * quarter_integral(i + 1, j)
                for i in range(m + 1) for j in range(n + 1)) / divisor
            for m, n, divisor in ((1, 0, 1), (2, 0, 2), (1, 1, 1), (1, 2, 1), (3, 0, 3), (2, 1, 2))]


def check_repaired_c(records, report, trial):
    expected_order = (0x16F, 0x17A, 0x17B, 0x175, 0x17F, 0x178, 0x182, 0x177, 0x181, 0x176,
                      0x180, 0x17C, 0x17D, 0x17E, 0x171, 0x174, 0x172, 0x179, 0x170, 0x173)
    reversed_arcs = {0x17F, 0x182, 0x181, 0x180}
    cardinal = ((1, 0), (0, 1), (-1, 0), (0, -1))
    ref_origin = point(dict(records[expected_order[0]][1]))
    pi_low = Fraction("3.14159265358979323846264338327950288")
    pi_high = pi_low + Fraction(1, 10**35)
    arcs, lines, ends = {}, {}, {}
    independent_change = Fraction(0)
    for handle in expected_order:
        kind, record = records[handle]
        fields = dict(record)
        if kind == b"LINE":
            lines[handle] = [tuple(p - c for p, c in zip(point(fields, code), ref_origin, strict=True))
                             for code in (10, 11)]
            continue
        assert kind == b"ARC"
        assert tuple(Fraction(fields.get(c, default).decode()) for c, default in ((210, b"0"), (220, b"0"), (230, b"1"))) == (0, 0, 1)
        center = tuple(p - c for p, c in zip(point(fields), ref_origin, strict=True))
        radius = Fraction(fields[40].decode())
        first, last = (Fraction(fields[c].decode()) for c in (50, 51))
        q, end = round(first / 90), round(last / 90)
        assert (end - q) % 4 == 1
        for stored, proposed in ((first, 90 * q), (last, 90 * end)):
            # Rational pi enclosure, with exact ASCII degree tokens.
            delta = abs(stored - proposed) * pi_high / 180
            assert pi_high > pi_low
            independent_change = max(independent_change, radius * delta)
        arcs[handle] = center, radius, q % 4
        arc_ends = tuple(tuple(a + radius * u for a, u in zip(center, cardinal[(q + i) % 4], strict=True)) for i in (0, 1))
        ends[handle] = arc_ends[::-1] if handle in reversed_arcs else arc_ends

    for i, handle in enumerate(expected_order):
        if handle not in arcs:
            continue
        before, after = expected_order[i - 1], expected_order[(i + 1) % len(expected_order)]
        for line, index, endpoint in ((before, 1, ends[handle][0]), (after, 0, ends[handle][1])):
            independent_change = max(independent_change,
                                     sum(abs(a - b) for a, b in zip(lines[line][index], endpoint, strict=True)))
            lines[line][index] = endpoint
    assert independent_change <= Fraction("0.0001")
    ends.update(lines)
    assert all(ends[a][1] == ends[b][0] for a, b in zip(expected_order, expected_order[1:] + expected_order[:1], strict=True))
    terms = []
    for handle in expected_order:
        term = green_quarter(*arcs[handle]) if handle in arcs else green_line(*lines[handle])
        terms.append([-value for value in term] if handle in reversed_arcs else term)
    total = [sum(column) for column in zip(*terms, strict=True)]
    raw = tuple(total if total[0] > 0 else [-v for v in total])

    def support(x, y):
        result = max(x * a + y * b for segment in ends.values() for a, b in segment)
        for center, radius, q in arcs.values():
            sx, sy = [a + b for a, b in zip(cardinal[q], cardinal[(q + 1) % 4], strict=True)]
            if sx * x >= 0 and sy * y >= 0:
                result = max(result, x * center[0] + y * center[1] + radius * hypot(x, y))
        return result

    errors = check_section(report, trial, expected_order, ref_origin, Fraction(1), raw, support, (0, 0), False, 0, True)
    summary = trial["Snapshot"]["Summary"]
    assert summary["QuarterArcRepairCount"] == 8 and summary["RepairBoundMeters"] <= 1e-7
    identity = {e["Id"]["Value"]: e["Origin"]["Handle"]["Value"] for e in report["Document"]["Entities"]}
    frame_origin = tuple(Fraction(v) for v in _reference.xyz(trial["Candidate"]["Plane"]["Frame"]["Origin"])[:2])
    snapshot = trial["Snapshot"]
    for segment in snapshot["Outer"]["Segments"]:
        handle = identity[segment["Source"]["Entity"]["Value"]]
        def world(point):
            return tuple(point[k] * 1000 + float(o - c) for k, o, c in zip(("X", "Y"), frame_origin, ref_origin, strict=True))
        actual = [world(snapshot["Points"][segment[key]["Value"]]) for key in ("Start", "End")]
        expected = ends[handle]
        endpoint_error = min(max(abs(a - b) for stored, output in zip(expected, order, strict=True)
                                 for a, b in zip(stored, output, strict=True)) for order in (actual, actual[::-1]))
        assert endpoint_error <= 1e-6, (hex(handle), endpoint_error)
        if handle in arcs:
            center, radius, _ = arcs[handle]
            arc = segment["Arc"]
            assert not arc["FullTurn"]
            assert abs(arc["Radius"] * 1000 - radius) <= 1e-6
            assert all(abs(a - b) <= 1e-6 for a, b in zip(center, world(arc["Center"]), strict=True))
            u, v = [[a - b for a, b in zip(p, world(arc["Center"]), strict=True)] for p in actual]
            assert (u[0] * v[1] - u[1] * v[0] > 0) == arc["Counterclockwise"]
        else:
            assert segment["Arc"] is None
    print(f"B repaired ASCII DXF: area {raw[0]:.10g} mm^2, area rel. error {errors[0]:.4g}, "
          f"tensor normalized error {max(errors[1:]):.4g}, "
          f"source edit <= {float(independent_change):.4g} mm; {trial['TotalMilliseconds']:.1f} ms through Core")


def check_inventor(originals, runs):
    for pair in ("A", "B", "C1", "C2", "D2"):
        source = next(originals.glob(f"{pair} *.dxf"))
        records = stored_entities(source)
        previous = first = None
        for run in runs if pair.startswith("C") else runs[:1]:
            report = json.loads((run / (source.name + ".json")).read_bytes())
            assert report["Sha256"] == sha256(source.read_bytes()).hexdigest()

            def trial(label):
                return next(t for t in report["Attempts"] if t["Label"] == label + ": selected entities")

            if pair == "A":
                lines = _reference.dxf_evidence(source)
                for rotated in (False, True):
                    _reference.check_a(trial("rotated rectangle" if rotated else "axis-aligned rectangle"),
                                       report["Document"], lines, rotated)
                print("A ASCII DXF: both rectangles verified against source endpoints and closed-form mechanics")
                continue
            if pair == "B":
                repaired = next(t for t in report["Attempts"] if t["Label"] == "C section: confirmed quarter repairs")
                check_repaired_c(records, report, repaired)
            scale = Fraction(1, 2) if pair == "D2" else Fraction(1)
            if pair.startswith("C"):
                origin = point(dict(records[0x170][1]))
                outer, support = ellipse(records[0x170][1], origin)
                hole = spline_moments(records[0x16F][1], origin) if pair == "C1" else ellipse(records[0x16F][1], origin)[0]
                center, handles = (0, 0), (0x16F, 0x170)
                selected = trial("elliptical section")
            else:
                outer_handles = range(0x184, 0x188) if pair == "B" else range(0x1BA, 0x1BE)
                origin = point(dict(records[outer_handles[0]][1]))
                outer, center, w, h = rectangular(records, outer_handles, origin, scale)
                support = lambda nx, ny: (abs(nx) * w + abs(ny) * h) / 2
                if pair == "B":
                    f = dict(records[0x183][1])
                    r = float(f[40])
                    hole_center = tuple(float(v - o) for v, o in zip(point(f), origin, strict=True))
                    hole = at_center(pi * r * r, hole_center, pi * r ** 4 / 4, pi * r ** 4 / 4)
                    handles = range(0x183, 0x188)
                    selected = trial("eccentric-hole plate")
                else:
                    hole = rectangular(records, range(0x1B6, 0x1BA), origin, scale)[0]
                    handles = range(0x1B6, 0x1BE)
                    selected = trial("section view exploratory")
            raw = subtraction(outer, hole)
            errors = check_section(report, selected, handles, origin, scale, raw, support, center, pair.startswith("C"))
            if previous is not None:
                # Dyadic subdivision may legitimately use the same certified chords at successive requests.
                assert errors[0] <= previous[0] and max(errors[1:]) <= max(previous[1:]), (pair, errors, previous)
            else:
                first = errors
            previous = errors
            summary = selected["Snapshot"]["Summary"]
            print(f"{pair} ASCII DXF at {summary['ContourToleranceMeters'] * 1000:g} mm: "
                  f"area {raw[0]:.10g} mm^2, area rel. error {errors[0]:.4g}, tensor normalized error {max(errors[1:]):.4g}, "
                  f"bound {summary['TotalBoundMeters'] * 1000:.5g} mm; "
                  f"{summary['ApproximationSegmentCount']} chords, {selected['TotalMilliseconds']:.1f} ms through Core")
        if pair.startswith("C") and len(runs) > 1:
            assert previous[0] < first[0] and max(previous[1:]) < max(first[1:])


def check_practice(originals, captures):
    for name, first in (("Zwei Viereckprofil mit Rahmen.dxf", 0xEC),
                        ("Zwei Viereckprofile Zwei Viereckprofile.dxf", 0xEC),
                        ("Zwei Viereckprofile.dxf", 0x72)):
        file = originals / name
        records = stored_entities(file)
        report = json.loads((captures / (name + ".json")).read_bytes())
        assert report["Sha256"] == sha256(file.read_bytes()).hexdigest()
        identity = {e["Id"]["Value"]: e["Origin"]["Handle"]["Value"] for e in report["Document"]["Entities"]}
        for label, offset in (("50 x 60 rectangular profile", 0), ("other rectangular profile", 4)):
            trial = next(t for t in report["Attempts"] if t["Label"] == label)
            assert trial["Status"] == "Verified" and trial["Repeated"]
            snapshot = trial["Snapshot"]
            assert not snapshot["Holes"]
            segments = snapshot["Outer"]["Segments"]
            assert len(segments) == 4 and all(s["Arc"] is None and s["Gap"] is None for s in segments)
            handles = range(first + offset, first + offset + 4)
            assert {identity[s["Source"]["Entity"]["Value"]] for s in segments} == set(handles)
            frame = trial["Candidate"]["Plane"]["Frame"]
            assert _reference.xyz(frame["XAxis"]) == (1, 0, 0) and _reference.xyz(frame["YAxis"]) == (0, 1, 0)
            origin = tuple(Fraction(value) for value in _reference.xyz(frame["Origin"])[:2])
            raw, center, width, height = rectangular(records, handles, origin, Fraction(1))
            for segment in segments:
                stored = dict(records[identity[segment["Source"]["Entity"]["Value"]]][1])
                expected = sorted(tuple(float(x - o) for x, o in zip(point(stored, c), origin, strict=True))
                                  for c in (10, 11))
                converted = sorted(tuple(1000 * p[axis] for axis in ("X", "Y"))
                                   for p in (snapshot["Points"][segment[k]["Value"]] for k in ("Start", "End")))
                assert all(isclose(v, e, abs_tol=1e-6) for p, q in zip(converted, expected, strict=True)
                           for v, e in zip(p, q, strict=True))
            props = trial["Core"]["GeometryProperties"]
            area = raw[0]
            ix, iy = width * height ** 3 / 12, height * width ** 3 / 12
            _reference.close(props["Area"]["SquareMillimeters"], area, 1e-9)
            for axis, value in zip(("Y", "Z"), center, strict=True):
                _reference.close(props["Centroid"][axis]["Millimeters"], value, 1e-6)
            for key, value in zip(("Iy", "Iz", "Iyz", "I1", "I2"), (ix, iy, 0, max(ix, iy), min(ix, iy)), strict=True):
                _reference.close(props[key]["MillimetersToTheFourth"], value, 1e-8)
            angle = 0 if ix > iy else -pi / 2
            assert abs(remainder(props["PrincipalAxisAngleRadians"] - angle, pi)) <= radians(.01)
            assert [axis["AxisDesignation"] for axis in trial["Core"]["Axes"]] == ["Y", "Z"]
            for axis, modulus in zip(trial["Core"]["Axes"], (2 * ix / height, 2 * iy / width), strict=True):
                for side in ("Positive", "Negative"):
                    _reference.close(axis[side + "SectionModulus"]["CubicMillimeters"], modulus, 1e-8)
        print(f"{name}: both stored line rectangles match the independent mechanics")


def check_dwg_controls(decoded, captures):
    for kind in ("reader-clip", "reader-known-clip", "reader-root"):
        native = json.loads((decoded / (kind + "-libredwg.json")).read_bytes())
        report = json.loads((captures / (kind + ".dwg.json")).read_bytes())
        objects = {o["handle"][-1]: o for o in native["OBJECTS"] if "handle" in o}
        insert = next(o for o in objects.values() if o.get("entity") == "INSERT")
        if kind == "reader-root":
            assert "xdicobjhandle" not in insert
            root = next(o for o in objects.values() if "DISPLAY_CONTROL" in o.get("items", {}))
            proxy = objects[root["items"]["DISPLAY_CONTROL"][-1]]
            assert proxy["object"] == "PROXY_OBJECT"
            assert objects[proxy["objids"][0][-1]]["object"] == "STYLE"
            assert any(d["Code"] == "UnverifiedObjectDependency" for d in report["Diagnostics"])
        else:
            extension = objects[insert["xdicobjhandle"][-1]]
            filter_dictionary = objects[extension["items"]["ACAD_FILTER"][-1]]
            target = objects[filter_dictionary["items"]["SPATIAL"][-1]]
            end = target["objids"][0][-1] if kind == "reader-clip" else target["xdata"][0][1]
            assert target["object"] == ("PROXY_OBJECT" if kind == "reader-clip" else "XRECORD")
            assert objects[end]["entity"] == "LINE"
            assert any(d["Code"] == "UnresolvedClip" for d in report["Diagnostics"])
        model = next(t for t in report["Attempts"] if t["Label"].lower() == "*model_space confirmed scale")
        assert model["Status"] == "Blocked" and model["Snapshot"] is None
        print(f"{kind}: independently decoded DWG dependency, refused in the product path")


def check_binary_rectangle(ascii_source, capture):
    lines = _reference.dxf_evidence(ascii_source)
    report = json.loads(capture.read_bytes())
    assert report["Document"]["Encoding"] == "DxfBinary"
    for rotated, view in ((False, "axis-aligned"), (True, "rotated")):
        trial = next(t for t in report["Attempts"] if t["Label"] == f"{view} rectangle: selected entities")
        _reference.check_a(trial, report["Document"], lines, rotated)
    print("A binary DXF: both independently transcoded rectangles match source endpoints and mechanics")


if __name__ == "__main__":
    if sys.argv[1] == "--practice":
        check_practice(*map(Path, sys.argv[2:]))
    elif sys.argv[1] == "--dwg-controls":
        check_dwg_controls(*map(Path, sys.argv[2:]))
    elif sys.argv[1] == "--binary-a":
        check_binary_rectangle(*map(Path, sys.argv[2:]))
    else:
        input_dir, *captures = map(Path, sys.argv[1:])
        check_inventor(input_dir, captures)
