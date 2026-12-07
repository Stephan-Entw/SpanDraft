#!/usr/bin/env python3
"""Independent Stage 4 block 1 study. Exact rational Bernstein boxes.
Run: python resultant_prototype.py (Python 3; SymPy for independent reference).
No product code, no floating point arithmetic for bounds or decisions.
"""
from dataclasses import dataclass
from fractions import Fraction as F
from math import comb, nextafter, inf, sqrt
from heapq import heappush, heappop
from itertools import count
import json, random, struct
from pathlib import Path
import sympy as sp

@dataclass(frozen=True)
class I:
    lo: F
    hi: F
    def __add__(self, other):
        return I(self.lo+other.lo, self.hi+other.hi)
    def scale(self, k):
        a,b=self.lo*k,self.hi*k
        return I(min(a,b),max(a,b))
    @staticmethod
    def point(v): return I(F(v),F(v))
    @staticmethod
    def around(v,e): return I(F(v)-F(e),F(v)+F(e))
    def minabs(self): return max(F(0),self.lo,-self.hi)
    def maxabs(self): return max(abs(self.lo),abs(self.hi))

ZERO=I.point(0)
def isum(xs): return sum(xs,ZERO)
def vadd(a,b): return tuple(x+y for x,y in zip(a,b))
def vscale(a,k): return tuple(x.scale(k) for x in a)
def norm_lo(v): return sum(x.minabs()**2 for x in v)
def norm_hi(v): return sum(x.maxabs()**2 for x in v)

def power_to_bernstein(coeffs):
    n=len(coeffs)-1
    return tuple(tuple(isum(coeffs[j][d].scale(F(comb(k,j),comb(n,j))) for j in range(k+1))
                       for d in (0,1)) for k in range(n+1))

def split(ctrl):
    row=ctrl; left=[row[0]]; right=[row[-1]]
    while len(row)>1:
        row=tuple(vscale(vadd(a,b),F(1,2)) for a,b in zip(row,row[1:]))
        left.append(row[0]); right.append(row[-1])
    return tuple(left),tuple(reversed(right))

def eval_power(coeffs,t):
    p=(ZERO,ZERO)
    for c in reversed(coeffs): p=vadd(vscale(p,t),c)
    return p

def gap_ok(u,l,tol):
    # sqrt(u) <= sqrt(l)+tol, with exact comparisons and no square root.
    d=u-l-tol*tol
    return d<=0 or d*d<=4*tol*tol*l

@dataclass(frozen=True)
class Piece:
    a:F; b:F; coeffs:tuple

def search(pieces,tol,max_splits=4096,max_depth=128):
    heap=[]; serial=count(); seen=set(); lower=F(-1); witness=None; splits=0
    def sample(i,t):
        nonlocal lower,witness
        p=pieces[i]
        # The witness must be reproducible at a real Binary64 SI position.
        x=F(float(p.a+(p.b-p.a)*t))
        x=max(p.a,min(p.b,x)); key=(i,x)
        if key in seen:return
        seen.add(key)
        l=norm_lo(eval_power(p.coeffs,(x-p.a)/(p.b-p.a)))
        side=1 if x==p.a else 0 if x==p.b else 2
        w=(x,side,i)
        if l>lower or l==lower and (witness is None or w<witness):lower,witness=l,w
    def push(i,a,b,ctrl,depth):
        u=max(map(norm_hi,ctrl))
        if u>lower: heappush(heap,(-u,next(serial),i,a,b,ctrl,depth))
    for i,p in enumerate(pieces):
        assert p.a<p.b and F(float(p.a))==p.a and F(float(p.b))==p.b
        sample(i,F(0)); sample(i,F(1)); sample(i,F(1,2))
        push(i,F(0),F(1),power_to_bernstein(p.coeffs),0)
    while heap:
        upper=max(lower,-heap[0][0])
        if gap_ok(upper,lower,tol):break
        if splits>=max_splits or heap[0][-1]>=max_depth:
            return dict(accepted=False,splits=splits,lower2=lower,upper2=upper,witness=witness,samples=len(seen))
        _,_,i,a,b,c,depth=heappop(heap)
        m=(a+b)/2; sample(i,m)
        l,r=split(c);push(i,a,m,l,depth+1);push(i,m,b,r,depth+1);splits+=1
    upper=max(lower,-heap[0][0]) if heap else lower
    return dict(accepted=True,splits=splits,lower2=lower,upper2=upper,witness=witness,samples=len(seen))

def box_coeffs(y,z,ey=None,ez=None):
    n=max(len(y),len(z)); y=list(y)+[0]*(n-len(y));z=list(z)+[0]*(n-len(z))
    ey=ey or [0]*n;ez=ez or [0]*n
    return tuple((I.around(a,e),I.around(b,f)) for a,b,e,f in zip(y,z,ey,ez))

def reference_max2(y,z):
    """Independent exact Sturm root isolation of derivative of wy^2+wz^2.
    Evaluate all stationary brackets with rational interval Horner; no Bernstein.
    """
    t=sp.Symbol('t'); P=sp.Poly(sum(sp.Rational(a)*t**i for i,a in enumerate(y))**2+
                             sum(sp.Rational(a)*t**i for i,a in enumerate(z))**2,t)
    cs=[F(c) for c in reversed(P.all_coeffs())]
    def at(a,b):
        p=I.point(0)
        for c in reversed(cs):
            v=[p.lo*a,p.lo*b,p.hi*a,p.hi*b];p=I(min(v)+c,max(v)+c)
        return p
    values=[at(F(0),F(0)),at(F(1),F(1))]
    if not P.diff().is_zero:
        for ((a,b),m) in P.diff().intervals(eps=sp.Rational(1,2**140),inf=0,sup=1):
            values.append(at(F(a),F(b)))
    return max(v.lo for v in values),max(v.hi for v in values)

def center(coeffs): return tuple(tuple((v.lo+v.hi)/2 for v in c) for c in coeffs)
def components(cs):return tuple(zip(*cs))

def transfer(h,H,w,psi,m,v,q,dq):
    # all in exact SI, local parameter t in [0,1]; H exact rational
    def mat(a):return tuple(isum(a[k].scale(H[j][k]) for k in (0,1)) for j in (0,1))
    return (w,vscale(psi,h),vscale(mat(m),h*h/2),vscale(mat(v),h**3/6),
            tuple(I.point(h**4*H[j][1]*q/24) for j in (0,1)),
            tuple(I.point(h**4*H[j][1]*dq/120) for j in (0,1)))

def spectral(E,I1,I2,dy,dz):
    n=dy*dy+dz*dz
    return (( (I1*dy*dy+I2*dz*dz)/(E*I1*I2*n),(I1-I2)*dy*dz/(E*I1*I2*n)),
            ((I1-I2)*dy*dz/(E*I1*I2*n),(I1*dz*dz+I2*dy*dy)/(E*I1*I2*n)))

results=[]
def check(name, pieces, scale, expected=True, truths=None, **kw):
    tol=scale/F(10**8); r=search(pieces,tol,**kw)
    assert r['accepted']==expected,(name,r)
    if truths is None: truths=[center(p.coeffs) for p in pieces]
    refs=[reference_max2(*components(c)) for c in truths]
    reflo=max(a for a,b in refs); refhi=max(b for a,b in refs)
    # The independent enclosure can straddle a rational exact endpoint by its own tiny width.
    # Require containment of the reference bracket, or exact equality at a resolved endpoint.
    assert r['lower2']<=reflo and refhi<=r['upper2'],(name,r,reflo,refhi)
    if expected: assert gap_ok(r['upper2'],r['lower2'],tol)
    # Report dimensionless values, avoiding overflow/underflow in display.
    results.append(dict(name=name,accepted=r['accepted'],splits=r['splits'],samples=r['samples'],
        witness=float(r['witness'][0]),lowerOverScale=sqrt(float(r['lower2']/scale**2)),
        upperOverScale=sqrt(float(r['upper2']/scale**2)),referenceOverScale=sqrt(float(reflo/scale**2))))
    return r

def P(c,a=0,b=1):return Piece(F(a),F(b),c)

def sqrt_bracket(s):
    """Exact floor/ceil Binary64 sqrt, including subnormals; no float square."""
    assert s>=0
    def as_float(bits): return struct.unpack('>d',struct.pack('>Q',bits))[0]
    hi=0x7fefffffffffffff
    assert F(as_float(hi))**2>=s
    lo=0
    while lo<hi:
        m=(lo+hi+1)//2
        if F(as_float(m))**2<=s:lo=m
        else:hi=m-1
    f=as_float(lo)
    return f,f if F(f)**2==s else as_float(lo+1)

def sqrt_nearest(s):
    a,b=sqrt_bracket(s)
    if a==b:return a
    mid=(F(a)+F(b))/2
    bits=struct.unpack('>Q',struct.pack('>d',a))[0]
    return a if s<mid**2 or s==mid**2 and bits%2==0 else b

def check_rounding():
    values=[F(0),F(2)**-2148,F(2)**-2150,F(2)**-2045,F(2),F(2)**1800,F(2)**2000,
            F(float.fromhex('0x1.fffffffffffffp1023'))**2]
    for value in values:
        a,b=sqrt_bracket(value)
        assert F(a)**2<=value<=F(b)**2 and (a==b or nextafter(a,inf)==b)
    for a in (0.,1.,nextafter(1.,inf),float.fromhex('0x1.ffffffffffffep1023')):
        b=nextafter(a,inf); mid=(F(a)+F(b))/2
        bits=struct.unpack('>Q',struct.pack('>d',a))[0]
        assert sqrt_nearest(mid**2)==(a if bits%2==0 else b)
        step=(F(b)-F(a))/4
        assert sqrt_nearest((mid-step)**2)==a
        assert sqrt_nearest((mid+step)**2)==b
    return len(values)+12

def main():
    cubic=box_coeffs([0,1,-2,1],[0,0,1,-1]);r=check('different component maxima',[P(cubic)],F(1))
    assert r['lower2']==F(1,32) and r['witness'][0]==F(1,2)
    check('degree five with oblique load',[P(box_coeffs([0,F(1,3),-2,3,-2,F(2,3)],[0,-1,3,-4,3,-1]))],F(1))
    check('constant',[P(box_coeffs([3],[4]))],F(5))
    check('exact zero',[P(box_coeffs([0],[0]))],F(1))
    check('flat maximum',[P(box_coeffs([F(15,16),F(1,2),-F(3,2),2,-1],[0]))],F(1))
    check('near endpoint',[P(box_coeffs([1,-F(1,2**30),-1],[0]))],F(1))
    check('near interior endpoint maximum',[P(box_coeffs([1-F(1,2**24),F(1,2**11),-1],[0]))],F(1))
    # Two exactly equal, closely spaced interior maxima: 1 - ((t-a)*(t-b))^2.
    a=F(1,2)-F(1,2**12); b=F(1,2)+F(1,2**12)
    check('close equal interior maxima',[P(box_coeffs([1-a*a*b*b,2*a*b*(a+b),-(a+b)**2-2*a*b,2*(a+b),-1],[0]))],F(1))
    check('two tied maxima',[P(box_coeffs([1,-4,4],[0])),P(box_coeffs([1,-4,4],[0]),1,2)],F(1))
    for e in (-900,900):
        scale=F(2)**e; c=tuple(vscale(x,scale) for x in cubic)
        check(f'power of two scaling {e}',[P(c)],scale)
    c=box_coeffs([0,1,-1],[0]);a=F(1);b=F(nextafter(1.,inf))
    check('no representable interior witness',[P(c,a,b)],F(1),False,max_splits=64,max_depth=32)
    check('uncertainty wider than contract',[P(box_coeffs([1],[0],[F(1,1000)],[0]))],F(1),False,max_splits=32)
    check('tiny maximum relative to solver scale',[P(box_coeffs([0,F(1,2**40),-F(1,2**40)],[0]))],F(1))
    # Known exact cantilever, H off diagonal, linear load; coefficients obtained from initial equilibrium and H.
    H=spectral(F(1),F(4),F(1),F(4,5),F(3,5)); p=F(-1)
    c=transfer(F(1),H,(ZERO,ZERO),(ZERO,ZERO),(ZERO,I.point(p)),(ZERO,I.point(-p)),F(0),F(0))
    r=check('oblique cantilever, closed form',[P(c)],F(1)); assert r['witness'][0]==1
    # Cancellation witness: intensities -2^55, +2^55 and 2t-1. Exact sum q0=-1,dq=2.
    q=sum(map(F,[-2**55,2**55,-1]));dq=F(2)
    assert q==-1 and float(-1)+float(-2**55)+float(2**55)==0
    c=transfer(F(1),H,(ZERO,ZERO),(ZERO,ZERO),(ZERO,I.point(F(1,6))),(ZERO,ZERO),q,dq)
    check('cancelling line intensities',[P(c)],F(1))
    rng=random.Random(960401)
    for i in range(120):
        # Exact mechanics polynomial with uncertain initial state, and an independently chosen true state in the box.
        h=F(rng.randint(1,8),8); H=spectral(F(rng.randint(1,4)),F(rng.randint(1,100)),F(1),F(rng.choice([-4,-3,3,4])),F(rng.choice([-3,-4,3,4])))
        vals=[F(rng.randint(-8,8),4) for _ in range(8)]; errors=[F(rng.randint(0,4),2**45) for _ in vals]
        q,dq=F(rng.randint(-8,8),4),F(rng.randint(-8,8),4)
        if i>=60:
            # Force nominal W=0 at both endpoints: nontrivial interior extrema,
            # as on a piece between radial supports. These are local fields, not complete beam solves.
            vals[0]=vals[1]=F(0);errors[0]=errors[1]=F(0)
            rest=transfer(h,H,(ZERO,ZERO),(ZERO,ZERO),tuple(map(I.point,vals[4:6])),tuple(map(I.point,vals[6:8])),q,dq)
            endpoint=eval_power(rest,F(1))
            vals[2],vals[3]=(-v.lo/h for v in endpoint)
        states=[I.around(v,e) for v,e in zip(vals,errors)]
        true=[I.point(v+e*F(rng.randint(-4,4),4)) for v,e in zip(vals,errors)]
        c=transfer(h,H,*[tuple(states[j:j+2]) for j in range(0,8,2)],q,dq)
        exact=transfer(h,H,*[tuple(true[j:j+2]) for j in range(0,8,2)],q,dq)
        # Independently compare component enclosures at arbitrary rational points.
        for t in (F(0),F(1,7),F(1,3),F(3,5),F(1)):
            enclosed=eval_power(c,t); actual=eval_power(exact,t)
            assert all(a.lo<=b.lo<=b.hi<=a.hi for a,b in zip(enclosed,actual))
        check(f'random physical piece {i:02}',[P(c,0,h)],F(8),truths=[center(exact)])
    # Two piece global queue (different maxima, including one-sided start states).
    check('global two-piece search',[P(cubic),P(tuple(vscale(x,F(3)) for x in cubic),1,2)],F(3))
    summary=dict(seed=960401,tests=len(results),accepted=sum(r['accepted'] for r in results),expectedRejections=sum(not r['accepted'] for r in results),
        maxAcceptedSplits=max(r['splits'] for r in results if r['accepted']),maxRandomSplits=max(r['splits'] for r in results if r['name'].startswith('random')),sqrtBracketChecks=check_rounding(),
        independentReference='exact rational Sturm isolation + interval Horner, SymPy '+sp.__version__,results=results)
    Path(__file__).with_name('prototype-result.json').write_text(json.dumps(summary,indent=2)+'\n')
    print(json.dumps({k:v for k,v in summary.items() if k!='results'},indent=2))
    for r in results:
        if not r['name'].startswith('random'):print(r)

if __name__=='__main__':main()
