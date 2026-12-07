"""Exact rational concept model: signed bending-stress support + longitudinal Bernstein B&B.
No product code, no CAD integration, no solver. SymPy only in independent reference.
Run: python stress_prototype.py --output prototype-result.json
"""
from fractions import Fraction as F
from math import isqrt, comb, factorial
from heapq import heappush, heappop
from dataclasses import dataclass
from pathlib import Path
import argparse, json, random
import sympy as sp

Z=F(0); O=F(1); H=F(1,2)
def pow2(k): return F(2)**k
def flog(v):
    assert v>0
    k=v.numerator.bit_length()-v.denominator.bit_length()
    return k if v>=pow2(k) else k-1

def sqrt_box(q,step):
    assert q>=0 and step>0
    n=q/(step*step); k=isqrt(n.numerator//n.denominator)
    l=k*step
    return (l,l if l*l==q else l+step)

def radical(a,q,s=1):
    """a + s sqrt(q), directed exact bracket with width <= 2^-96 |value|.
    Cancellation is handled before selecting the quantum; no floating sqrt.
    """
    assert q>=0 and s in (-1,1)
    if not q: return a,a
    e=flog(q)//2
    root_lo, root_hi=pow2(e),pow2(e+1)
    if a*s>=0:
        scale=max(abs(a),root_lo)
    else:
        diff=abs(a*a-q)
        if not diff: return Z,Z
        scale=diff/(abs(a)+root_hi)
    quantum=pow2(flog(scale)-96)
    lo,hi=sqrt_box(q,quantum)
    return (a+lo,a+hi) if s>0 else (a-hi,a-lo)

def round_box(lo,hi,bits=128):
    m=max(abs(lo),abs(hi))
    if not m:return Z,Z
    step=pow2(flog(m)-bits)
    return (lo//step*step,-((-hi)//step)*step)

def sincos(a,cardinal=None):
    if cardinal is not None:
        c,s=((O,Z),(Z,O),(-O,Z),(Z,-O))[cardinal%4]
        return (c,c),(s,s)
    assert abs(a)<=4
    if abs(a)<=pow2(-64):
        u=abs(a); si=(u-u**3/6,u);co=(1-u*u/2,O)
        if a<0:si=(-si[1],-si[0])
    else:
        # Taylor polynomials through degrees 78 and 79. Lagrange remainder <= |a|^79/79! and |a|^80/80!.
        cv=sum(((-1)**k*a**(2*k)/factorial(2*k) for k in range(40)),Z)
        sv=sum(((-1)**k*a**(2*k+1)/factorial(2*k+1) for k in range(40)),Z)
        ce=abs(a)**79/factorial(79);se=abs(a)**80/factorial(80)
        co=(cv-ce,cv+ce);si=(sv-se,sv+se)
    return round_box(*co),round_box(*si)

def interval_product(a,b):
    v=[x*y for x in a for y in b];return min(v),max(v)

def local_gradient(moment, jinv, co,si):
    # Use the general signed interval multiplication, including zero and sign changes.
    def mul_scalar(a,k):return min(a[0]*k,a[1]*k),max(a[0]*k,a[1]*k)
    def plus(a,b):return a[0]+b[0],a[1]+b[1]
    by=plus(mul_scalar(moment[0],-jinv[0][0]),mul_scalar(moment[1],-jinv[0][1]))
    bz=plus(mul_scalar(moment[0],-jinv[1][0]),mul_scalar(moment[1],-jinv[1][1]))
    return (plus(interval_product(co,by),interval_product(si,bz)),plus(mul_scalar(interval_product(si,by),-1),interval_product(co,bz)))

def add(a,b): return (a[0]+b[0],a[1]+b[1])
def sub(a,b): return (a[0]-b[0],a[1]-b[1])
def scale(a,k): return (a[0]*k,a[1]*k)
def dot(a,b): return a[0]*b[0]+a[1]*b[1]
def cross(a,b): return a[0]*b[1]-a[1]*b[0]
def neg(a): return scale(a,-1)
def exact(a): return ((a[0],a[0]),(a[1],a[1]))
def boxadd(a,b): return ((a[0][0]+b[0][0],a[0][1]+b[0][1]),(a[1][0]+b[1][0],a[1][1]+b[1][1]))
def boxscale(a,k): return tuple((min(l*k,u*k),max(l*k,u*k)) for l,u in a)
def corners(b): return tuple(dict.fromkeys((x,y) for x in b[0] for y in b[1]))
def center(b): return tuple((l+u)/2 for l,u in b)
BZERO=exact((Z,Z))
def poly(c,t):
    r=BZERO
    for p in reversed(c): r=boxadd(boxscale(r,t),p)
    return r

def vec(y,z): return F(y),F(z)
@dataclass(frozen=True)
class Point:
    p: tuple
@dataclass(frozen=True)
class Radial:
    c: tuple
    r2: F
    d: tuple
@dataclass(frozen=True)
class Arc:
    c: tuple
    r2: F
    a: tuple
    b: tuple
    ccw: bool=True
    full: bool=False
    def contains(self,d):
        if d==(0,0): return False
        if self.full: return True
        s,e=sub(self.a,self.c),sub(self.b,self.c)
        if not self.ccw: s,e=e,s
        k=cross(s,e); v=cross(s,d); w=cross(d,e)
        if k>0: return v>=0 and w>=0
        if k<0: return v>=0 or w>=0
        if dot(s,e)<0: return v>=0 and w>=0
        raise ValueError('ambiguous coincident rays for a non-full arc')
    def fixed(self):
        return (Point(self.a),Point(self.b),Radial(self.c,self.r2,sub(self.a,self.c)),Radial(self.c,self.r2,sub(self.b,self.c)))

@dataclass(frozen=True)
class Contour:
    points: tuple
    arcs: tuple=()
    def candidates(self,g):
        result=[Point(p) for p in self.points]
        for a in self.arcs:
            result.extend(a.fixed())
            if g!=(0,0) and a.contains(g): result.append(Radial(a.c,a.r2,g))
        return tuple(dict.fromkeys(result))
    def support(self,g):
        return max(at(p,g)[1] for p in self.candidates(g))

def at(p,g):
    if isinstance(p,Point):
        v=dot(p.p,g); return v,v
    d=p.d; v=dot(d,g); n=dot(d,d)
    assert n>0
    return radical(dot(p.c,g),p.r2*v*v/n,1 if v>=0 else -1)

def lower_witness(contour,box):
    cs=corners(box); mid=center(box)
    best=None
    for p in contour.candidates(mid):
        lo=min(at(p,g)[0] for g in cs)
        if best is None or lo>best[0]: best=lo,p
    return best

def bernstein(c):
    n=len(c)-1
    return [sum_boxes(boxscale(c[j],F(comb(k,j),comb(n,j))) for j in range(k+1)) for k in range(n+1)]
def sum_boxes(seq):
    b=BZERO
    for x in seq:b=boxadd(b,x)
    return b

def split(c):
    a=[];b=[];row=list(c)
    while row:
        a.append(row[0]);b.append(row[-1]);row=[boxscale(boxadd(x,y),H) for x,y in zip(row,row[1:])]
    return a,b[::-1]
@dataclass(frozen=True)
class Piece:
    a: F
    b: F
    c: tuple
    shape: Contour
    segment: int=0

def search(pieces,tol,sign=1,budget=4096,depth_limit=128):
    best=None; heap=[]; order=0; splits=0; offered=set()
    def offer(i,t):
        nonlocal best
        p=pieces[i]; x=F(float(p.a+(p.b-p.a)*t))
        assert p.a<=x<=p.b
        if (i,x) in offered:return
        offered.add((i,x));u=(x-p.a)/(p.b-p.a)
        box=boxscale(poly(p.c,u),F(sign));lo,fiber=lower_witness(p.shape,box)
        side='Right' if x==p.a else 'Left' if x==p.b else 'Interior'
        key=(x,{'Left':0,'Right':1,'Interior':2}[side],i)
        if best is None or lo>best[0] or lo==best[0] and key<best[1]:best=(lo,key,fiber,side)
    def push(i,a,b,c,depth):
        nonlocal order
        u=max(pieces[i].shape.support(g) for box in c for g in corners(boxscale(box,F(sign))))
        if u>best[0]:heappush(heap,(-u,i,order,a,b,c,depth));order+=1
    for i,p in enumerate(pieces):
        for t in (Z,O,H):offer(i,t)
    for i,p in enumerate(pieces):push(i,Z,O,bernstein(p.c),0)
    def upper():return max(best[0],-heap[0][0]) if heap else best[0]
    while upper()-best[0]>tol:
        if splits>=budget or heap[0][-1]>=depth_limit:raise RuntimeError('Gate')
        _,i,_,a,b,c,dep=heappop(heap);m=(a+b)/2
        offer(i,m);l,r=split(c);push(i,a,m,l,dep+1);push(i,m,b,r,dep+1);splits+=1
    lo,key,fiber,side=best
    return {'lo':lo,'hi':upper(),'x':key[0],'piece':key[2],'side':side,'fiber':fiber,'splits':splits}

# Independent reference: exact stationary root isolation of scalar polynomials.
# Horner interval evaluation on rational root brackets; no Bernstein in oracle.
t=sp.Symbol('t')
def rr(x):return sp.Rational(x.numerator,x.denominator)
def fr(x):return F(int(x.p),int(x.q))
def convolution(a,b):
    c=[Z]*(len(a)+len(b)-1)
    for i,x in enumerate(a):
        for j,y in enumerate(b):c[i+j]+=x*y
    return c

def scalar_at(c,x):
    v=Z
    for a in reversed(c):v=v*x+a
    return v

def scalar_max(c):
    e=sp.Poly(sum(rr(v)*t**i for i,v in enumerate(c)),t,domain=sp.QQ)
    lo=max(scalar_at(c,Z),scalar_at(c,O));hi=lo
    if e.degree()<=0:return lo,hi
    for (a,b),_ in sp.polys.polytools.intervals(e.diff(),eps=sp.Rational(1,2**160)):
        a,b=max(Z,fr(a)),min(O,fr(b))
        if a>b:continue
        lo=max(lo,scalar_at(c,a),scalar_at(c,b),scalar_at(c,(a+b)/2))
        l=u=Z
        for v in reversed(c):
            vals=(l*a,l*b,u*a,u*b);l=min(vals)+v;u=max(vals)+v
        hi=max(hi,u)
    return lo,max(lo,hi)

def exact_poly(y,z):
    n=max(len(y),len(z));return tuple(exact((F(y[i]) if i<len(y) else Z,F(z[i]) if i<len(z) else Z)) for i in range(n))
def piece(c,shape,a=Z,b=O,seg=0):return Piece(F(a),F(b),tuple(c),shape,seg)
def polygon_ref(p,sign):
    q=[scalar_max([sign*dot(center(c),v) for c in p.c]) for v in p.shape.points]
    return max(a for a,b in q),max(b for a,b in q)
def circle_ref(p):
    y=[center(c)[0] for c in p.c];z=[center(c)[1] for c in p.c]
    a,b=convolution(y,y),convolution(z,z);return scalar_max([x+y for x,y in zip(a,b)])

def bounds_str(v):return str(v)
def main(output):
    records=[];tol=F(1,10**8)
    def record(name,pieces,expected=None,reference=None,sign=1,tolerance=tol,budget=4096):
        try:r=search(pieces,tolerance,sign,budget)
        except RuntimeError:
            assert expected=='refuse',name
            records.append(dict(name=name,status='expected refusal'));return
        assert expected!='refuse',name
        assert r['hi']-r['lo']<=tolerance
        if reference is not None:
            a,b=reference;assert r['lo']<=a<=b<=r['hi'],(name,float(r['lo']),float(a),float(b),float(r['hi']))
        else:assert expected is not None
        p=pieces[r['piece']];g=boxscale(poly(p.c,(r['x']-p.a)/(p.b-p.a)),F(sign))
        assert min(at(r['fiber'],v)[0] for v in corners(g))==r['lo']
        records.append(dict(name=name,status='certified',splits=r['splits'],position=str(r['x']),side=r['side'],lower=float(r['lo']),upper=float(r['hi']),gapOverTolerance=float((r['hi']-r['lo'])/tolerance) if tolerance else 0))
    square=Contour(tuple(vec(y,z) for y,z in [(-1,-1),(1,-1),(1,1),(-1,1)]))
    # Interior maximum of the two bending components is not at separate component maxima.
    p=piece(exact_poly([0,2,-2],[0,0,1,-1]),square)
    for s in (1,-1):record('polygon-interior-'+str(s),[p],reference=polygon_ref(p,s),sign=s)
    # Sharp L (area 3, centroid 5/6, J inverse entries 44/35,16/35).
    l=Contour(tuple((F(y)-F(5,6),F(z)-F(5,6)) for y,z in [(0,0),(2,0),(2,1),(1,1),(1,2),(0,2)]))
    g=(F(16,35),F(44,35))
    p=piece([exact(g),exact(neg(g))],l)
    record('L-tension',[p],reference=(F(54,35),)*2)
    record('L-compression',[p],reference=(F(10,7),)*2,sign=-1)
    p=piece([exact(neg(g)),exact(g)],l)
    record('L-180-tension',[p],reference=(F(10,7),)*2)
    record('L-180-compression',[p],reference=(F(54,35),)*2,sign=-1)
    # Circle / partial arcs. Endpoints included, radial closure cannot enlarge linear support.
    o=vec(0,0);east=vec(1,0);north=vec(0,1);west=vec(-1,0)
    circ=Contour((),(Arc(o,O,east,east,full=True),))
    for name,arc,g,ref in [
        ('quarter-interior',Arc(o,O,east,north),vec(3,4),F(5)),
        ('quarter-outside',Arc(o,O,east,north),vec(-3,4),F(4)),
        ('quarter-reversed',Arc(o,O,north,east,False),vec(-3,4),F(4)),
        ('major-includes-west',Arc(o,O,north,east),vec(-1,0),O),
        ('semicircle-outside',Arc(o,O,east,west),vec(0,-1),Z),
        ('quarter-boundary',Arc(o,O,east,north),vec(1,0),O),
        ('rounded-endpoint',Arc(o,O,east,vec(0,F(1)+pow2(-50))),vec(0,1),O+pow2(-50))]:
        # constant gradient, exact algebraic support value
        record(name,[piece([exact(g)],Contour((),(arc,)))],reference=(ref,ref))
    # Center offset cancellation: r is large but the actual rightmost coordinate is 1.
    r=pow2(900);c=vec(1-r,0);a=vec(1,0)
    record('large-radius-cancellation',[piece([exact(east)],Contour((),(Arc(c,r*r,a,a,full=True),)))],reference=(O,O))
    # Exact original radius squared is preserved under reversal, even if the radius is irrational.
    ar=Arc(o,F(2),vec(1,1),vec(-1,1)); rev=Arc(o,F(2),ar.b,ar.a,False)
    ir=sqrt_box(F(2),pow2(-150))
    for name,aa in [('irrational-radius',ar),('irrational-radius-reversed',rev)]:
        record(name,[piece([exact(north)],Contour((),(aa,)))],reference=ir)
    record('arc-interior-x-maximum',[piece(exact_poly([F(3,4),1,-1],[F(3,4),1,-1]),Contour((),(Arc(o,O,east,north),)))],reference=ir)
    # Offset full circle (unit radius, center (2,1)), constant g=(3,4): 10+5=15.
    record('offset-circle',[piece([exact(vec(3,4))],Contour((),(Arc(vec(2,1),O,vec(3,1),vec(3,1),full=True),)))],reference=(F(15),)*2)
    # Public absolute centroid would round 2^53+1 to 2^53; local origin+offset preserves the actual lever.
    origin=pow2(53);cy=origin+1;pts=tuple((F(float(origin+y))-cy,F(z)-1) for y in (0,2) for z in (0,2))
    assert F(float(cy))==origin
    record('translated-rectangle-local-centroid',[piece([exact(east)],Contour(pts))],reference=(O,O))
    # A shallow arc reconstructed from its original start ray (stored Binary64 coordinates),
    # not from a once-rounded radius. The rightmost support is sqrt(r2)-start_y.
    sy=F(float(1-2**-49));sz=pow2(-24);r2=sy*sy+sz*sz
    shallow=Contour((),(Arc((-sy,Z),r2,(Z,-sz),(Z,sz)),))
    exact_shallow=radical(-sy,r2,1)
    refroot=sqrt_box(r2,pow2(-200));ref=(refroot[0]-sy,refroot[1]-sy)
    assert exact_shallow[0]>0
    record('shallow-arc-anchored-radius',[piece([exact(east)],shallow)],reference=ref,tolerance=tol*exact_shallow[0])
    # Radius rounding may erase the complete sagitta even though original coordinates are dyadic.
    sy=O;sz=pow2(-27);r2=sy*sy+sz*sz
    assert F(float(r2)**0.5)==1
    shallow=Contour((),(Arc((-sy,Z),r2,(Z,-sz),(Z,sz)),))
    refroot=sqrt_box(r2,pow2(-200));ref=(refroot[0]-sy,refroot[1]-sy)
    record('shallow-rounded-radius-erases-sagitta',[piece([exact(east)],shallow)],reference=ref,tolerance=tol*ref[0])
    # Nonzero uncertainty, independent exact representative polynomial in the coefficient boxes.
    nominal=exact_poly([F(1,4),2,-2],[F(-1,4),1,-1]);e=pow2(-50)
    uncertain=tuple(tuple((a-e,b+e) for a,b in box) for box in nominal)
    p=piece(nominal,square);q=piece(uncertain,square)
    for sign in (1,-1):
        record('small-coefficient-uncertainty-'+str(sign),[q],reference=polygon_ref(p,sign),sign=sign)
    # Non-representable interior witness. Exact x endpoints are neighbours in Binary64.
    record('unrepresentable-x',[piece(exact_poly([0,1,-1],[0]),square,O,O+pow2(-52))],expected='refuse',budget=64)
    record('wide-input-uncertainty',[piece([((O-F(1,1000),O+F(1,1000)),(Z,Z))],square)],expected='refuse',budget=32)
    # A boundary moment jump / different segment: left and right considered independently.
    record('two-piece-larger-right',[piece([exact(east)],square,0,1),piece([exact(vec(3,4))],square,1,2,1)],reference=(F(7),)*2)
    record('negative-signed-support',[piece([exact(east)],Contour((vec(-3,0),vec(-2,1))))],reference=(F(-2),)*2)
    # Gradient polynomial on a full circle: independent squared norm stationary oracle.
    rng=random.Random(96042)
    for i in range(24):
        y=[F(rng.randint(-8,8),8) for j in range(4)];z=[F(rng.randint(-8,8),8) for j in range(4)]
        p=piece(exact_poly(y,z),square)
        for s in (1,-1):record(f'polygon-{i:02d}-{s}',[p],reference=polygon_ref(p,s),sign=s)
        p=piece(exact_poly(y,z),circ);a,b=circle_ref(p)
        # Reference interval uses a different, fixed absolute root grid, with exact comparisons.
        lo=sqrt_box(a,pow2(-150))[0];hi=sqrt_box(b,pow2(-150))[1]
        record(f'circle-{i:02d}',[p],reference=(lo,hi))
    # Stress gradient inverse, rotation and scaling tests in exact rationals.
    # +alpha rectangle: installed J^-1 [[78/25,-54/25],[-54/25,219/50]], m=(0,-1),
    # actual R=(4/5,-3/5;3/5,4/5). Corner (1,1/2) stress 33/10.
    global_g=vec(F(-54,25),F(219,50));local_g=vec(F(4,5)*global_g[0]+F(3,5)*global_g[1],-F(3,5)*global_g[0]+F(4,5)*global_g[1]);rect=Contour(tuple(vec(y,z) for y in (-1,1) for z in (-H,H)))
    assert dot(local_g,vec(1,H))==F(33,10)
    for k in (-900,900):
        p=piece([exact(scale(local_g,pow2(k)))],rect)
        record(f'rect-scale-{k}',[p],reference=(F(33,10)*pow2(k),)*2,tolerance=tol*pow2(k))
    # Algebraic rounding: compare each bracket exactly against sign and square; include cancellation and extremes.
    round_checks=0
    for a,q,s in [(Z,F(2),1),(F(3),F(2),-1),(-F(3),F(2),1),(F(3),F(9),-1),(pow2(900),pow2(1800)+1,-1),(-pow2(900),pow2(1800)+1,1),(Z,pow2(-1800),-1)]:
        lo,hi=radical(a,q,s)
        def cmp(v):
            # sign of v - (a+s sqrt(q))
            d=v-a
            if s==1:return -1 if d<0 else (d*d>q)-(d*d<q)
            return 1 if d>0 else (q>d*d)-(q<d*d)
        assert cmp(lo)<=0 and cmp(hi)>=0
        round_checks+=1
    # True-angle enclosures, independently checked with 200-digit mpmath (sanity check; proof is Taylor remainder).
    import mpmath as mp
    mp.mp.dps=200
    def mpf(a):return mp.mpf(a.numerator)/a.denominator
    rotation_checks=0
    for a in [Z, F(1,3), F(-7,8), F(float(3.1415926535897927)),F(float(1.5707963267948963)),pow2(-900),-pow2(-64),F(4)]:
        co,si=sincos(a)
        for box,v in [(co,mp.cos(mpf(a))),(si,mp.sin(mpf(a)))]:
            # At tiny angles mp may round to exactly 1; use strict inequalities only when resolved.
            assert mpf(box[0])<=v<=mpf(box[1]),(a,box,v)
        rotation_checks+=1
    for q in range(4):
        co,si=sincos(Z,q);assert co[0]==co[1] and si[0]==si[1] and co[0]**2+si[0]**2==1
        rotation_checks+=1
    # Gradient sign and interval product: exact cardinal rotation of L swaps tension/compression.
    ji=((F(44,35),F(16,35)),(F(16,35),F(44,35)))
    co,si=sincos(Z,0);base=local_gradient(exact(vec(0,-1)),ji,co,si)
    assert base==exact(vec(F(16,35),F(44,35)))
    co,si=sincos(Z,2);assert local_gradient(exact(vec(0,-1)),ji,co,si)==exact(vec(F(-16,35),F(-44,35)))
    result=dict(description='Independent exact polynomial concept fixtures, not product C# beam cases',cases=len(records),certified=sum(x['status']=='certified' for x in records),expectedRefusals=sum(x['status']!='certified' for x in records),maxSplits=max(x.get('splits',0) for x in records),radicalChecks=round_checks,rotationChecks=rotation_checks,records=records)
    Path(output).write_text(json.dumps(result,indent=2,allow_nan=False)+'\n');print({k:v for k,v in result.items() if k!='records'})

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--output',default=str(Path(__file__).with_name('prototype-result.json')));main(p.parse_args().output)
