"""Confirm bounded edits on saved candidate chains and recheck their geometry."""
from fractions import Fraction as Q
from pathlib import Path
from runpy import run_path
import json
import sys

proof = run_path(str(Path(__file__).with_name("topology-proof.py")))
controls, ellipse, verify = (proof[k] for k in ("controls", "ellipse", "verify"))
sub, dot = (proof[k] for k in ("sub", "dot"))
pi_lo = Q("3.14159265358979323846264338327950288")
pi_hi = pi_lo + Q(1, 10**35)
# Illustrative physical cap, independent of the approximation request.
cap_mm = Q(1, 10000)
directions = [(1, 0), (0, 1), (-1, 0), (0, -1)]


def xy(p):
    assert p["Z"] == 0
    return Q(p["X"]), Q(p["Y"])


def displacement(a, b):
    return sum(map(abs, sub(a, b)))


def cardinal(arc):
    center, radius = xy(arc["Center"]), Q(arc["Radius"])
    assert arc["Normal"] == {"X": 0, "Y": 0, "Z": 1}
    a, b = [Q(arc[k]["Value"]) for k in ("Start", "End")]

    def index(t):
        i = round(t / (pi_lo / 2))
        assert 0 <= i <= 4
        error = max(abs(t - i * pi_lo / 2), abs(t - i * pi_hi / 2))
        return i % 4, radius * error

    i, ea = index(a)
    j, eb = index(b)
    assert j == (i + 1) % 4 and max(ea, eb) <= cap_mm
    # Continuous positional bound from linear interpolation of the lifted
    # angle changes, with the original support circle unchanged.
    h = list(ellipse(center, (radius, 0), (0, radius)))[i]
    return h, center, radius, max(ea, eb)


def second_intersection(line_end, joint, neighbor, center):
    # Exact remaining root of the circle equation, factoring out the
    # known endpoint root. A root on the same closed quarter can matter
    # even when an approximation passes with a clear polygonal gap.
    d, q, n = sub(line_end, joint), sub(joint, center), sub(neighbor, center)
    assert dot(d, d) != 0
    t = -2 * dot(q, d) / dot(d, d)
    hit = tuple(x + t * y for x, y in zip(q, d))
    return t if 0 < t <= 1 and dot(q, hit) >= 0 and dot(n, hit) >= 0 else None


def check(path, d2):
    data = json.loads(path.read_bytes())
    captures = {e["Id"]["Value"]: data["RawGeometry"][str(e["Id"]["Value"])] for e in data["Document"]["Entities"]}
    label = ("DIAGNOSTIC symbol isolation: section view exploratory: explicit close-pair joins" if d2
             else "DIAGNOSTIC notice isolation: C section: explicit close-pair joins")
    trial, = (a for a in data["Attempts"] if a["Label"] == label)
    rings, changes, extra = [], [], []
    scale = Q(1, 2) if d2 else Q(1)
    for chain in trial["Candidate"]["Chains"]:
        steps = chain["Steps"]
        geometries = []
        supports = []
        for step in steps:
            assert step["Gap"] is None
            raw = captures[step["Curve"]["Entity"]["Value"]]
            if "Radius" in raw:
                h, center, radius, change = cardinal(raw)
                changes.append(change)
                supports.append((center, radius))
                points = tuple((x / w, y / w) for x, y, w in (h[0], h[-1]))
            else:
                assert raw["Thickness"] == 0
                points = xy(raw["Start"]), xy(raw["End"])
                h = None
                supports.append(None)
            if step["Reversed"]:
                points = points[::-1]
                if h is not None:
                    h = h[::-1]
            geometries.append((points, h))

        anchors = []
        for i, (points, h) in enumerate(geometries):
            previous, prev_arc = geometries[i - 1]
            a, b = previous[-1], points[0]
            # Use a circle endpoint where present; otherwise retain the
            # following straight endpoint. This choice is explicit input.
            if prev_arc and h:
                assert a == b
            anchors.append(a if prev_arc else b)

        ring = []
        for i, (points, h) in enumerate(geometries):
            a, b = anchors[i], anchors[(i + 1) % len(anchors)]
            assert a != b
            if h is None:
                changes.append(max(displacement(a, points[0]), displacement(b, points[-1])))
                ring.append(controls((a, b)))
                for j, joint, other, at_start in ((i - 1, a, b, False),
                                                    ((i + 1) % len(anchors), b, a, True)):
                    if supports[j]:
                        center, _ = supports[j]
                        neighbor = geometries[j][0][int(at_start)]
                        root = second_intersection(other, joint, neighbor, center)
                        if root is not None:
                            extra.append(root)
            else:
                assert (a, b) == points
                ring.append(h)
        rings.append(ring)
    assert max(changes) * scale <= cap_mm
    ident = ("D2" if d2 else "B") + " " + path.suffixes[-2]
    print(f"{ident} proposed edit upper bound {float(max(changes) * scale):.3g} mm, "
          f"exact additional adjacent roots={len(extra)} "
          f"parameters={','.join(f'{float(r):.3g}' for r in extra)}")
    if extra:
        # A constructive negative is stronger than exhausting subdivision.
        return False
    if d2:
        # Source traversal starts on the inner ring in these exports.
        rings.reverse()
        def signed_area(ring):
            return sum(a[0] * b[1] - a[1] * b[0] for a, b in ((edge[0], edge[-1]) for edge in ring)) / 2
        area = (abs(signed_area(rings[0])) - abs(signed_area(rings[1]))) * scale**2
        assert abs(area - Q("1075.2")) < Q(1, 10**8)
    verify(ident + " repaired", rings, [(), (0,)] if d2 else [()])
    return True


def controls_for_repair():
    # A true 0.00005 mm endpoint move can be confirmed under the cap, even
    # though its coordinates have no common source identity. The same
    # rule refuses a 0.0005 mm move, both below the 0.01 mm chord request.
    for gap, expected in ((Q(1, 20000), True), (Q(1, 2000), False)):
        original, chosen = (0, gap), (0, 0)
        assert displacement(original, chosen) == gap
        assert (displacement(original, chosen) <= cap_mm) == expected
        if expected:
            starts = [chosen, (3, 0), (3, 2), (0, 2)]
            ends = [(3, 0), (3, 2), (0, 2), original]
            ends[-1] = chosen
            verify("confirmed real gap within repair cap",
                   [[controls((a, b)) for a, b in zip(starts, ends)]], [()])
    center, joint, neighbor = (0, 0), (1, 0), (0, 1)
    assert second_intersection((1, 1), joint, neighbor, center) is None
    assert 0 < second_intersection((1 - Q(1, 100000), 1), joint, neighbor, center) < 1
    # One ULP of the stored centre is not an edit to a valid exact arc.
    # Keep the canonical point correlated with the centre and radius.
    c, r = Q(2**30), Q("0.001")
    p = c + r
    assert p - c == r and Q(float(p)) - c != r
    assert abs(Q(float(p)) - p) < cap_mm


def historical_numbers(directory):
    records = run_path(str(Path(__file__).with_name("check-architecture.py")))["dxf_records"]
    arc, = (dict(fields) for _, kind, fields in records(directory / "1108061.dxf")
            if kind == b"ARC" and (5, b"163") in fields)
    assert tuple(Q(arc[k].decode()) for k in (50, 51)) == (90, 180)
    cx, cy, r = (Q(arc[k].decode()) for k in (10, 20, 40))
    for x, y in ((cx, cy + r), (cx - r, cy)):
        assert (x - cx)**2 + (y - cy)**2 == r**2
    c, radius = Q(float(cy)), Q(float(r))
    residual = abs(Q(float(c + radius)) - c - radius)
    assert 0 < residual < cap_mm
    print(f"historical ARC 163: exact cardinal incidence; independently rounded Y radial residual={float(residual):.3g} mm")

    elevations = [Q(dict(fields)[30].decode()) for _, kind, fields in records(directory / "8080.dxf")
                  if kind == b"POLYLINE"]
    assert len(set(elevations)) == 10
    plane_edit = (max(elevations) - min(elevations)) / 2
    # Even well under the cap at assumed mm, this is a move of entire rings,
    # outside the admitted endpoint-only repair and without confirmed units.
    assert 0 < plane_edit < cap_mm
    print(f"historical 8080: least max translation to a horizontal plane={float(plane_edit):.3g} drawing units")

    # Earlier independently authored radius-10 control. A shortcut that
    # equates the 45 and 45.004 degree endpoints would discard a real gap.
    angle_lo = Q("0.004") * pi_lo / 180
    angle_hi = Q("0.004") * pi_hi / 180
    gap_lo = 10 * angle_lo * (1 - angle_hi**2 / 24)
    gap_hi = 10 * angle_hi
    assert cap_mm < gap_lo <= gap_hi < Q("0.01")
    print(f"historical rounded-angle control: endpoint gap exceeds {float(gap_lo):.6g} mm")


if __name__ == "__main__":
    controls_for_repair()
    captures = Path(sys.argv[1])
    results = [check(path, d2) for d2, pattern in ((False, "B *.json"), (True, "D2 *.json"))
               for path in sorted(captures.glob(pattern))]
    assert results == [True, True, True, True]
    historical_numbers(Path(sys.argv[2]))
