#!/usr/bin/env python3
"""Replay resultant gates and certify a scalar correction for the existing spring fixtures."""
from decimal import Decimal, localcontext
from fractions import Fraction as Q
import json
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent
TAU = Q(1, 10**8)
EI, SPRING, MODULUS, STRENGTH = Q(8192), Q(2**20), Q(1, 2**20), Q(235_000_000)


def excitation(forces, moments, length, rigid_translation=(), rigid_rotation=(), lines=()):
    """Exactly net point loads and integrate the absolute net linear intensity."""
    def net(loads, restrained):
        totals = {}
        for x, value in loads:
            totals[x] = totals.get(x, Q(0)) + Q(value)
        return sum(abs(value) for x, value in totals.items() if x not in restrained)

    events = sorted({x for start, end, _, _ in lines for x in (start, end)})
    integral = Q(0)
    for left, right in zip(events, events[1:]):
        active = [line for line in lines if line[0] <= left and right <= line[1]]

        def intensity(x):
            return sum((Q(q0) + Q(q1 - q0) * Q(x - a, b - a)
                        for a, b, q0, q1 in active), Q(0))

        first, last = intensity(left), intensity(right)
        if first * last < 0:
            integral += (right - left) * (first**2 + last**2) / (2 * abs(first - last))
        else:
            integral += (right - left) * (abs(first) + abs(last)) / 2

    return net(forces, rigid_translation) + Q(net(moments, rigid_rotation), length) + integral


def mixed(certificate, scale, require_positive):
    lower, nominal, upper = (Q(certificate[key]) for key in ('lowerBound', 'value', 'upperBound'))
    assert 0 <= lower <= upper and nominal >= 0
    if upper == 0:
        return nominal == 0
    budget = TAU * max(lower, scale)
    return (not require_positive or nominal > 0) and max(
        upper - lower, abs(nominal - lower), abs(upper - nominal)) <= budget


def directed(x, upward):
    value = float(x)
    return Q(math.nextafter(value, math.inf if upward else -math.inf)) if (
        Q(value) < x if upward else Q(value) > x) else Q(value)


def stress_certificate(moment, error):
    """Positive manual stress in this fixture and the existing conservative safety check."""
    nominal = Q(float(moment / MODULUS))
    lower = directed(max(0, moment - error) / MODULUS, False)
    upper = directed((moment + error) / MODULUS, True)
    safety = directed(STRENGTH / upper, False)
    accepted = lower > 0 and max(abs(nominal - lower), abs(upper - nominal)) <= TAU * lower
    accepted &= lower >= (1 - TAU) * upper and safety * lower >= (1 - TAU) * STRENGTH
    assert safety * upper <= STRENGTH
    return (lower, upper), accepted


def correction(delta, digits):
    # With free end moments M is a triangle of height r, with shear +/-r.
    # Integrating curvature against the triangular second-difference weight gives 2r/(3EI).
    # Spring equilibrium gives the same displacement second difference as (delta-6r)/k.
    stiffness_ratio = 6 + 2 * SPRING / (3 * EI)
    if digits is None:
        estimate = Q(float(delta) / float(stiffness_ratio))
    else:
        with localcontext() as context:
            context.prec = digits
            estimate = Q((Decimal(delta.numerator) / Decimal(delta.denominator))
                         / (Decimal(stiffness_ratio.numerator) / Decimal(stiffness_ratio.denominator)))
    # Exact a posteriori bound for the one-dimensional correction (no second beam solve).
    residual = abs(delta - stiffness_ratio * estimate)
    return estimate, residual / stiffness_ratio


def main():
    rows = json.loads((HERE / 'diagnostic.json').read_text())
    refs = json.loads((HERE.parent / 'dev96-block2d-performance/reference-values.json').read_text())
    assert excitation([(0, 2**55), (1, 1)], [], 2, (0,)) == 1
    assert excitation([(0, 2**55), (1, 1)], [], 2) == 2**55 + 1
    assert excitation([(1, 2**55), (1, -2**55), (1, 1)], [], 2) == 1
    assert excitation([], [(0, 2**55), (2, 4)], 2, rigid_rotation=(0,)) == 2
    ramp = (0, 2, -1, 1)
    assert excitation([], [], 2, lines=[ramp]) == 1
    assert excitation([], [], 2, lines=[ramp, (0, 2, 2**55, 2**55), (0, 2, -2**55, -2**55)]) == 1
    assert excitation([], [], 2, lines=[(0, 2, 2, 2), (1, 2, -2, -2)]) == 2
    for row in rows:
        family, exponent = row['id'].rsplit('-', 1)
        delta = Q(2048, 2**int(exponent))
        effective = (excitation([], [(0, -16), (2, 16)], 2) if family == 'near-shear'
                     else excitation([(0, -1024), (1, -2048), (2, -3072 + delta)], [], 2))
        scales = {'w': effective * 8 / EI, 'v': effective, 'm': effective * 2}
        for require_positive in (False, True):
            refused = [x for x in scales if not mixed(row[x], scales[x], require_positive)]
            assert refused == (['m'] if require_positive and row['id'] == 'near-moment-52' else [])
        if family != 'near-moment':
            continue
        oracle = Q(refs[row['id']]['stress'])
        outcomes = []
        for digits in (None, 34):
            moment, error = correction(delta, digits)
            (lower, upper), accepted = stress_certificate(moment, error)
            assert lower <= oracle <= upper and accepted
            outcomes.append(float(error / moment))
        # Simulate recombining displacements first, even with exact corrected displacement.
        # The free-end translations are -r/k, 2r/k, (delta-r)/k relative to the affine state.
        r = oracle * MODULUS
        base = [Q(-i, 1024) for i in (1, 2, 3)]
        changes = [-r / SPRING, 2*r / SPRING, (delta-r) / SPRING]
        stored = [Q(float(a + b)) for a, b in zip(base, changes)]
        reconstructed = (stored[0] - 2*stored[1] + stored[2]) * 3*EI/2
        recombined_error = float(abs(reconstructed-r)/r)
        if int(exponent) >= 30:
            assert recombined_error > TAU
        print(row['id'], 'binary64 / decimal34 correction errors', *outcomes,
              'binary64 recombination error', recombined_error)


if __name__ == '__main__':
    main()
