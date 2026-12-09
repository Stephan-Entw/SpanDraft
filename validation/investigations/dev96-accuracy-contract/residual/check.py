"""Check saved prototype certificates against independent analytical values."""
import json
import math
from fractions import Fraction as Q
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
TAU = Q(1, 10**8)
EI, K, W, STRENGTH = 8192, 2**20, Q(1, 2**20), 235_000_000


def raw(value):
    ratio, exponent = value.split("*2^")
    return Q(ratio) * Q(2)**int(exponent)


def outward(x, upward):
    value = float(x)
    if (Q(value) < x if upward else Q(value) > x):
        value = math.nextafter(value, math.inf if upward else -math.inf)
    return Q(value)


def bounds(cert):
    return outward(raw(cert["lower"]), False), outward(raw(cert["upper"]), True)


def strict(cert):
    lower, upper = bounds(cert)
    nominal = Q(cert["nominal"])
    return lower > 0 and max(abs(nominal - lower), abs(upper - nominal)) <= TAU * lower


def field(piece, right):
    w, t, m, v = (raw(piece[x]) for x in ("w", "theta", "m", "v"))
    h = Q(piece["end"]) - Q(piece["start"]) if right else Q(0)
    return w + h*t + h*h*m/(2*EI) + h**3*v/(6*EI), t + h*m/EI + h*h*v/(2*EI), m + h*v, v


def main():
    report = json.loads(Path(sys.argv[1]).read_text())
    refs = json.loads((HERE.parents[1] / "dev96-block2d-performance/reference-values.json").read_text())
    assert len(report) == 6
    for name, modes in report.items():
        control = name == "sub-ulp-net-load"
        exponent = 52 if control else int(name.rsplit("-", 1)[1])
        delta = Q(2048, 2**exponent)
        # For the extra control: the analytic symmetric spring second difference is
        # (delta - 2*delta_mid - 6*r)/k and the triangle curvature contributes 2*r/(3EI).
        moment = (delta - 2*Q(1, 2**50)) / (6 + Q(2*K, 3*EI)) if control else Q(refs[name]["m"])
        expected = {"w": Q(3, 1024) - (delta - moment)/K,
                    "m": moment, "v": moment if control else Q(refs[name]["v"]),
                    "stress": moment/W if control else Q(refs[name]["stress"])}
        for index, row in enumerate(modes):
            assert row["monotone"] and 0 <= row["defect"] < 1 and row["roundedDifference"] > 0
            pieces = row["pieces"]
            left, right = field(pieces[0], True), field(pieces[1], False)
            assert all(field(p, endpoint)[0] < 0 for p in pieces for endpoint in (False, True))
            e0, e1 = [[raw(e) for e in p["errors"]] for p in pieces]
            # At the shared station, one physical w, theta and moment must be common to both enclosures.
            assert abs(left[0]-right[0]) <= e0[0]+e0[1]+e0[2]/(2*EI)+e0[3]/(6*EI)+e1[0]
            assert abs(left[1]-right[1]) <= e0[1]+e0[2]/EI+e0[3]/(2*EI)+e1[1]
            assert abs(left[2]-right[2]) <= e0[2]+e0[3]+e1[2]
            endpoints = [field(p, end) for p in pieces for end in (False, True)]
            for quantity, component in (("w", 0), ("m", 2), ("v", 3), ("stress", 2)):
                c = row[quantity]
                samples = endpoints if quantity != "v" else endpoints[::2]
                witness = abs(float(samples[c["witness"]][component]))
                if quantity == "stress":
                    witness /= float(W)
                assert c["nominal"] == witness
                lower, upper = bounds(c)
                assert lower <= expected[quantity] <= upper, (name, index, quantity)
            lower, upper = bounds(row["stress"])
            safety = outward(Q(STRENGTH)/upper, False)
            assert safety <= Q(STRENGTH)/expected["stress"]
            accepted = all(strict(row[x]) for x in expected)
            accepted &= safety * lower >= (1 - TAU) * STRENGTH
            accepted &= lower >= (1 - TAU) * upper
            if index == 0:
                assert accepted and all(float(left[i]) == float(right[i]) for i in range(3))
                search = row["existingSearch"]
                for key, certificate in zip(("w", "v", "m"), search["resultants"]):
                    assert certificate["accepted"] and certificate["splits"] == 0
                    assert Q(certificate["lower"]) <= expected[key] <= Q(certificate["upper"])
                for c in search["stress"]:
                    l, u = outward(raw(c["lower"]), False), outward(raw(c["upper"]), True)
                    nominal = Q(c["nominal"])
                    piece = pieces[c["piece"]]
                    offset = Q(c["position"]) - Q(piece["start"])
                    assert c["publishedMoment"] == float(raw(piece["m"]) + offset * raw(piece["v"]))
                    assert nominal == abs(Q(c["publishedMoment"])/W)
                    assert l <= expected["stress"] <= u and l > 0
                    assert max(abs(nominal-l), abs(u-nominal)) <= TAU*l
                    assert l >= (1-TAU)*u and outward(Q(STRENGTH)/u, False)*l >= (1-TAU)*STRENGTH
            if index == 1 and control or index == 2 and exponent >= 30:
                assert not accepted
            width = float((upper-lower)/upper)
            print(name, ("exact split", "rounded split", "exact collapsed")[index],
                  f"relative stress width {width:.3g}, accepted={accepted}, "
                  f"shared rounded w/rotation/M={[float(left[i]) == float(right[i]) for i in range(3)]}")


if __name__ == "__main__":
    main()
