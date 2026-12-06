import sympy as S,random
R=S.Rational;rng=random.Random(9604);n=0
for k in range(80):
 J=S.Matrix([[R(2),R(rng.choice([-1,1]),2)],[R(rng.choice([-1,1]),2),R(3)]])
 # ensure symmetric
 J[1,0]=J[0,1];C=J.inv();q0=R(rng.randint(-9,9));g=R(rng.randint(-9,9));p=R(rng.randint(-9,9));m=R(rng.randint(-9,9));a=R(1,3);b=R(4,5);h=R(3,2)
 w,ps,M,v=[S.Matrix([R(rng.randint(-10,10)),R(rng.randint(-10,10))]) for j in range(4)]
 def trans(state,t,origin):
  w,ps,M,v=state;Q=S.Matrix([0,q0+g*origin]);G=S.Matrix([0,g]);return (w+t*ps+C*(t*t*M/2+t**3*v/6+Q*t**4/24+G*t**5/120),ps+C*(t*M+t*t*v/2+Q*t**3/6+G*t**4/24),M+t*v+Q*t*t/2+G*t**3/6,v+Q*t+G*t*t/2)
 state0=(w,ps,M,v);s1=trans(state0,a,0);s1=(s1[0],s1[1],s1[2],s1[3]+S.Matrix([0,p]));s2=trans(s1,b-a,a);s2=(s2[0],s2[1],s2[2]-S.Matrix([0,m]),s2[3]);s3=trans(s2,h-b,b)
 w0,ps0,M0,v0=trans(state0,h,0);P=S.Matrix([0,p]);D=S.Matrix([0,m]);direct=(w0+C*(P*(h-a)**3/6-D*(h-b)**2/2),ps0+C*(P*(h-a)**2/2-D*(h-b)),M0+P*(h-a)-D,v0+P)
 assert s3==direct;n+=8
print('80 convolution/composition comparisons:',n,'components PASS')
