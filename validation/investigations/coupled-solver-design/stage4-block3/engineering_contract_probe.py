#!/usr/bin/env python3
"""Independent exact-rational contract probe; no C# or beam solver dependencies."""
import json, math, random, struct
from fractions import Fraction as F
from pathlib import Path

MAX_BITS = 0x7fefffffffffffff

def bits(x): return struct.unpack('>Q', struct.pack('>d', x))[0]
def dbl(n): return struct.unpack('>d', struct.pack('>Q', n))[0]
MAX = dbl(MAX_BITS)
EPS = dbl(1)

def candidate_floor(q):
    # Intended implementation: one RN conversion and exact bit correction.
    if q >= F(MAX): return MAX
    v = float(q)
    if F(v) > q: v = dbl(bits(v)-1)
    return v

def oracle_floor(q):
    # Independent exhaustive bisection on ordered positive finite bits.
    a,b=0,MAX_BITS
    while a<b:
        m=(a+b+1)//2
        if F(dbl(m))<=q: a=m
        else: b=m-1
    return dbl(a)

def safety(r,u): return math.inf if u==0 else candidate_floor(F(r)/F(u))

def magnitude(tension, compression):
    lt,ut=map(F,tension); lc,uc=map(F,compression)
    assert lt<=ut and lc<=uc
    lo=max(F(0),lt,-uc); hi=max(F(0),ut,-lc)
    assert lo<=hi
    return lo,hi

def governing(items):
    # smallest exact ratio, stable index; zero upper stress means infinity
    return min(range(len(items)),key=lambda i:(items[i][1]==0, F(items[i][0])/F(items[i][1]) if items[i][1] else F(0),i))

def compare_cross(items):
    best=0
    for i,(r,u) in enumerate(items[1:],1):
        rb,ub=items[best]
        if u>0 and (ub==0 or F(r)*F(ub)<F(rb)*F(u)): best=i
    return best

def main():
    rng=random.Random(960403)
    pairs=[('1/10',1.,10.),('underflow',EPS,MAX),('half subnormal',EPS,2.),('subnormal midpoint',3*EPS,2.),('overflow',MAX,EPS),('exact max',MAX,1.),('just below 1',1.,math.nextafter(1.,math.inf)),('ordinary',235e6,110e6)]
    examples=[]
    def check(r,u):
        q=F(r)/F(u); v=candidate_floor(q); expected=oracle_floor(q)
        assert bits(v)==bits(expected) and F(v)<=q
        assert bits(v)==MAX_BITS or F(dbl(bits(v)+1))>q
        return v
    for name,r,u in pairs:
        v=check(r,u);examples.append({'case':name,'strength_hex':r.hex(),'upper_stress_hex':u.hex(),'lower_safety_hex':v.hex()})
    for _ in range(2048):
        r,u=(dbl(rng.randrange(1,MAX_BITS+1)) for _ in range(2));check(r,u)
    assert math.isinf(safety(235e6,0.))
    # Four signed interval cases, including all-tension and all-compression.
    interval_cases=[('zero',(0,0),(0,0),(0,0)),('uncertain zero',(-21,32),(-32,21),(0,32)),('compression governs',(20,30),(-80,-70),(70,80)),('tension governs',(80,90),(-40,-30),(80,90)),('all tensile',(4,5),(1,2),(4,5)),('all compressive',(-2,-1),(-5,-4),(4,5))]
    for _,t,c,e in interval_cases: assert magnitude(t,c)==e
    # Verify max of signed extrema encloses all consistent exact extrema in boxes.
    for _ in range(2048):
        a,b=sorted((rng.randint(-1000,1000),rng.randint(-1000,1000)))
        lc,uc=a-rng.randrange(100),a+rng.randrange(100)
        lt,ut=b-rng.randrange(100),b+rng.randrange(100)
        lo,hi=magnitude((lt,ut),(lc,uc)); assert lo<=max(abs(a),abs(b))<=hi
    groups=[[(1.,1.),(1.,math.nextafter(1.,math.inf))],[(235.,32.),(355.,0.)],[(1.,0.),(1.,0.)],[(235.,50.),(355.,100.)],[(MAX,EPS),(MAX,2*EPS)],[(EPS,MAX),(EPS,MAX/2)],[(1.,2.),(2.,4.)]]
    for _ in range(512):
        groups.append([(dbl(rng.randrange(1,MAX_BITS+1)),0. if rng.randrange(8)==0 else dbl(rng.randrange(1,MAX_BITS+1))) for _ in range(5)])
    for g in groups: assert governing(g)==compare_cross(g)
    assert governing(groups[0])==1 # legacy relative tie would keep segment 0
    assert governing(groups[4])==1 and safety(*groups[4][0])==safety(*groups[4][1])==MAX
    assert governing(groups[5])==0 and safety(*groups[5][0])==safety(*groups[5][1])==0
    result={'status':'PASS','baseline':'7d2a7275c11d97dd32dcaaa6126f535f7d2d2791','directed_division_checks':len(pairs)+2048,'zero_stress_checks':1,'signed_interval_checks':len(interval_cases)+2048,'governing_selection_checks':len(groups),'examples':examples,'scope':'pure arithmetic contract; no C# implementation, solve, geometry or CI validation'}
    out=Path(__file__).with_name('prototype-result.json');out.write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result,indent=2))
if __name__=='__main__': main()
