import argparse
import cmath
import json
import math
from pathlib import Path
from runpy import run_path


def multiply(a, b):
    result = {}
    for i, x in a.items():
        for j, y in b.items():
            result[i + j] = result.get(i + j, 0) + x * y
    return result


def green(y, z, dz):
    return (y * dz, y**2 * dz / 2, y * z * dz,
            y * z**2 * dz, y**3 * dz / 3, y**2 * z * dz / 2)


def integrate(start, end):
    y, z, bulge = start
    dy, dz = end[0] - y, end[1] - z
    if not bulge:
        # Simpson's 3/8 rule integrates these degree-three polynomials exactly.
        samples = [green(y + dy * t, z + dz * t, dz) for t in (0, 1/3, 2/3, 1)]
        return [math.fsum(w * value for w, value in zip((1, 3, 3, 1), values)) / 8
                for values in zip(*samples)]

    normal = (1 - bulge**2) / (4 * bulge)
    cy, cz = y + dy / 2 - normal * dz, z + dz / 2 + normal * dy
    radius = math.hypot(dy, dz) * (1 + bulge**2) / (4 * abs(bulge))
    sweep = 4 * math.atan(bulge)
    midpoint = math.atan2(z - cz, y - cy) + sweep / 2
    # Fourier coefficients in the angle measured from the arc midpoint.
    v = radius * cmath.exp(1j * midpoint) / 2
    Y = {0: cy, 1: v, -1: v.conjugate()}
    Z = {0: cz, 1: -1j * v, -1: 1j * v.conjugate()}
    dZ = {1: v, -1: v.conjugate()}
    YY = multiply(Y, Y)
    polys = (Y, YY, multiply(Y, Z), multiply(Y, multiply(Z, Z)),
             multiply(YY, Y), multiply(YY, Z))
    return [
        math.fsum(c.real * (2 * math.sin(k * sweep / 2) / k if k else sweep)
                  for k, c in multiply(poly, dZ).items()) / divisor
        for poly, divisor in zip(polys, (1, 2, 1, 1, 3, 2))
    ]


def reference(drawing, handles):
    records = run_path(str(Path(__file__).with_name("check-architecture.py")))["dxf_records"]
    rings = {}
    vertices = None
    for _, kind, fields in records(drawing):
        fields = dict(fields)
        if kind == b"POLYLINE":
            handle = fields.get(5, b"").decode()
            vertices = None
            if handle in handles:
                if not int(fields[70]) & 1:
                    raise ValueError(f"{handle} is open")
                vertices = rings[handle] = []
        elif kind == b"VERTEX" and vertices is not None:
            vertices.append((float(fields[10]), float(fields[20]), float(fields.get(42, b"0"))))
        elif kind == b"SEQEND":
            vertices = None
    if rings.keys() != set(handles) or any(len(ring) < 3 for ring in rings.values()):
        raise ValueError("Selected contours are missing or incomplete")

    moments = {}
    for handle, ring in rings.items():
        parts = [integrate(a, b) for a, b in zip(ring, ring[1:] + ring[:1])]
        sums = list(map(math.fsum, zip(*parts)))
        moments[handle] = [math.copysign(1, sums[0]) * value for value in sums]
    outer = max(moments, key=lambda handle: moments[handle][0])
    area, sy, sz, iy, iz, iyz = [
        math.fsum(values[i] if handle == outer else -values[i] for handle, values in moments.items())
        for i in range(6)
    ]
    cy, cz = sy / area, sz / area
    iy, iz, iyz = iy - area * cz**2, iz - area * cy**2, iyz - area * cy * cz
    half_gap = math.hypot((iy - iz) / 2, iyz)
    return {
        "outer": outer, "holes": [handle for handle in rings if handle != outer],
        "arc_count": sum(bulge != 0 for ring in rings.values() for _, _, bulge in ring),
        "area_mm2": area, "centroid_dxf_mm": [cy, cz],
        "Iy_mm4": iy, "Iz_mm4": iz, "Iyz_mm4": iyz,
        "principal_moments_mm4": [(iy + iz) / 2 + half_gap, (iy + iz) / 2 - half_gap],
    }


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Green integrals of the selected original DXF contours")
    parser.add_argument("drawing", type=Path)
    parser.add_argument("probe_report", type=Path)
    args = parser.parse_args()
    report = json.loads(args.probe_report.read_bytes())
    print(json.dumps(reference(args.drawing, [item["Handle"] for item in report["Selected"]]), indent=2))
