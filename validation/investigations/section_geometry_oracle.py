#!/usr/bin/env python3
"""Independent Green integrals for DEV-80. Requires mpmath from requirements.txt."""

import math
from fractions import Fraction

import mpmath as mp


def exact(value):
    if isinstance(value, mp.mpf):
        return value
    numerator, denominator = value.as_integer_ratio()
    return mp.mpf(numerator) / denominator


def green(y, z, dz):
    return [dz * f for f in (y, y**2 / 2, y * z, y * z**2, y**3 / 3, y**2 * z / 2)]


def integrate(curve, limit):
    return [mp.quad(lambda t: green(*curve(t))[i], [0, limit / 2, limit]) for i in range(6)]


def combine(*terms):
    return [sum(weight * values[i] for weight, values in terms) for i in range(6)]


def arc(center, radius, start=None, end=None):
    cy, cz = map(exact, center)
    radius = exact(radius)
    if start is None:
        angle, sweep = 0, 2 * mp.pi
    else:
        ay, az = map(exact, start)
        by, bz = map(exact, end)
        angle = mp.atan2(az - cz, ay - cy)
        sweep = (mp.atan2(bz - cz, by - cy) - angle) % (2 * mp.pi)

    def curve(t):
        theta = angle + t
        return cy + radius * mp.cos(theta), cz + radius * mp.sin(theta), radius * mp.cos(theta)

    return integrate(curve, sweep)


def line(start, end):
    y, z = map(exact, start)
    end_y, end_z = map(exact, end)
    dy, dz = end_y - y, end_z - z
    return integrate(lambda t: (y + t * dy, z + t * dz, dz), 1)


def radial(point, radius):
    y, z = map(exact, point)
    multiplier = exact(radius) / mp.sqrt(y * y + z * z)
    return y * multiplier, z * multiplier


def properties(net):
    area, qy, qz, iy, iz, iyz = net
    iy -= qz**2 / area
    iz -= qy**2 / area
    iyz -= qy * qz / area
    gap = mp.sqrt((iy - iz)**2 + (2 * iyz)**2)
    return area, qy / area, qz / area, iy, iz, iyz, (iy + iz + gap) / 2, (iy + iz - gap) / 2


def cases():
    r = math.nextafter(1., 0.)
    t = math.ldexp(1., -53)
    outer = arc((0, 0), 1.)
    result = {}
    eccentric = arc((t / 4, 0), r)
    result["eccentric thin ring"] = properties(combine((1, outer), (-1, eccentric)))
    start, end = (r, 0.), (r, -r * t)
    for name, a, b in (("almost complete", start, end), ("shallow cap", end, start)):
        curved = arc((0, 0), r, a, b)
        chord = line(radial(b, r), radial(a, r))
        contour = combine((1, curved), (1, chord))
        result[name] = properties(combine((1, outer), (-1, contour)) if name == "almost complete" else contour)

    # Equal canonical radii and dyadic centers give algebraic joins at z=±sqrt(3)/2.
    up, down = (0, mp.sqrt(3) / 2), (0, -mp.sqrt(3) / 2)
    lens = combine((1, arc((-0.5, 0), 1., down, up)), (1, arc((0.5, 0), 1., up, down)))
    result["irrational lens"] = properties(lens)

    # A thin rotated rectangle can lose its smaller eigenvalue even when
    # the diagonal tensor entries each look accurate.
    width = math.ldexp(1., -25)
    points = [(0., 0.), (1., 1.), (1 + width, 1 - width), (width, -width)]
    result["thin rotated polygon"] = properties(combine(
        *((-1, line(a, b)) for a, b in zip(points, points[1:] + points[:1]))))

    box = [(-4., -3.), (4., -3.), (4., 3.), (-4., 3.)]
    result["polygon with two holes"] = properties(combine(
        *((1, line(a, b)) for a, b in zip(box, box[1:] + box[:1])),
        (-1, arc((-1.5, 0.75), 0.5)), (-1, arc((2., -0.75), 0.25))))
    return result


if __name__ == "__main__":
    with mp.workdps(160):
        baseline = cases()
    with mp.workdps(220):
        expected_zero = {"eccentric thin ring": {2, 5}, "irrational lens": {1, 2, 5}}
        for name, values in cases().items():
            for i, (initial, final) in enumerate(zip(baseline[name], values)):
                if i in expected_zero.get(name, set()):
                    assert max(abs(initial), abs(final)) < mp.mpf("1e-135"), (name, i, initial, final)
                else:
                    assert abs(initial - final) <= abs(final) * mp.mpf("1e-28"), (name, i, initial, final)
            print(name, *(mp.nstr(value if i not in expected_zero.get(name, set()) else 0, 24)
                          for i, value in enumerate(values)))
    dy, dz = -Fraction(1, 2**52), Fraction(1, 8)
    print("second intersection", -2 * dy / (dy**2 + dz**2) * dz)
