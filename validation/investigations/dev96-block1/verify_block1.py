#!/usr/bin/env python3
"""Independent exact reference for DEV-96 block 1. No product imports/dependencies.
Run python3 verify_block1.py > block1-reference.json. This verifies the reference,
not SpanDraft. The C# tests must independently compare the actual product to it.
"""
from fractions import Fraction as Q
from itertools import product
import json
from decimal import Decimal, localcontext

# axial restraint, vertical translation restraint (rigid OR positive spring),
# vertical slope restraint (rigid OR positive spring), name. Derived from the
# agreed mechanical contract, not StationModel or its new flags.
SUPPORTS = {
    'none': (0,0,0), 'fixed': (1,1,1), 'pinned': (1,1,0),
    'roller': (0,1,0), 'translationSpring': (1,1,0),
    'rotationSpring': (1,0,1), 'bothSprings': (1,1,1),
    'rigidTranslationRotationSpring': (1,1,1),
}

def rank(rows, n):
    a = [[Q(v) for v in r] for r in rows]; k=0
    for j in range(n):
        pivot = next((i for i in range(k,len(a)) if a[i][j]),None)
        if pivot is None: continue
        a[k],a[pivot]=a[pivot],a[k]
        v=a[k][j]; a[k]=[x/v for x in a[k]]
        for i in range(k+1,len(a)):
            v=a[i][j]; a[i]=[x-v*y for x,y in zip(a[i],a[k])]
        k+=1
    return k

def ranks(stations, hinges):
    n=2*(len(hinges)+1); v=[]; y=[]
    ends=(Q(0),*hinges,Q(2))
    for i,x in enumerate(hinges):
        r=[0]*n; r[2*i:2*i+4]=[1,x,-1,-x]; v.append(r)
    axial=False
    for x,s in stations:
        u,w,t=SUPPORTS[s]; axial|=bool(u)
        if w: y.append([1,x])
        if t: y.append([0,1])
        for i,(l,r) in enumerate(zip(ends,ends[1:])):
            if l<=x<=r:
                if w:
                    row=[0]*n; row[2*i:2*i+2]=[1,x]; v.append(row)
                if t:
                    row=[0]*n; row[2*i+1]=1; v.append(row)
    return axial,rank(v,n),n,rank(y,2)

def exhaustive():
    counts={'valid_station_patterns':0,'old_stable':0,'old_unstable':0,'disagreements':0}
    for positions in [(Q(0),Q(1),Q(2)),(Q(0),Q(1,2),Q(1),Q(3,2),Q(2))]:
        # Full 8^3 and 8^5 enumeration, hinge at x=1 when it has no slope restraint.
        for kinds in product(SUPPORTS,repeat=len(positions)):
            stations=list(zip(positions,kinds))
            for hinges in [(),(Q(1),)]:
                if hinges and SUPPORTS[kinds[positions.index(Q(1))]][2]: continue
                a,rv,n,ry=ranks(stations,hinges)
                old=a and rv==n; new=old and ry==2
                counts['valid_station_patterns']+=1
                counts['old_stable' if old else 'old_unstable']+=1
                if old!=new: counts['disagreements']+=1
    assert counts['disagreements']==0
    return counts

# Exact rational, single homogeneous beam: E=1, I1=1/2, I2=1/4,
# authoritative principal-axis direction (1,1). H=(EJ)^-1=[[3,1],[1,3]].
# Generalized forces/moments use product's documented [y,z] and [Mz,My] order.
# Direct integration of each concentrated force / couple's curvature, no
# product transfer matrix, solver, station flags or reference snapshot.
H=((Q(3),Q(1)),(Q(1),Q(3)))
def mat(v): return tuple(sum((H[i][j]*v[j] for j in range(2)),Q(0)) for i in range(2))
def add(a,b): return tuple(x+y for x,y in zip(a,b))
def mul(s,v): return tuple(s*x for x in v)

def field(x, forces, moments, side):
    w=psi=m=v=(Q(0),Q(0))
    for a,p in forces:
        t=min(x,a)
        w=add(w,mul(x*a*t-(x+a)*t*t/2+t**3/3,mat(p)))
        psi=add(psi,mul(a*t-t*t/2,mat(p)))
        if x<a or (x==a and side=='left'):
            m=add(m,mul(a-x,p)); v=add(v,mul(-1,p))
    for a,c in moments:
        t=min(x,a)
        w=add(w,mul(x*t-t*t/2,mat(c)))
        psi=add(psi,mul(t,mat(c)))
        if x<a or (x==a and side=='left'): m=add(m,c)
    return {'w_yz':w,'psi_yz':psi,'m_z_y':m,'v_yz':v}

def case(kind):
    a=Q(1,2); L=Q(1); f=(Q(0),Q(-4)); forces=[(L,f)]; moments=[]
    if kind=='translationSpring':
        # Unit-load coefficients at a: G(a,a)=a^3/3, G(a,L)=a^2(3L-a)/6.
        # wy(a)=0 eliminates Ry; Schur Hzz-Hzy^2/Hyy=8/3.
        k=Q(9); g=a**3/3; gL=a*a*(3*L-a)/6; hc=H[1][1]-H[1][0]**2/H[0][0]
        wz=hc*gL*f[1]/(1+k*hc*g); rz=-k*wz; ry=-(H[0][1]/H[0][0])*(rz+gL/g*f[1]); forces.append((a,(ry,rz)))
        reaction={'R_y':ry,'R_z':rz,'C_z':None,'C_y':None}
        p=field(a,forces,moments,'right'); assert p['w_yz'][0]==0 and p['w_yz'][1]*k==-rz
        assert (ry,rz)==(Q(5,3),Q(5))
        assert field(L,forces,moments,'left')['w_yz']==(Q(-7,24),Q(-163,72))
    else:
        k=Q(3,4); g=a; gL=L*a-a*a/2; hc=H[1][1]-H[1][0]**2/H[0][0]
        pz=hc*gL*f[1]/(1+k*hc*g); cy=-k*pz; cz=-(H[0][1]/H[0][0])*(cy+gL/g*f[1]); moments.append((a,(cz,cy)))
        reaction={'R_y':None,'R_z':None,'C_z':cz,'C_y':cy}
        p=field(a,forces,moments,'right'); assert p['psi_yz'][0]==0 and p['psi_yz'][1]*k==-cy
        assert (cz,cy)==(Q(1,2),Q(3,2))
        assert field(L,forces,moments,'left')['w_yz']==(Q(-5,24),Q(-17,8))
    root_r=tuple(-sum((p[j] for _,p in forces),Q(0)) for j in range(2))
    root_c=tuple(-sum((x*p[j] for x,p in forces),Q(0))-sum((c[j] for _,c in moments),Q(0)) for j in range(2))
    result={'case':kind,'spring_position':a,'spring_k':k,'external_force_z':f[1], 'root_reaction_yz':root_r,'root_reaction_mz_my':root_c,'spring_reaction':reaction,'fields':[]}
    for x in (Q(0),Q(1,4),a,Q(3,4),L):
        for side in (('left','right') if x==a else ('left',) if x==L else ('right',)):
            result['fields'].append({'x':x,'side':side,**field(x,forces,moments,side)})
    return result

def v_counterexample():
    with localcontext() as ctx:
        ctx.prec=105
        pi=Decimal('3.141592653589793238462643383279502884197169399375105820974944592307816406286208998628034825342117067982148086513')
        phi=Decimal.from_float(0.3); exact=pi/2-phi; rounded=Decimal.from_float(float(exact)); residual=rounded-exact
        # sin/cos series for tiny residual; J coupling near cardinal, magnitude.
        s=residual-residual**3/6+residual**5/120; c=1-residual**2/2+residual**4/24
        rho=Decimal(10)**8; off=abs((rho-1)*s*c); corr=off/(rho+off*off).sqrt(); limit=Decimal(2)**-46
        assert corr>limit
        return {'phi_binary64':0.3,'I1_over_I2':100000000,'rounded_radians':float(rounded),'residual_rad':str(residual),'normalized_coupling':str(corr),'limit':str(limit),'exact_installation':{'quarterTurns':1,'offsetRadians':-0.3}}

if __name__=='__main__':
    print(json.dumps({'scope':'Independent reference only; product not executed','rank':exhaustive(),'coupled_fixtures':[case('translationSpring'),case('rotationSpring')],'migration_counterexample':v_counterexample()},default=str,indent=2))
