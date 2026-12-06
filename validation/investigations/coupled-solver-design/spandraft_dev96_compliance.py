from fractions import Fraction as F
import math,random,struct
r=random.Random(9605)
U=F(1,2**53);L=F(1,2**1022);MX=F(float.fromhex('0x1.fffffffffffffp+1023'))
def rnd_pos():
 b=r.randrange(1,0x7ff0000000000000);return struct.unpack('>d',b.to_bytes(8,'big'))[0]
def pow2(k): return F(2)**k
def exp2(v):
 k=v.numerator.bit_length()-v.denominator.bit_length();return k-(v<pow2(k))
exact=coeffs=0;outside=0;maxu=F(0);mixed=0;examples=[]
for i in range(1200):
 a,b=sorted([rnd_pos(),rnd_pos()],reverse=True);E=rnd_pos();q=r.uniform(-math.pi,math.pi);dy,dz=math.cos(q),math.sin(q)
 if i%4==0:dy,dz=1.,math.ldexp(1.,-r.randint(1,1074))
 if i%7==0:dy,dz=0.,-1.
 if i%11==0:a,b=1.,1e-40
 A,B,e,y,z=map(F,[a,b,E,dy,dz]);k1,k2=e*A,e*B;n=y*y+z*z;scale=pow2(exp2(k1))
 direct=[scale*(y*y*k1+z*z*k2)/(n*k1*k2),scale*y*z*(k1-k2)/(n*k1*k2),scale*(z*z*k1+y*y*k2)/(n*k1*k2)]
 j00=e*(B*y*y+A*z*z)/n;j01=e*(B-A)*y*z/n;j11=e*(B*z*z+A*y*y)/n;det=j00*j11-j01*j01
 assert det==k1*k2
 assert direct==[scale*j11/det,-scale*j01/det,scale*j00/det]
 exact+=3
 for v in direct:
  if not v: continue
  if not L<abs(v)<=MX:outside+=1;continue
  q=float(v);assert math.isfinite(q) and abs(q)>=float(L)
  err=abs(F(q)-v)/abs(v);assert err<=U
  maxu=max(maxu,err/U);coeffs+=1
 if L<=k1<=MX and L<=k2<=MX: mixed+=1
print('Exact normalized compliance coefficients vs exact stiffness inversion:',exact,'PASS')
print('Normal coefficients:',coeffs,'relative error <= u, max error/u',float(maxu),'; outside chosen coefficient range:',outside)
print('Principal products both in normal finite range:',mixed,'of 1200 (intentionally extreme independent inputs)')
# Determinant of rounded stiffness projection in the actual small-angle deterministic fixture
I1=1.;I2=1e-40;d=math.nextafter(2.**-27,0.);c=1.;N=c*c+d*d;delta=I1-I2
iz=I2+d*(d*delta)/N;iy=I1-d*(d*delta)/N;p=-c*(d*delta)/N
print('Deterministic fixture rounded J det:',F(iz)*F(iy)-F(p)**2,' exact:',F(I1)*F(I2))
