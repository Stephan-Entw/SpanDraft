"""Generate small ARC diagnostic controls with the independent ezdxf writer."""
import math
import sys
from pathlib import Path

import ezdxf


def sector(path, angle, end):
    doc = ezdxf.new("R2000", units=4)
    model = doc.modelspace()
    model.add_arc((10, 0), 10, 0, angle)
    model.add_line(end, (10, 0))
    model.add_line((10, 0), (20, 0))
    doc.saveas(path)


if __name__ == "__main__":
    output = Path(sys.argv[1])
    output.mkdir(parents=True, exist_ok=True)
    full_angle = math.radians(45.004)
    sector(output / "arc-45-rounded.dxf", 45.0, (10 + 10 * math.cos(full_angle), 10 * math.sin(full_angle)))
    sector(output / "arc-90-exact.dxf", 90.0, (10, 10))
    sector(output / "arc-90-true-gap.dxf", 90.0, (10.0005, 10))
