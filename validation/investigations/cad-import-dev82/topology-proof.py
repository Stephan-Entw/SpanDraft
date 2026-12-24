"""Exact reference prototype for a topology-preserving chord conversion in drawing mm."""
from dataclasses import dataclass
from fractions import Fraction as Q
from itertools import pairwise
from pathlib import Path
from time import perf_counter
import json
import sys


def sub(a, b):
    return tuple(x - y for x, y in zip(a, b))


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def blend(a, b, t):
    return tuple(x + t * (y - x) for x, y in zip(a, b))


def controls(points):
    return tuple((Q(x), Q(y), Q(1)) for x, y in points)


def split(c):
    left, right = [c[0]], [c[-1]]
    while len(c) > 1:
        c = tuple(blend(a, b, Q(1, 2)) for a, b in pairwise(c))
        left.append(c[0])
        right.append(c[-1])
    return tuple(left), tuple(reversed(right))


@dataclass(frozen=True)
class Piece:
    h: tuple
    depth: int = 0

    def __post_init__(self):
        assert all(w > 0 for _, _, w in self.h)
        p = tuple((x / w, y / w) for x, y, w in self.h)
        x, y = zip(*p)
        object.__setattr__(self, "p", p)
        object.__setattr__(self, "box", (min(x), max(x), min(y), max(y)))

    def split(self):
        return tuple(Piece(h, self.depth + 1) for h in split(self.h))

    def monotone(self):
        edge = sub(self.p[-1], self.p[0])
        if not any(edge):
            return False
        projection = [dot(edge, p) for p in self.p]
        # Positive-weight rational Bernstein functions preserve strict order
        # for a nonconstant nondecreasing list of control projections.
        return all(a <= b for a, b in pairwise(projection))

    def within(self, tol):
        a = self.p[0]
        direction = sub(self.p[-1], a)
        squared = dot(direction, direction)
        if squared == 0:
            return False
        for p in self.p[1:-1]:
            delta = sub(p, a)
            t = max(Q(0), min(Q(1), dot(delta, direction) / squared))
            error = tuple(d - t * u for d, u in zip(delta, direction))
            if dot(error, error) > tol * tol:
                return False
        return True


def join(a, b):
    assert a.p[-1] == b.p[0]
    o = a.p[-1]
    left = [sub(p, o) for p in a.p[:-1]]
    right = [sub(p, o) for p in b.p[1:]]
    # Use several candidate separating lines. A positive result is a
    # certificate; exhaustion says nothing about other possible separators.
    average = sub(right[0], left[-1])
    x, y = tuple(a + b for a, b in zip(left[-1], right[0]))
    for axis in (average, (-y, x), right[0], tuple(-x for x in left[-1]), (1, 0), (0, 1)):
        l, r = [dot(axis, p) for p in left], [dot(axis, p) for p in right]
        if max(l) < 0 < min(r) or max(r) < 0 < min(l):
            return True
    return False


def separated(a, b):
    for curve in (a, b):
        x, y = sub(curve.p[-1], curve.p[0])
        for axis in ((-y, x), (x, y)):
            p, q = [dot(axis, point) for point in a.p], [dot(axis, point) for point in b.p]
            if max(p) < min(q) or max(q) < min(p):
                return True
    return False


def pass_once(rings, tolerance):
    pending = set()
    flat = []
    for rid, ring in enumerate(rings):
        for i, p in enumerate(ring):
            k = (rid, i)
            if not (p.monotone() and p.within(tolerance)):
                pending.add(k)
            j = (i + 1) % len(ring)
            if not join(p, ring[j]):
                pending.update((k, (rid, j)))
            flat.append((p.box, k))

    active = []
    comparisons = 0
    for box, k in sorted(flat):
        active = [(prior, index) for prior, index in active if prior[1] >= box[0]]
        for prior, index in active:
            if k[0] == index[0] and (k[1] - index[1]) % len(rings[k[0]]) in (1, len(rings[k[0]]) - 1):
                continue
            comparisons += 1
            if not (prior[3] < box[2] or box[3] < prior[2]) and not separated(
                    rings[k[0]][k[1]], rings[index[0]][index[1]]):
                pending.update((k, index))
        active.append((box, k))
    return pending, comparisons


def contains(ring, witness):
    x, y = witness
    crossings = 0
    for p in ring:
        (ax, ay), (bx, by) = p.p[0], p.p[-1]
        if (ay > y) != (by > y) and ax + (bx - ax) * (y - ay) / (by - ay) > x:
            crossings += 1
    return crossings % 2 == 1


def verify(name, source, expected, clearance=Q(1, 100), depth_limit=11):
    start = perf_counter()
    rings = [[Piece(h) for h in ring] for ring in source]
    assert all(ring[i - 1].p[-1] == p.p[0] for ring in rings for i, p in enumerate(ring))
    comparisons = 0
    rounds = 0
    while True:
        pending, count = pass_once(rings, clearance)
        comparisons += count
        rounds += 1
        if not pending or any(rings[r][i].depth >= depth_limit for r, i in pending):
            break
        if sum(map(len, rings)) + len(pending) > 4096:
            break
        rings = [[child for i, p in enumerate(ring) for child in (p.split() if (r, i) in pending else (p,))]
                 for r, ring in enumerate(rings)]
    hierarchy = None if pending else [
        tuple(j for j, other in enumerate(rings) if i != j and contains(other, ring[0].p[0]))
        for i, ring in enumerate(rings)
    ]
    assert hierarchy == expected, (name, hierarchy)
    print(f"{name}: {'unproved' if pending else 'proved'} {hierarchy}; "
          f"pieces={list(map(len, rings))} rounds={rounds} pairs={comparisons} "
          f"unresolved={len(pending)} time={perf_counter() - start:.3f}s")


def lines(points):
    return [controls((a, b)) for a, b in pairwise([*points, points[0]])]


def ellipse(center, u, v):
    for a, b in ((u, v), (v, tuple(-x for x in u)), (tuple(-x for x in u), tuple(-x for x in v)),
                 (tuple(-x for x in v), u)):
        # Exact rational quarter with tan(angle/2)=t, 0 <= t <= 1.
        yield tuple((a[0] * x + b[0] * y + center[0] * w, a[1] * x + b[1] * y + center[1] * w, Q(w))
                    for x, y, w in [(1, 0, 1), (1, 1, 1), (0, 2, 2)])


def spline(raw):
    degree = raw["Degree"]
    points = controls((p["X"], p["Y"]) for p in raw["ControlPoints"])
    knots = list(map(Q, raw["Knots"]))
    for span in range(degree, len(points)):
        a, b = knots[span:span + 2]
        if a == b:
            continue
        local = []
        for j in range(degree + 1):
            work = list(points[span - degree:span + 1])
            for level in range(1, degree + 1):
                t = a if level <= degree - j else b
                for i in range(degree, level - 1, -1):
                    low, high = knots[span - degree + i], knots[span + i + 1 - level]
                    work[i] = blend(work[i - 1], work[i], (t - low) / (high - low))
            local.append(work[degree])
        yield tuple(local)


def inventor(captures, kernel):
    for pair in ("C1", "C2"):
        paths = sorted(captures.glob(pair + " *.json"))
        assert [p.suffixes[-2] for p in paths] == [".dwg", ".dxf"]
        for path in paths:
            report = json.loads(path.read_bytes())
            kernel_curves = {c["Handle"]: c for c in json.loads((kernel / path.name).read_bytes())}
            source = []
            enclosed = 0

            def enclosure(expected, bounds):
                nonlocal enclosed
                assert len(bounds) == 3
                for value, interval in zip((*expected, Q(0)), bounds, strict=True):
                    assert abs(value - Q(interval["Value"])) <= Q(interval["Error"])
                    enclosed += 1

            for handle in (0x170, 0x16F):
                e, = (e for e in report["Document"]["Entities"] if e["Origin"]["Handle"]["Value"] == handle)
                raw = report["RawGeometry"][str(e["Id"]["Value"])]
                observed = kernel_curves[handle]
                if e["Origin"]["SourceType"] == "ELLIPSE":
                    assert raw["Normal"] == {"X": 0, "Y": 0, "Z": 1}
                    assert raw["StartParameter"] == 0 and abs(raw["EndParameter"] - 6.283185307179586) < 1e-14
                    axis = tuple(Q(raw["MajorAxis"][k]) for k in ("X", "Y"))
                    center = tuple(Q(raw["Center"][k]) for k in ("X", "Y"))
                    ratio = Q(raw["Ratio"])
                    minor = (-axis[1] * ratio, axis[0] * ratio)
                    assert observed["IsClosed"]
                    for expected, key in ((center, "Center"), (axis, "U"), (minor, "V")):
                        enclosure(expected, observed[key])
                    source.append(list(ellipse(center, axis, minor)))
                else:
                    assert e["Origin"]["SourceType"] == "SPLINE" and raw["Flags"]["Value"] & 4 == 0
                    assert all(p["Z"] == 0 for p in raw["ControlPoints"])
                    spans = list(spline(raw))
                    for span, bounds in zip(spans, observed["Spans"], strict=True):
                        left, right = split(span)
                        for piece, key in ((span, "Full"), (left, "Left"), (right, "Right")):
                            for (x, y, w), bound in zip(piece, bounds[key], strict=True):
                                enclosure((x / w, y / w), bound)
                    source.append(spans)
            print(f"{pair} {path.suffixes[-2]}: {enclosed} scalar kernel enclosures checked")
            verify(pair + " " + path.suffixes[-2], source, [(), (0,)])


def fixtures():
    inner = list(ellipse((0, 0), (10, 0), (0, 5)))
    assert Piece(split(inner[0])[0]).p[-1] == (6, 4)
    for label, offset, expected in (("tangent", 0, None), ("clear", Q(1, 8), [(), (0,)]),
                                    ("crossing", Q(-1, 8), None)):
        outer = lines([(-18 + offset, 13), (30 + offset, -5), (24, -21), (-24, -3)])
        verify("ellipse " + label, [outer, inner], expected)
    # The two concentric ellipses differ by 1 µm on both semiaxes.
    thin = list(ellipse((0, 0), (Q(9999, 1000), 0), (0, Q(4999, 1000))))
    verify("1 micron wall / 10 micron requested bound", [inner, thin], [(), (0,)], depth_limit=15)
    def square(x, y, size):
        return lines([(x, y), (x + size, y), (x + size, y + size), (x, y + size)])
    verify("two holes and a nested material island",
           [square(0, 0, 20), square(1, 1, 8), square(2, 2, 2), square(12, 12, 4)],
           [(), (0,), (0, 1), (0,)])
    # Smooth joint at (0,0), then a rational cubic arch with positive weights.
    arch = ((0, 0, 1), (2, 0, 2), (6, 4, 2), (4, 0, 1))
    tail = lines([(4, 0), (5, -2), (-2, -2), (-2, 0), (0, 0)])[:-1]
    verify("positive-weight cubic with tangent line join", [[arch, *tail]], [()])
    # x=(t-.5)^2 and y=(t-.5)((t-.5)^2-1/16), equality at t=1/4 and 3/4.
    loop = controls([(Q(1, 4), Q(-3, 32)), (Q(-1, 12), Q(13, 96)),
                     (Q(-1, 12), Q(-13, 96)), (Q(1, 4), Q(3, 32))])
    left, right = split(loop)
    assert split(left)[0][-1] == split(right)[0][-1]
    verify("self-intersection in one cubic", [[loop, (loop[-1], loop[0])]], None)
    crossing = controls([(0, 0), (1, 3), (2, -3), (3, 0)])
    assert Piece(split(crossing)[0]).p[-1] == (Q(3, 2), 0)
    verify("adjacent cubic/line extra intersection", [[crossing, *lines([(3, 0), (5, -2), (4, 0), (0, 0)])[:-1]]], None)


if __name__ == "__main__":
    fixtures()
    inventor(*map(Path, sys.argv[1:]))
