"""Shared result schema and tangent comparison."""
import math

PASS, FAIL, UNSUP, OPEN = "Pass", "Fail", "Unsupported", "Not run"


def check_row(library, fixture, area, check, status, error="", limit="", detail="",
              expected="", actual="", reference="Analytical fixture or independent DXF"):
    return dict(library=library, fixture=fixture, area=area, check=check, status=status,
                error=error, limit=limit, detail=detail, expected=expected, actual=actual, reference=reference)


def fit_result(library, fixture, points, target, pairs):
    domain = "Fit spline reconstruction"
    if not points or len(pairs) != 2:
        return [check_row(library, fixture, domain, "Reconstruct fit spline", FAIL,
                          detail="No usable samples or endpoint derivatives")]
    output = []
    positions = (points[0], points[len(points)//2], points[-1])
    error = max(math.dist(p, q) for p, q in zip(positions, target))
    limit = 128 * math.ulp(max(abs(x) for q in target for x in q))
    output.append(check_row(library, fixture, domain, "Three fit points",
                            PASS if error <= limit else FAIL, error, limit))
    vectors = [tuple(q-p for p,q in zip(a,b)) for a,b in pairs]
    error = max(math.dist(tuple(x/math.hypot(*v) for x in v), (1.,0.,0.))
                if math.hypot(*v) else math.inf for v in vectors)
    limit = 128 * math.ulp(1.)
    output.append(check_row(library, fixture, domain, "Endpoint tangent directions",
                            PASS if error <= limit else FAIL, error, limit))
    return output
