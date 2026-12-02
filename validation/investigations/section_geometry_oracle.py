#!/usr/bin/env python3
"""Independent Green integrals and annulus matrix. Run with --probe and a Release probe DLL."""

import argparse
import itertools
import json
import math
import subprocess
from collections import namedtuple
from fractions import Fraction

import mpmath as mp


Segment = namedtuple("Segment", "start end center radius", defaults=(None, 0))
Case = namedtuple("Case", "name contours resolve rotation symmetry", defaults=(None, None, ()))


def exact(value):
    if isinstance(value, mp.mpf):
        return value
    numerator, denominator = value.as_integer_ratio()
    return mp.mpf(numerator) / denominator


def polygon(points):
    return [Segment(a, b) for a, b in zip(points, points[1:] + points[:1])]


def disk(center, radius, split=False):
    y, z = center
    a, b = (y + radius, z), (y - radius, z)
    return [Segment(a, b, center, radius), Segment(b, a, center, radius)] if split else [
        Segment(a, a, center, radius)]


def arc_data(segment):
    cy, cz = map(exact, segment.center)
    ay, az = map(exact, segment.start)
    by, bz = map(exact, segment.end)
    angle = mp.atan2(az - cz, ay - cy)
    sweep = 2 * mp.pi if segment.start == segment.end else (mp.atan2(bz - cz, by - cy) - angle) % (2 * mp.pi)
    return cy, cz, exact(segment.radius), angle, sweep


def green(y, z, dz):
    return [dz * f for f in (y, y**2 / 2, y * z, y * z**2, y**3 / 3, y**2 * z / 2)]


def integrate(segment):
    if segment.center is None:
        y, z = map(exact, segment.start)
        end_y, end_z = map(exact, segment.end)
        dy, dz = end_y - y, end_z - z
        return [mp.quad(lambda t: green(y + t * dy, z + t * dz, dz)[i], [0, 1]) for i in range(6)]

    cy, cz, r, angle, sweep = arc_data(segment)

    def integrand(t, i):
        theta = angle + t
        return green(cy + r * mp.cos(theta), cz + r * mp.sin(theta), r * mp.cos(theta))[i]

    return [mp.quad(lambda t: integrand(t, i), [0, sweep / 2, sweep]) for i in range(6)]


def combine(terms):
    terms = list(terms)
    return [sum(weight * values[i] for weight, values in terms) for i in range(6)]


def support(outer, cy, cz, dy, dz):
    projections = []

    def project(y, z):
        projections.append((y - cy) * dy + (z - cz) * dz)

    for segment in outer:
        if segment.center is None:
            project(*map(exact, segment.start))
            project(*map(exact, segment.end))
            continue
        y, z, r, start, sweep = arc_data(segment)
        for t in (start, start + sweep):
            project(y + r * mp.cos(t), z + r * mp.sin(t))
        for sign in (-1, 1):
            t = mp.atan2(sign * dz, sign * dy)
            if (t - start) % (2 * mp.pi) <= sweep:
                project(y + sign * r * dy, z + sign * r * dz)
    return max(projections), -min(projections)


def properties(area, cy, cz, iy, iz, iyz, outer):
    gap = mp.sqrt((iy - iz)**2 + (2 * iyz)**2)
    i1 = (iy + iz + gap) / 2
    i2 = (iy + iz - gap) / 2
    threshold = mp.mpf(2)**-46
    theta = 0 if gap <= threshold * max(iy, iz) else mp.atan2(-2 * iyz, iy - iz) / 2
    if theta == mp.pi / 2:
        theta = -theta
    if theta == -mp.pi / 2:
        c, s = 0, -1
    else:
        c, s = mp.cos(theta), mp.sin(theta)
    d1 = support(outer, cy, cz, -s, c)
    d2 = support(outer, cy, cz, c, s)
    w1 = tuple(i1 / d for d in d1)
    w2 = tuple(i2 / d for d in d2)
    y = support(outer, cy, cz, 0, 1)
    z = support(outer, cy, cz, 1, 0)
    if abs(iyz) <= threshold * mp.sqrt(iy * iz):
        axes = [("Y", (iy, *(iy / d for d in y))), ("Z", (iz, *(iz / d for d in z)))]
    else:
        axes = [("U", (i1, *w1)), ("V", (i2, *w2))]
    return (area, cy, cz, iy, iz, iyz, i1, i2, theta, *d1, *d2, *w1, *w2), axes, (sum(z), sum(y))


def from_boundary(contours, symmetry=()):
    boundaries = []
    for boundary in contours:
        raw = combine((1, integrate(segment)) for segment in boundary)
        sign = mp.sign(raw[0])
        boundaries.append([sign * value for value in raw])
    area, qy, qz, iy, iz, iyz = combine((1 if i == 0 else -1, raw)
                                        for i, raw in enumerate(boundaries))
    central = [area, qy / area, qz / area, iy - qz**2 / area, iz - qy**2 / area, iyz - qy * qz / area]
    outer = contours[0]
    # Check analytically known zeros at the current reference precision before
    # making decisions that depend on their exact sign.
    for i in symmetry:
        scale = (sum(support(outer, 0, 0, 1, 0)) if i == 1 else
                 sum(support(outer, 0, 0, 0, 1)) if i == 2 else mp.sqrt(central[3] * central[4]))
        assert abs(central[i]) <= scale * mp.mpf(10)**(-mp.mp.dps + 24), (i, central[i])
        central[i] = mp.mpf(0)
    return properties(*central, outer)


def reference_cases():
    r = math.nextafter(1., 0.)
    t = math.ldexp(1., -53)
    outer = disk((0, 0), 1.)
    yield Case("eccentric thin ring", [outer, disk((t / 4, 0), r)], symmetry=(2, 5))
    start, end = (r, 0.), (r, -r * t)

    def resolved_cap(a, b):
        def radial(p):
            y, z = map(exact, p)
            length = mp.sqrt(y * y + z * z)
            return exact(r) * y / length, exact(r) * z / length
        return [Segment(a, b, (0, 0), r), Segment(radial(b), radial(a))]

    yield Case("almost complete", [outer, [Segment(start, end, (0, 0), r), Segment(end, start)]],
               lambda: [outer, resolved_cap(start, end)])
    yield Case("shallow cap", [[Segment(end, start, (0, 0), r), Segment(start, end)]],
               lambda: [resolved_cap(end, start)])

    def lens(up, down):
        return [[Segment(down, up, (-0.5, 0), 1.), Segment(up, down, (0.5, 0), 1.)]]

    z = math.sqrt(3) / 2
    yield Case("irrational lens", lens((0, z), (0, -z)),
               lambda: lens((0, mp.sqrt(3) / 2), (0, -mp.sqrt(3) / 2)), symmetry=(1, 2, 5))
    width = math.ldexp(1., -25)
    yield Case("thin rotated polygon", [polygon([(0., 0.), (1., 1.), (1 + width, 1 - width), (width, -width)])])
    yield Case("polygon with two holes", [polygon([(-4., -3.), (4., -3.), (4., 3.), (-4., 3.)]),
                                          disk((-1.5, 0.75), 0.5), disk((2., -0.75), 0.25)])
    for name, gap, degrees in (("near-square Y/Z", -45, 1.), ("near-square U/V", -45, 45.),
                               ("near-square isotropic convention", -48, 37.)):
        height = 5 * (1 + math.ldexp(1., gap))
        yield Case(name, [polygon([(0., 0.), (5., 0.), (5., height), (0., height)])], rotation=degrees)


def annulus_cases():
    for exponent, gap, (dy, dz), split in itertools.product(
            (-248, -120, 0, 120, 240), (5, 15, 25, 45, 50, 52, 53),
            ((1, 0), (0, 1), (3, 4), (4, -3), (-3, -4)), (False, True)):
        r = math.ldexp(1., exponent)
        dr = math.ldexp(1., exponent - gap)
        center = (dy * dr / 8, dz * dr / 8)
        inner = r - dr
        case = Case(f"annulus {exponent} {gap} {dy} {dz} {split}",
                    [disk((0, 0), r, split), disk(center, inner, not split)])
        yield case, closed_annulus(r, inner, center, case.contours[0])


def closed_annulus(r, inner, center, outer):
    r, inner = map(exact, (r, inner))
    y, z = map(exact, center)
    difference = (r - inner) * (r + inner)
    area = mp.pi * difference
    inertia = area * (r*r + inner*inner) / 4
    shift = mp.pi * r*r * inner*inner / difference
    cy, cz = -inner*inner / difference * y, -inner*inner / difference * z
    return properties(area, cy, cz, inertia - shift*z*z, inertia - shift*y*y, -shift*y*z, outer)


def run_probe(path, cases):
    data = [dict(name=case.name, rotation=case.rotation,
                 contours=[[segment._asdict() for segment in boundary] for boundary in case.contours])
            for case in cases]
    raw = subprocess.run(["dotnet", path], input=json.dumps(data, allow_nan=False),
                         text=True, capture_output=True, check=True)
    return {result["name"]: result for result in json.loads(raw.stdout, parse_float=float)}


def quantity_scales(expected):
    values, _, spans = expected
    return [abs(values[0]), *spans, abs(values[3]), abs(values[4]), mp.sqrt(values[3] * values[4]),
            abs(values[6]), abs(values[7]), 1, *map(abs, values[9:])]


def check_precision(previous, current):
    assert len(previous[0]) == len(current[0]) == 17 and len(previous[1]) == len(current[1]) == 2
    for a, b, scale in zip(previous[0], current[0], quantity_scales(current)):
        assert abs(a - b) <= scale * mp.mpf("1e-28"), (a, b, scale)
    for (name_a, a), (name_b, b) in zip(previous[1], current[1]):
        assert name_a == name_b
        assert all(abs(x - y) <= abs(y) * mp.mpf("1e-28") for x, y in zip(a, b))


def compare(expected, actual):
    values, axes, _ = expected
    budget = mp.mpf(2)**-44
    assert len(values) == len(actual["values"]) == 17
    errors, subnormals = [], []
    for i, (reference, observed, scale) in enumerate(zip(values, actual["values"], quantity_scales(expected))):
        error = abs(exact(observed) - reference)
        rounded = float(reference)
        step = exact(math.ulp(rounded))
        assert error <= budget * scale + step / 2, (actual["name"], i, observed, reference)
        if 0 < abs(rounded) < math.ldexp(1., -1022):
            assert rounded == observed, (actual["name"], i, rounded, observed)
            subnormals.append(i)
        errors.append(error)
    assert [name for name, _ in axes] == [axis["name"] for axis in actual["axes"]]
    for (_, reference), observed in zip(axes, actual["axes"]):
        assert len(reference) == len(observed["values"]) == 3
        for x, y in zip(reference, observed["values"]):
            assert abs(x - exact(y)) <= budget * abs(x) + exact(math.ulp(float(x))) / 2
    return errors, subnormals


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--probe", required=True, help="path to the Release SectionGeometryProbe.dll")
    options = parser.parse_args()
    cases = list(reference_cases())
    with mp.workdps(160):
        annuli = list(annulus_cases())
        product = run_probe(options.probe, cases + [case for case, _ in annuli])

    def evaluate(case):
        if case.rotation is not None:
            # The exact dyadic vertices produced by Core are the input to the
            # independent Green integral, distinct from the ideal rotation.
            return from_boundary([polygon(product[case.name]["vertices"])])
        return from_boundary(case.resolve() if case.resolve else case.contours, case.symmetry)

    with mp.workdps(160):
        baseline = {case.name: evaluate(case) for case in cases}
    with mp.workdps(220):
        for case in cases:
            expected = evaluate(case)
            check_precision(baseline[case.name], expected)
            errors, _ = compare(expected, product[case.name])
            values, axes, _ = expected
            scales = quantity_scales(expected)
            relative = lambda indices: mp.nstr(max(errors[i] / scales[i] for i in indices), 5)
            print(case.name, relative((0, 3, 4, 6, 7)), mp.nstr(max(errors[1:3]), 5),
                  relative((5,)), relative(range(9, 17)), "axes=" + "/".join(name for name, _ in axes))
            if case.rotation is not None:
                unrotated = from_boundary(case.contours)
                beta = mp.radians(exact(case.rotation))
                c, s = mp.cos(beta), mp.sin(beta)
                mapped_i = c*c*values[3] + s*s*values[4] - 2*c*s*values[5]
                vertices = polygon(product[case.name]["vertices"])
                mapped_c = support(vertices, values[1], values[2], -s, c)[0]
                ideal_w = unrotated[0][3] / unrotated[0][9]
                mapped_error = abs(mapped_i / mapped_c / ideal_w - 1)
                assert mapped_error <= mp.mpf(2)**-44
                print("  mapped W+ relative deviation", mp.nstr(mapped_error, 9))
                if values[8] != 0:
                    drift = mp.degrees(values[8]) - case.rotation
                    change = 100 * (values[13] / unrotated[0][13] - 1)
                    print("  angle drift (deg)", mp.nstr(drift, 9), "W1+ change (%)", mp.nstr(change, 9))
        # The original published subset included these quantities. The probe
        # also compares tensors, the other fiber sides, and offered axes.
        historical = (0, 1, 2, 6, 7, 13, 15)
        limit = exact(math.ldexp(1., -1022))
        normal_errors = []
        subnormal_count = 0
        all_subnormal_count = 0
        for (case, expected), (_, initial) in zip(annulus_cases(), annuli):
            check_precision(initial, expected)
            errors, subnormals = compare(expected, product[case.name])
            subnormal_count += sum(i in historical for i in subnormals)
            all_subnormal_count += len(subnormals)
            normal_errors.extend(errors[i] / abs(expected[0][i]) for i in historical if abs(expected[0][i]) >= limit)
        assert len(annuli) == 350 and subnormal_count == 80
        print(f"Annuli: {len(annuli)}; normal relative max {mp.nstr(max(normal_errors), 9)}; "
              f"subnormal matches {subnormal_count} (original subset), {all_subnormal_count} (all geometry fields)")
    dy, dz = -Fraction(1, 2**52), Fraction(1, 8)
    print("second intersection", -2 * dy / (dy**2 + dz**2) * dz)


if __name__ == "__main__":
    main()
