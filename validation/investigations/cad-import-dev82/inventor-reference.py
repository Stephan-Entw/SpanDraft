"""Independent analytic references from selected, original Inventor DXF entities.

Requires ezdxf 1.4.3. Never writes source data or CAD captures to the repository.
The entity selections are case-specific observations, not classification rules.
"""
from pathlib import Path
import math
import sys
import ezdxf

root = Path(sys.argv[1])
files = {p.name.split(' ')[0]: p for p in root.glob('*.dxf')}

def entity(case, handle):
    return ezdxf.readfile(files[case]).entitydb[handle]

def rectangle(case, handles):
    lines = [entity(case, h) for h in handles]
    vertices = [tuple(e.dxf.start)[:2] for e in lines] + [tuple(e.dxf.end)[:2] for e in lines]
    xs, ys = zip(*vertices)
    return (min(xs), min(ys), max(xs), max(ys))

def rectangular_hole(outer, inner):
    w, h, iw, ih = outer[2]-outer[0], outer[3]-outer[1], inner[2]-inner[0], inner[3]-inner[1]
    a, b = w*h, iw*ih
    x, y = (outer[0]+outer[2])/2, (outer[1]+outer[3])/2
    u, v = (inner[0]+inner[2])/2, (inner[1]+inner[3])/2
    area=a-b; cx=(a*x-b*u)/area; cy=(a*y-b*v)/area
    iy=w*h**3/12+a*(y-cy)**2-(iw*ih**3/12+b*(v-cy)**2)
    iz=h*w**3/12+a*(x-cx)**2-(ih*iw**3/12+b*(u-cx)**2)
    iyz=a*(x-cx)*(y-cy)-b*(u-cx)*(v-cy)
    return area,cx-outer[0],cy-outer[1],iy,iz,iyz

# D2 is annotated 2:1, and its dimension measurements independently corroborate it.
o=rectangle('D2', ['1BA','1BB','1BC','1BD']); i=rectangle('D2',['1B6','1B7','1B8','1B9'])
o=tuple(v/2 for v in o); i=tuple(v/2 for v in i)
print('D2 section area, centroid from outer min, Iy, Iz, Iyz (mm units):',rectangular_hole(o,i))
# B's circular opening is in the plate, not in the C section.
o=rectangle('B',['184','185','186','187']); circle=entity('B','183'); r=circle.dxf.radius
w=o[2]-o[0]; h=o[3]-o[1]; ac=math.pi*r*r; area=w*h-ac
x0=(o[0]+o[2])/2; y0=(o[1]+o[3])/2; xh,yh=circle.dxf.center.x,circle.dxf.center.y
cx=(w*h*x0-ac*xh)/area; cy=(w*h*y0-ac*yh)/area
Iy=w*h**3/12+w*h*(y0-cy)**2-(math.pi*r**4/4+ac*(yh-cy)**2)
Iz=h*w**3/12+w*h*(x0-cx)**2-(math.pi*r**4/4+ac*(xh-cx)**2)
Iyz=w*h*(x0-cx)*(y0-cy)-ac*(xh-cx)*(yh-cy)
print('B plate area, centroid from outer min, Iy, Iz, Iyz (mm units):',area,cx-o[0],cy-o[1],Iy,Iz,Iyz)
# Two full, concentric, axis-aligned ellipses; no offset assumption.
a=entity('C2','170'); b=entity('C2','16F')
assert a.dxf.center.isclose(b.dxf.center)
A=a.dxf.major_axis.magnitude; B=A*a.dxf.ratio; aa=b.dxf.major_axis.magnitude; bb=aa*b.dxf.ratio
assert abs(a.dxf.major_axis.y)<1e-10 and abs(b.dxf.major_axis.y)<1e-10
area=math.pi*(A*B-aa*bb); iy=math.pi/4*(A*B**3-aa*bb**3); iz=math.pi/4*(B*A**3-bb*aa**3)
print('C2 semi-axes, area, Iy, Iz, Wy, Wz (mm units):', A,B,aa,bb,area,iy,iz,iy/B,iz/A)
