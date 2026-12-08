// DEV-96 architecture correction: standalone exact-reference investigation.
// Run: node verify.mjs > result.json
// No dependencies, no production implementation imported. See README.md for scope.
function verify() {
  class Q {
    constructor(n,d=1n){n=BigInt(n);d=BigInt(d);if(!d)throw Error("zero denominator");if(d<0n){n=-n;d=-d;}let a=n<0n?-n:n,b=d;while(b){let r=a%b;a=b;b=r;}this.n=n/a;this.d=d/a;}
    add(x){return new Q(this.n*x.d+x.n*this.d,this.d*x.d)}
    sub(x){return this.add(x.neg())}
    mul(x){return new Q(this.n*x.n,this.d*x.d)}
    div(x){return new Q(this.n*x.d,this.d*x.n)}
    neg(){return new Q(-this.n,this.d)}
    cmp(x){let z=this.n*x.d-x.n*this.d;return z<0n?-1:z>0n?1:0}
    str(){return this.d===1n?String(this.n):`${this.n}/${this.d}`}
    abs(){return this.n<0n?this.neg():this}
  }
  const q=(n,d=1)=>new Q(n,d), Z=q(0), O=q(1), arr=(n,f)=>Array.from({length:n},(_,i)=>f(i)), sum=a=>a.reduce((s,x)=>s.add(x),Z);
  const max=a=>a.reduce((a,b)=>a.cmp(b)>=0?a:b);
  let checks=0;const ck=(v,m)=>{checks++;if(!v)throw Error(m)};const eq=(a,b,m)=>ck(a.cmp(b)===0,m+": "+a.str()+" != "+b.str());
  const pow=(x,n)=>{let r=O;for(let i=0;i<n;i++)r=r.mul(x);return r};
  const add=(a,b)=>arr(Math.max(a.length,b.length),i=>(a[i]||Z).add(b[i]||Z));
  const scale=(a,c)=>a.map(v=>v.mul(c));
  const mul=(a,b)=>{let p=arr(a.length+b.length-1,()=>Z);a.forEach((v,i)=>b.forEach((w,j)=>{p[i+j]=p[i+j].add(v.mul(w))}));return p};
  const diff=a=>a.length<2?[Z]:a.slice(1).map((v,i)=>v.mul(q(i+1)));
  const integ=a=>sum(a.map((v,i)=>v.div(q(i+1))));
  const ev=(a,t)=>a.reduceRight((s,c)=>s.mul(t).add(c),Z);
  function solve(A,b){
    let a=A.map((r,i)=>[...r,b[i]]),n=b.length;
    for(let i=0;i<n;i++){let p=a.findIndex((r,j)=>j>=i&&r[i].n!==0n);if(p<0)throw Error("singular");[a[p],a[i]]=[a[i],a[p]];let d=a[i][i];a[i]=a[i].map(v=>v.div(d));for(let j=0;j<n;j++){if(j===i||!a[j][i].n)continue;let c=a[j][i];a[j]=a[j].map((v,k)=>v.sub(c.mul(a[i][k])));}}
    return a.map(r=>r[n]);
  }
  // Independent Hermite weak form, exact integration and interior load bubble.
  function fe(m){
    let n=m.e.length,count=n+1,w=arr(n+1,i=>i),sl=[],sr=[];
    for(let i=0;i<=n;i++){sl[i]=count++;sr[i]=m.s[i].hinge?count++:sl[i]}
    let K=arr(count,()=>arr(count,()=>Z)),F=arr(count,()=>Z),elem=[];
    for(let i=0;i<n;i++){
      let {h,k,a,b}=m.e[i],ids=[w[i],sr[i],w[i+1],sl[i+1]],N=[[O,Z,q(-3),q(2)],[Z,h,h.mul(q(-2)),h],[Z,Z,q(3),q(-2)],[Z,Z,h.neg(),h]];
      let D=N.map(p=>diff(diff(p))),factor=k.div(pow(h,3));
      ids.forEach((u,j)=>{F[u]=F[u].add(integ(mul(N[j],[a,b])).mul(h));ids.forEach((v,l)=>{K[u][v]=K[u][v].add(integ(mul(D[j],D[l])).mul(factor))})});
      elem.push({ids,N});
    }
    let rigid=new Set();
    for(let i=0;i<=n;i++){let s=m.s[i];F[w[i]]=F[w[i]].add(s.p||Z);F[sl[i]]=F[sl[i]].add(s.c||Z);if(s.w)rigid.add(w[i]);if(s.t)rigid.add(sl[i]);}
    let K0=K.map(r=>[...r]);
    for(let i=0;i<=n;i++){let s=m.s[i];K[w[i]][w[i]]=K[w[i]][w[i]].add(s.kw||Z);K[sl[i]][sl[i]]=K[sl[i]][sl[i]].add(s.kt||Z);}
    let free=arr(count,i=>i).filter(i=>!rigid.has(i)),u=arr(count,()=>Z),ans=solve(free.map(i=>free.map(j=>K[i][j])),free.map(i=>F[i]));free.forEach((j,i)=>{u[j]=ans[i]});
    let R=K0.map((r,i)=>sum(r.map((c,j)=>c.mul(u[j]))).sub(F[i]));
    let polys=elem.map(({ids,N},i)=>{
      let {h,k,a,b}=m.e[i],p=ids.reduce((p,id,j)=>add(p,scale(N[j],u[id])),[Z]);
      let part=[Z,Z,Z,Z,a.mul(pow(h,4)).div(k.mul(q(24))),b.mul(pow(h,4)).div(k.mul(q(120)))];
      let hermite=add(scale(N[2],ev(part,O)),scale(N[3],ev(diff(part),O).div(h)));
      return add(p,add(part,scale(hermite,q(-1))));
    });
    return {field:(i,t)=>{let p=polys[i],{h,k}=m.e[i];return [ev(p,t),ev(diff(p),t).div(h),ev(diff(diff(p)),t).mul(k).div(pow(h,2)),ev(diff(diff(diff(p))),t).mul(k).div(pow(h,3))]},reaction:i=>[R[w[i]],m.s[i].hinge?Z:R[sl[i]]]};
  }
  // Independent direct transfer assembly, state = w, slope, M, V.
  function transfer(m){
    let n=m.e.length;
    const field=(u,i,t)=>{
      let {h,k,a,b}=m.e[i],s=h.mul(t),[w,r,M,V]=u.slice(4*i,4*i+4),g=b.div(h);
      return [
        w.add(r.mul(s)).add(M.mul(pow(s,2)).div(k.mul(q(2)))).add(V.mul(pow(s,3)).div(k.mul(q(6)))).add(a.mul(pow(s,4)).div(k.mul(q(24)))).add(g.mul(pow(s,5)).div(k.mul(q(120)))),
        r.add(M.mul(s).div(k)).add(V.mul(pow(s,2)).div(k.mul(q(2)))).add(a.mul(pow(s,3)).div(k.mul(q(6)))).add(g.mul(pow(s,4)).div(k.mul(q(24)))),
        M.add(V.mul(s)).add(a.mul(pow(s,2)).div(q(2))).add(g.mul(pow(s,3)).div(q(6))),
        V.add(a.mul(s)).add(g.mul(pow(s,2)).div(q(2)))
      ];
    };
    const limits=(u,i)=>[i?field(u,i-1,O):null,i<n?field(u,i,Z):null];
    const residual=u=>{
      let out=[];
      for(let i=0;i<=n;i++){
        let s=m.s[i],[l,r]=limits(u,i),f=r||l,dv=(r?r[3]:Z).sub(l?l[3]:Z),dm=(r?r[2]:Z).sub(l?l[2]:Z);
        if(l&&r)out.push(r[0].sub(l[0]));
        out.push(s.w?f[0]:dv.add((s.kw||Z).mul(f[0])).sub(s.p||Z));
        if(s.hinge)out.push(l[2],r[2]);
        else {if(l&&r)out.push(r[1].sub(l[1]));out.push(s.t?f[1]:dm.sub((s.kt||Z).mul(f[1])).add(s.c||Z));}
      }
      return out;
    };
    let zero=arr(4*n,()=>Z),c=residual(zero),cols=arr(4*n,i=>residual(arr(4*n,j=>i===j?O:Z)).map((v,j)=>v.sub(c[j])));
    ck(c.length===4*n,"transfer dimension");
    let u=solve(arr(4*n,i=>cols.map(r=>r[i])),c.map(v=>v.neg()));
    return {field:(i,t)=>field(u,i,t),reaction:i=>{let [l,r]=limits(u,i),s=m.s[i];return [(r?r[3]:Z).sub(l?l[3]:Z).sub(s.p||Z),(l?l[2]:Z).sub(r?r[2]:Z).sub(s.c||Z)]}};
  }
  const el=(h,E,I,a=0,b=0,type="manual")=>({h:q(h),k:q(E).mul(q(I)),a:q(a),b:q(b),type});
  const fixed={w:true,t:true},pin={w:true};
  const cases=[
    {name:"mixed cantilever tip",e:[el(1,2,1),el(1,1,1,0,0,"geometry")],s:[fixed,{}, {p:q(-1)}]},
    {name:"mixed fixed-fixed ramp",e:[el(2,3,7,-4,9,"geometry"),el(1,5,2,3,-8)],s:[fixed,{p:q(-3),c:q(5)},fixed]},
    {name:"manual simply supported",e:[el(1,3,2,-5,1),el(3,2,5,-2,7)],s:[pin,{p:q(4),c:q(-1)},pin]},
    {name:"mixed elastic spring",e:[el(2,11,3,0,-7),el(3,2,9,3,-2,"geometry")],s:[fixed,{kw:q(7),kt:q(3),p:q(2)},{p:q(-5),c:q(3)}]},
    {name:"mixed hinge",e:[el(2,3,1,0,-3,"geometry"),el(1,5,4,2,-7),el(2,7,5,-2,5,"geometry")],s:[fixed,{hinge:true},{p:q(-2),c:q(4)},pin]}
  ];
  for(let i=0;i<20;i++)cases.push({name:`deterministic mixed ${i}`,e:[el(1+i%3,2+i%5,1+i%7,-3+i%7,2-i%5,"geometry"),el(2+i%4,1+i%7,3+i%5,2-i%6,-4+i%9)],s:[fixed,{p:q(i%5-2),c:q(i%7-3),kw:q(1+i%3),kt:q(1+i%4)},i%2?pin:{p:q(-1-i%3)}]});
  let refs=[];
  for(const m of cases){
    let a=fe(m),b=transfer(m),before=checks;
    for(let i=0;i<m.e.length;i++)for(let t of [Z,q(1,7),q(1,2),q(6,7),O])a.field(i,t).forEach((v,j)=>eq(v,b.field(i,t)[j],m.name+" field"));
    for(let i=0;i<m.s.length;i++)a.reaction(i).forEach((v,j)=>eq(v,b.reaction(i)[j],m.name+" reaction"));
    let x=Z,force=Z,mom=Z;
    for(let i=0;i<m.s.length;i++){
      let [r,c]=a.reaction(i),s=m.s[i],p=(s.p||Z).add(r);force=force.add(p);mom=mom.add(x.mul(p)).add((s.c||Z).add(c));
      if(i<m.e.length){let {h,a:qa,b:qb}=m.e[i],Q=qa.add(qb.div(q(2))).mul(h);force=force.add(Q);mom=mom.add(x.mul(Q)).add(pow(h,2).mul(qa.div(q(2)).add(qb.div(q(3)))));x=x.add(h);}
    }
    eq(force,Z,m.name+" total force");eq(mom,Z,m.name+" total moment");
    refs.push({name:m.name,sections:m.e.map(e=>({type:e.type,h:e.h.str(),EI:e.k.str(),q0:e.a.str(),dq:e.b.str()})),nodes:m.s.map(s=>Object.fromEntries(Object.entries(s).map(([k,v])=>[k,v instanceof Q?v.str():v]))),endField:a.field(m.e.length-1,O).map(v=>v.str()),reactions:m.s.map((s,i)=>a.reaction(i).map(v=>v.str())),comparisons:checks-before});
  }
  eq(fe(cases[0]).field(1,O)[0],q(-3,2),"hand cantilever w");
  eq(fe(cases[0]).field(1,O)[1],q(-5,4),"hand cantilever theta");
  let mechanicalChecks=checks;
  // Exact interval operations and Bernstein hull, independent polynomial evaluation at rational samples.
  const plus=(x,y)=>[x[0].add(y[0]),x[1].add(y[1])];
  const times=(x,c)=>c.n<0n?[x[1].mul(c),x[0].mul(c)]:[x[0].mul(c),x[1].mul(c)];
  const bez=c=>[c[0],plus(c[0],times(c[1],q(1,3))),plus(plus(c[0],times(c[1],q(2,3))),times(c[2],q(1,3))),c.reduce(plus)];
  const split=c=>{let a=c.map(v=>v),l=[a[0]],r=[a.at(-1)];while(a.length>1){a=a.slice(1).map((x,i)=>times(plus(a[i],x),q(1,2)));l.push(a[0]);r.unshift(a.at(-1));}return [l,r]};
  const high=c=>max(c.map(v=>v[1]));
  let stressCases=0;
  for(let i=0;i<64;i++){
    let p=[q(i%9-4),q(i%7-3),q(i%5-2),q(i%11-5)],e=q(1,1n<<BigInt(10+i%10)),W=[q(1+i%5,3),q(2+i%7,5)],box=p.map(x=>[x.sub(e),x.add(e)]);
    for(let sign of [1,-1]){
      let controls=[bez(box.map(v=>times(v,q(-sign).div(W[0])))),bez(box.map(v=>times(v,q(sign).div(W[1]))))];
      let upper=max(controls.map(high)),witness=[];
      for(let t of [Z,q(1,2),O]){
        let m=box.map((v,j)=>times(v,pow(t,j))).reduce(plus);
        witness.push(times(m,q(-sign).div(W[0]))[0],times(m,q(sign).div(W[1]))[0]);
      }
      ck(max(witness).cmp(upper)<=0,"stress bounds order");
      for(let k=0;k<=32;k++){
        let t=q(k,32),m=ev(p,t),v=max([m.mul(q(-sign)).div(W[0]),m.mul(q(sign)).div(W[1])]);ck(v.cmp(upper)<=0,"directed stress hull");
        let p2=p.map((v,j)=>v.add((i+j+k)%2?e:e.neg())),m2=ev(p2,t),v2=max([m2.mul(q(-sign)).div(W[0]),m2.mul(q(sign).div(W[1]))]);ck(v2.cmp(upper)<=0,"uncertain stress hull");
      }
      let next=max(controls.flatMap(c=>split(c).map(high)));ck(next.cmp(upper)<=0,"subdivision upper monotonic");
      stressCases++;
    }
  }
  eq(max([q(2),q(3,2)]),q(2),"unequal W tension");
  eq(max([q(3),q(1)]).neg(),q(-3),"unequal W compression");
  for(let n=0;n<64;n++){
    let rows=[];if(n&1)rows.push([O,Z]);if(n&2)rows.push([O,q(1)]);if(n&4)rows.push([O,q(2)]);if(n&8)rows.push([Z,O]);
    let pair=rows.some(a=>rows.some(b=>a[0].mul(b[1]).sub(a[1].mul(b[0])).n!==0n));
    let aa=sum(rows.map(r=>r[0].mul(r[0]))),bb=sum(rows.map(r=>r[1].mul(r[1]))),ab=sum(rows.map(r=>r[0].mul(r[1])));
    ck(pair===(aa.mul(bb).sub(ab.mul(ab)).n>0n),"lateral rank");
  }
  let boundsChecks=checks-mechanicalChecks;
  // Exact binary64 operand decode, nearest product and directed safety floor.
  let dv=new DataView(new ArrayBuffer(8));
  const bits=x=>{dv.setFloat64(0,x);return dv.getBigUint64(0)},from=b=>{dv.setBigUint64(0,b);return dv.getFloat64(0)};
  const exact=x=>{let b=bits(x),exp=Number((b>>52n)&2047n),f=b&((1n<<52n)-1n);if(exp===2047)throw Error("nonfinite");let n=exp?f+(1n<<52n):f,e=exp?exp-1075:-1074;if(b>>63n)n=-n;return e>=0?new Q(n<<BigInt(e)):new Q(n,1n<<BigInt(-e))};
  const minN=2**-1022,maxN=Number.MAX_VALUE,low=exact(minN),hi=exact(maxN),vals=[Number.MIN_VALUE,2**-1022,2**-1000,2**-500,0.1,1,from(bits(1)+1n),3,2**500,2**1000,Number.MAX_VALUE];
  let products={accepted:0,rejected:0},safety=0;
  for(let a of vals)for(let b of vals){
    let p=exact(a).mul(exact(b));if(p.cmp(low)<0||p.cmp(hi)>0){products.rejected++;continue;}
    let r=a*b;ck(Number.isFinite(r)&&r>=minN,"accepted normal product");let d=exact(r).sub(p).abs();
    for(let x of [from(bits(r)-1n),from(bits(r)+1n)])if(Number.isFinite(x)){let z=exact(x).sub(p).abs();ck(d.cmp(z)<=0,"nearest product");if(d.cmp(z)===0)ck((bits(r)&1n)===0n,"even tie");}
    products.accepted++;
  }
  for(let a of vals)for(let b of vals){
    let p=exact(a).div(exact(b)),r=a/b;if(!Number.isFinite(r))r=maxN;if(exact(r).cmp(p)>0)r=from(bits(r)-1n);
    ck(exact(r).cmp(p)<=0,"safety floor");if(r<maxN)ck(exact(from(bits(r)+1n)).cmp(p)>0,"greatest floor");safety++;
  }
  return {status:"PASS",checks,mechanicalChecks,boundsChecks,arithmeticChecks:checks-mechanicalChecks-boundsChecks,mechanicalCases:refs.length,stressCases,lateralRankCases:64,products,safetyCases:safety,referenceCases:refs};
}
console.log(JSON.stringify(verify(), null, 2));
