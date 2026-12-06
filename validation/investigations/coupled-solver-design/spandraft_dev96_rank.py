import sympy as s, random
R=s.Rational;rng=random.Random(9603)
# independent FE energy matrix rank vs affine mechanism rows in each direction
n=4;xs=[R(0),R(1,3),R(5,4),R(2)];tested=stable=0
for sample in range(160):
 hinges={i for i in [1,2] if rng.randrange(2)}
 kinds=[rng.choice(['none','fixed','pin','roller','springW','springT','springWT','springRigidW']) for i in range(n)]
 for i in hinges:
  if kinds[i] in ['fixed','springT','springWT','springRigidW']:kinds[i]=rng.choice(['none','pin','roller','springW'])
 rigid=set();spr=set();ax=False
 for i,k in enumerate(kinds):
  if k in ['fixed','pin','roller']:rigid|={(i,0),(i,1)}
  if k=='fixed':rigid|={(i,2),(i,3)}
  if k in ['springW','springWT']:spr.add((i,1))
  if k in ['springT','springWT','springRigidW']:spr.add((i,3))
  if k=='springRigidW':rigid.add((i,1))
  ax|=k not in ['none','roller']
 ry=[];rz=[];cuts=[0]+sorted(hinges)+[n-1];b=len(cuts)-1
 for i in range(n):
  if (i,0) in rigid:ry.append([1,xs[i]])
  if (i,2) in rigid:ry.append([0,1])
  for j in range(b):
   if cuts[j]<=i<=cuts[j+1]:
    if (i,1) in rigid|spr:
     row=[0]*(2*b);row[2*j:2*j+2]=[1,xs[i]];rz.append(row)
    if (i,3) in rigid|spr:
     row=[0]*(2*b);row[2*j+1]=1;rz.append(row)
 for j,i in enumerate(cuts[1:-1]):
  row=[0]*(2*b);row[2*j:2*j+4]=[1,xs[i],-1,-xs[i]];rz.append(row)
 ranky=s.Matrix(ry).rank() if ry else 0;rankz=s.Matrix(rz).rank() if rz else 0
 expected=2-ranky+2*b-rankz
 extra={i:4*n+j for j,i in enumerate(sorted(hinges))};N=4*n+len(extra);A=s.zeros(N)
 for i in range(n-1):
  h=xs[i+1]-xs[i];G=s.Matrix([[12,6*h,-12,6*h],[6*h,4*h*h,-6*h,2*h*h],[-12,-6*h,12,-6*h],[6*h,2*h*h,-6*h,4*h*h]])/h**3
  K=s.Matrix([[3,1],[1,2]]) if i%2 else s.Matrix([[2,-1],[-1,4]])
  ids=lambda j:[4*i+j,4*i+2+j,4*(i+1)+j,extra[i+1] if j==1 and i+1 in hinges else 4*(i+1)+2+j]
  for j in range(2):
   for k in range(2):
    for a,x in enumerate(ids(j)):
     for c,y in enumerate(ids(k)):A[x,y]+=K[j,k]*G[a,c]
 for i,j in spr:A[4*i+j,4*i+j]+=5
 free=[i for i in range(N) if (i//4,i%4) not in rigid];red=A.extract(free,free);null=len(free)-red.rank()
 assert null==expected,(kinds,hinges,null,expected)
 tested+=1;stable+=int(null==0 and ax)
print(tested,'exact nullity comparisons PASS;',stable,'stable including axial;',tested-stable,'unstable')
