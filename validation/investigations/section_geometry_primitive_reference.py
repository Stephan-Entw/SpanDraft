#!/usr/bin/env python3
"""Emit the geometry primitive reference brackets embedded in Numerics."""

import math

import mpmath as mp


ATANS = (-2.**300, -1.5, -0.5, -2.**-100, 2.**-110, 0.125, 0.5,
         math.nextafter(0.5, 1.), 1., math.nextafter(1., 2.), 1.5, 2.**300)
CAPS = (2.**-54, 2.**-12, 0.25, 0.75, 1.5, "quarter", "half")


def cap(h):
    # Integrate the vertical slices of a unit cap. The coordinate t is
    # distance from the tip as a fraction of cap depth, measured along u.
    depth = 2 * mp.sin(h / 2)**2

    def v(t):
        return mp.sqrt(t * (2 - depth * t))

    # t=x^2 regularizes the square root at the tip. Integrating normalized
    # slices keeps the absolute quadrature target independent of cap depth.
    slices = (lambda t: 2 * v(t), lambda t: 2 * v(t) * (1 - t),
              lambda t: 2 * v(t) * (1 - t)**2, lambda t: 2 * v(t)**3 / 3)
    return [depth**power * mp.quad(lambda x: 2 * x * f(x*x), [0, 1])
            for f, power in zip(slices, (mp.mpf("1.5"), mp.mpf("2.5"), mp.mpf("3.5"), mp.mpf("2.5")))]



def bracket(value):
    # Decimal lower endpoint and a one-unit width, at 95 significant digits.
    exponent = int(mp.floor(mp.log10(abs(value)))) - 94
    return f"{int(mp.floor(value / mp.mpf(10)**exponent))}e{exponent}"


def fixtures():
    yield ["pi", *(bracket(x) for x in (mp.pi,))]
    for x in ATANS:
        yield ["atan", repr(x), bracket(mp.atan(mp.mpf(x)))]
    for x in CAPS:
        h = mp.pi / (4 if x == "quarter" else 2) if isinstance(x, str) else mp.mpf(x)
        yield ["cap", str(x), *(bracket(value) for value in cap(h))]


if __name__ == "__main__":
    with mp.workdps(145):
        baseline = list(fixtures())
    with mp.workdps(205):
        refined = list(fixtures())
    assert baseline == refined
    for row in refined:
        print(" ".join(row))
