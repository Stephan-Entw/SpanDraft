"""Independent Stage 2 review follow-up; no production code or solver proof."""
from fractions import Fraction as F
import math
import sympy as s

U = F(1, 2**53)
TAU = F(1, 10**8)
EPS = F(1, 2**1074)
LAM = F(1, 2**1022)

def rat(x):
    return s.Rational(F(x))

def rounded(m):
    return m.applyfunc(lambda x: rat(float(x)))

def fixed_fixed(rho, dy, dz):
    # Stored Binary64 directions, not idealized rational trigonometric pairs.
    y, z = rat(dy), rat(dz)
    n = y*y + z*z
    # E=I2=L=1; qz=-1, fixed at both ends. Normalize by exact 2^k.
    k = rho.bit_length() - 1
    H = s.Matrix([[y*y*rho+z*z, (rho-1)*y*z],
                  [(rho-1)*y*z, z*z*rho+y*y]]) * 2**k/(n*rho)
    # Reduced unknowns [Mz(0+), My(0+), Vy(0+), Vz(0+)], normalized.
    # m and v have scale 1; only the four right end kinematic equations remain.
    Astar = (H.row_join(H/2)).col_join((H/2).row_join(H/6))
    bstar = (H[:,1]/6).col_join(H[:,1]/24)
    xstar = Astar.inv()*bstar
    assert xstar == s.Matrix([0, -s.Rational(1,12), 0, s.Rational(1,2)])
    A = rounded(Astar)
    # A radius of u*abs(A) is contained in the existing one-round
    # computed-value bound gamma1/(1-gamma1)*abs(A) (outward rounded).
    # Center around *actual rounded entries*. Hold b at its exact value,
    # known to be included by any sound RHS enclosure. No RHS error needed.
    # Give exact entries zero uncertainty, even if the implementation
    # would assign a conservative count of one.
    D = s.Matrix(4,4,lambda i,j: abs(A[i,j])*rat(U) if A[i,j]!=Astar[i,j] else 0)
    inv = A.inv()
    x = inv*bstar
    # Pick a deterministic sign pattern from the sensitivity of Vy(0+).
    delta = s.Matrix(4,4,lambda i,j: -s.sign(inv[2,i]*x[j])*D[i,j])
    plus, minus = A+delta, A-delta
    assert all(abs(v-a)<=d for v,a,d in zip(plus,A,D))
    assert all(abs(v-a)<=d for v,a,d in zip(minus,A,D))
    xp, xm = plus.inv()*bstar, minus.inv()*bstar
    # For any candidate and symmetric scalar error radius covering both
    # witness solutions, radius >= half their separation. Exact S_V,y=1.
    lower = abs(xp[2]-xm[2])/2
    ratio = lower/rat(TAU)
    print(f'rho={rho:g}, d=({dy},{dz}), matrix-only half-width / (tau*S_V,y) = {float(ratio):.12g}')
    return ratio

for rho in (10**5,10**6,10**7,10**8):
    ratio = fixed_fixed(rho,.6,.8)
assert ratio > s.Rational(2387,1000)
assert fixed_fixed(10**8,.8,.6)>1

# F5: normal direction and subnormal principal moments; projected Iyz=0
# does NOT imply a subnormal direction. Exact tensor is still coupled.
y,z = F(math.cos(.3)), F(math.sin(.3))
a,b = 2*EPS, EPS
n = y*y+z*z
p = -(a-b)*y*z/n
iz = (b*y*y+a*z*z)/n
iy = (b*z*z+a*y*y)/n
assert abs(y)>=LAM and abs(z)>=LAM
assert p*p * (2**92-1)>a*b
assert float(p)==0
E = F(2**1000)
assert E*b==F(1,2**74) and E*a==F(1,2**73)
# Normalized compliance K* H with K*=E*a=2^-73; inverse of EJ.
cs = [E*a*v/(E*a*b) for v in (iy,-p,iz)]
assert all(LAM < abs(c) < F(float.fromhex('0x1.fffffffffffffp1023')) for c in cs)
print('normal d, subnormal I1/I2: projected Iyz=0, normalized coupling correlation=', math.sqrt(float(p*p/(iy*iz))), ', normalized H=', [float(c) for c in cs])

# F2: a representable interior t, not 1/3 (which is not Binary64).
# H=1/2; endpoints t=0,1 produce exact t^2 H/2, but nextafter(1,0) does not.
t=F(math.nextafter(1.,0.))
c=t*t/4
err=abs(F(float(c))-c)
assert err==F(1,2**108)
print('F2 interior t=BitDecrement(1), exact coefficient rounding error =', err)

# Focused M21-M23 gate counterexamples, isolated scale inputs, not beam solutions.
B=F(5,10**9)
assert TAU/100 < B <= TAU
B=F(5,10**8)
assert TAU < B <= 100*TAU
nearest=float(TAU)
assert F(math.nextafter(nearest,0.)) <= TAU < F(nearest)
print('M21-M23 isolated gate witnesses PASS; D=1 for ThresholdDown')

# N1: emulate the existing full Check at D=1, exponent=0. Each positive
# normal addition of lambda rounds outward by one ULP here; scaling is exact.
# This is a separate arithmetic witness, not a C# execution.
a = nearest
expected = [(False, False), (False, False), (False, True), (True, True)]
for i, decisions in enumerate(expected):
    b = math.nextafter(math.nextafter(a + float(LAM), math.inf) + float(LAM), math.inf)
    actual = (F(b) <= TAU, b <= nearest)
    assert actual == decisions
    print(f'N1: input r-{i} ULP: correct={actual[0]}, RN mutant={actual[1]}')
    a = math.nextafter(a, 0.)

# N2: both SI principal stiffnesses normal; common normalization cannot
# represent the weak principal stiffness. Classification remains mandatory
# even though both correct and mutated solvers may fail the shared range gate.
a, b = F(2)**1023, F(2)**-1000
y, z = F(1), F(2)**-1023
n = y*y + z*z
assert a >= LAM and b >= LAM
assert (y*z*(a-b))**2 * (2**92-1) > n*n*a*b
assert b/a == F(2)**-2023 and float(b/a) == 0.
hyy = (a*y*y+b*z*z)/(n*b)
assert hyy > F(float.fromhex('0x1.fffffffffffffp1023'))
print('N2: coupled, both SI stiffnesses normal, normalized weak stiffness rounds to zero; Hyy outside finite range')
