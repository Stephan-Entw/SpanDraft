import sympy as S
import random
R=S.Rational
T=S.symbols('t')

def V(*x):return S.Matrix(x)
def zero(n=2):return S.zeros(n,1)
def mat(rows):return S.Matrix(rows)
def integrate(f,a,b):return S.integrate(f,(T,a,b))
def polyint(f,a,b):return f.applyfunc(lambda z:integrate(z,a,b))

def run(xs,Ks,q,P,C,rigid,springs,hinges):
    n=len(xs); u=S.Matrix(S.symbols('s:'+str(n*8))); st=[u[8*i:8*i+8,0] for i in range(n)]
    eq=[]; left=[]
    def trans(s,i,t):
        h=xs[i+1]-xs[i]; a,b=q[i]; Q0=V(0,a); Q1=V(0,(b-a)/h); B=Ks[i].inv()
        w,psi,m,v=[s[2*k:2*k+2,0] for k in range(4)]
        return S.Matrix.vstack(w+t*psi+B*(t*t*m/2+t**3*v/6+t**4*Q0/24+t**5*Q1/120),psi+B*(t*m+t*t*v/2+t**3*Q0/6+t**4*Q1/24),m+t*v+t*t*Q0/2+t**3*Q1/6,v+t*Q0+t*t*Q1/2)
    for i,s in enumerate(st):
        pre=trans(st[i-1],i-1,xs[i]-xs[i-1]) if i else zero(8);left.append(pre)
        for j in range(2):
            if i: eq.append(s[j]-pre[j]);
            if (i,j) in rigid:eq.append(s[j]);
            else:eq.append(s[6+j]-pre[6+j]+springs.get((i,j),0)*s[j]-P[i][j]);
            rel=i in hinges and j==1
            if i and not rel:eq.append(s[2+j]-pre[2+j]);
            if rel:eq.append(s[4+j]);
            if (i,2+j) in rigid:eq.append(s[2+j]);
            else:eq.append(s[4+j]-pre[4+j]-springs.get((i,2+j),0)*s[2+j]+C[i][j]);
        if i==n-1:eq.extend(s[4:8,0]);
    assert len(eq)==8*n,(len(eq),8*n)
    A,b=S.linear_eq_to_matrix(eq,list(u)); assert A.det()!=0
    sol=A.inv()*b; sv=[sol[8*i:8*i+8,0] for i in range(n)]
    # FE independently assemble using cubic polynomials, split only left slope z at hinges.
    extra={i:4*n+j for j,i in enumerate(sorted(hinges))}; N=4*n+len(extra); H=S.zeros(N); f=zero(N); physical= S.zeros(N); elems=[]
    def dofs(i,j):return [4*i+j,4*i+2+j,4*(i+1)+j,extra[i+1] if j==1 and i+1 in hinges else 4*(i+1)+2+j]
    for i,K in enumerate(Ks):
        h=xs[i+1]-xs[i]; t=T/h
        ns=[1-3*t*t+2*t**3,h*(t-2*t*t+t**3),3*t*t-2*t**3,h*(-t*t+t**3)]
        dd=[S.diff(a,T,2) for a in ns]; G=mat([[integrate(a*b,0,h) for b in dd] for a in dd]);
        for j in range(2):
            ix=dofs(i,j)
            if j==1:
                for a,idx in enumerate(ix):f[idx]+=integrate(ns[a]*(q[i][0]+(q[i][1]-q[i][0])*T/h),0,h)
            for k in range(2):
                iy=dofs(i,k)
                for a,x in enumerate(ix):
                    for b,y in enumerate(iy):H[x,y]+=K[j,k]*G[a,b]
        elems.append(ns)
    for i in range(n):
        for j in range(2):f[4*i+j]+=P[i][j];f[4*i+2+j]+=C[i][j]
    for (i,j),k in springs.items():H[4*i+j,4*i+j]+=k
    fixed={4*i+j for i,j in rigid}; free=[i for i in range(N) if i not in fixed]; d=zero(N)
    for ix,a in zip(free,H.extract(free,free).inv()*f.extract(free,[0])):d[ix]=a
    res=H*d-f
    # Full exact interior recovery: Hermite + particular polynomial with zero endpoint values/slopes.
    comparisons=0
    for i,K in enumerate(Ks):
        h=xs[i+1]-xs[i];ns=elems[i];part=K.inv()*V(0,q[i][0]*T**4/24+(q[i][1]-q[i][0])*T**5/(120*h));
        poly=[]
        for j in range(2):
            g=part[j];pg=[g.subs(T,0),S.diff(g,T).subs(T,0),g.subs(T,h),S.diff(g,T).subs(T,h)];
            poly.append(S.expand(g+sum(Ni*(d[idx]-gi) for Ni,idx,gi in zip(ns,dofs(i,j),pg))))
        w=V(*poly); psi=w.diff(T);m=K*psi.diff(T);v=m.diff(T)
        for t in (0,h/3,h/2,h):
            val=S.Matrix.vstack(w,psi,m,v).subs(T,t);assert val==trans(sv[i],i,t),(i,t,val,trans(sv[i],i,t));comparisons+=8
    for i,s in enumerate(sv):
        pre=trans(sv[i-1],i-1,xs[i]-xs[i-1]) if i else zero(8)
        for j in range(2):
            rr=s[6+j]-pre[6+j]-P[i][j];cc=pre[4+j]-s[4+j]-C[i][j]
            for k,reac in [(j,rr),(j+2,cc)]:
                expected=res[4*i+k] if (i,k) in rigid else -springs.get((i,k),0)*d[4*i+k]
                assert reac==expected,(i,k,reac,expected);comparisons+=1
    return comparisons, A.shape[0]

rng=random.Random(9602);checks=0
# Eight explicit topology cases with same three segments; every case has stable y and z.
fixed=lambda i:{(i,j) for j in range(4)}
pin=lambda i:{(i,j) for j in range(2)}
cases=[(fixed(0),{},set()),(fixed(0)|fixed(3),{},set()),(pin(0)|pin(3),{},set()),(fixed(0),{(3,1):R(3),(3,3):R(5)},set()),(fixed(0)|pin(3),{}, {1}), (fixed(0),{(3,1):R(3)}, {1}), (pin(0)|pin(3),{(2,1):R(4)}, {1}), (fixed(0)|{(3,1)},{(3,3):R(5)},set())]
for j,(rigid,springs,hinges) in enumerate(cases):
    xs=[R(0),R(1,3),R(5,4),R(2)];Ks=[]
    for k in range(3):
        a,b=R(rng.randint(1,8)),R(rng.randint(1,8));p=R(rng.choice([-1,1]),2);Ks.append(mat([[a,p],[p,b]]))
    q=[(R(rng.randint(-6,6)),R(rng.randint(-6,6))) for _ in Ks];P=[V(0,R(rng.randint(-3,3))) for x in xs];C=[V(0,0 if i in hinges else R(rng.randint(-3,3))) for i in range(len(xs))]
    c,n=run(xs,Ks,q,P,C,rigid,springs,hinges);checks+=c;print(j+1,c,n, 'PASS',flush=True)
print('TOTAL',checks,flush=True)
