#!/usr/bin/env python3
"""Summarize measured data and check ordinary accuracy / selected independent exact references.
Python standard library only. Timing flags are investigation triggers, not product SLAs.
"""
import argparse, json, math, pathlib, statistics
from fractions import Fraction as Q

TAU=Q(1,100_000_000)
REVS=('block1','block2c','current')
ORDINARY=[f'ordinary-{n}-{p}' for n in (1,4,14) for p in ('scalar','coupled','manual')]
REQUIRED=ORDINARY+['net-ramp','cancel-ramp','overlapping-ramps','unloaded','rigid-support-load','pure-bending',
 'unloaded-tail','symmetric-springs','asymmetric-balanced','asymmetric-unbalanced','affine-manual','affine-scalar',
 'affine-coupled','hinge-affine','strength-governance']
PREP=['proof-16','proof-64']
PERF=ORDINARY+['net-ramp','overlapping-ramps','symmetric-springs','asymmetric-balanced']+PREP
BOUNDARIES=[f'near-{what}-{p}' for p in (10,20,30,40,52) for what in ('shear','moment')]

def check(test,message):
    if not test: raise ValueError(message)

def q(x):
    return Q(float(x))  # JSON / round-trip invariant string -> actual stored Binary64

def solve(a,b):
    a=[list(map(Q,row))+[Q(rhs)] for row,rhs in zip(a,b)]
    for i in range(len(a)):
        k=next(k for k in range(i,len(a)) if a[k][i])
        a[i],a[k]=a[k],a[i]
        d=a[i][i]; a[i]=[x/d for x in a[i]]
        for k in range(len(a)):
            if k!=i:
                d=a[k][i]; a[k]=[x-d*y for x,y in zip(a[k],a[i])]
    return [row[-1] for row in a]

def spring_reference(k_right,c_right):
    # Direct solution of the end displacement and end moment/spring equations,
    # independently of the product's transfer assembly and proof routines.
    # m(x)=m0+v*x, theta(0)=(m0-16)/8192,
    # theta(2)=theta(0)+(2*m0+2*v)/8192, w(2)=0.
    k=Q(k_right,8192)
    m0,v=solve([[4,Q(4,3)],[1+3*k,2+2*k]],[32,Q(c_right)+16*k])
    # First equation: 2 theta0+ (2*m0+4/3*v)/EI = 0.
    return {'v':abs(v),'m':max(abs(m0),abs(m0+2*v))}

def affine_perturbation(delta):
    # Exact independent Euler-Hermite energy matrix, two unit elements with E I=8192.
    # Start from the exact zero-curvature affine solution; superpose the residual force at x=2.
    local=[[12,6,-12,6],[6,4,-6,2],[-12,-6,12,-6],[6,2,-6,4]]
    a=[[Q(0) for _ in range(6)] for _ in range(6)]
    for o in (0,2):
        for i in range(4):
            for j in range(4): a[o+i][o+j]+=8192*local[i][j]
    for i in (0,2,4): a[i][i]+=1048576
    b=[Q(0)]*6; b[4]=delta
    x=solve(a,b); moments=[]; shears=[]
    for o in (0,2):
        w0,t0,w1,t1=x[o:o+4]
        moments.extend([8192*(-6*w0-4*t0+6*w1-2*t1),8192*(6*w0+2*t0-6*w1+4*t1)])
        shears.append(moments[-1]-moments[-2])
    # Exact consistency with element equilibrium and free endpoint moments.
    assert moments[0]==moments[-1]==0 and moments[1]==moments[2]
    assert shears[0]+shears[1]==0
    return {'m':max(map(abs,moments)), 'v':max(map(abs,shears))}

def references():
    zero={'w':Q(0),'m':Q(0),'v':Q(0),'stress':Q(0)}
    r={'unloaded':dict(zero),'rigid-support-load':dict(zero),'pure-bending':{'m':Q(30),'v':Q(0)},
       'net-ramp':{'m':Q(2,3),'v':Q(1,2)},'cancel-ramp':{'m':Q(2,3),'v':Q(1,2)},
       'unloaded-tail':{'m':Q(1000),'v':Q(1000)},
       'strength-governance':{'m':Q(2000),'v':Q(1000),'stress':Q(2000)/q(1e-4)}}
    for case in ('affine-manual','affine-scalar','affine-coupled','hinge-affine'):
        r[case]={'w':Q(4 if case=='hinge-affine' else 3,1024),'v':Q(0),'m':Q(0),'stress':Q(0)}
    for case,k,c in [('symmetric-springs',8192,16),('asymmetric-balanced',16384,24),('asymmetric-unbalanced',16384,16)]:
        r[case]=spring_reference(Q(k),Q(c)); r[case]['stress']=r[case]['m']*2**20
        if case!='asymmetric-unbalanced':r[case]['w']=Q(1,2048)
    for p in (10,20,30,40,52):
        d=Q(1,2**p)
        r[f'near-shear-{p}']=spring_reference(8192*(1+d),Q(16))
        r[f'near-moment-{p}']=affine_perturbation(2048*d)
        for f in ('shear','moment'):
            ref=r[f'near-{f}-{p}']; ref['stress']=ref['m']*2**20
            assert ref['v']>0 and ref['m']>0
    return r

REFS=references()

def verify_reference():
    # Sanity-check the independent reference equations, including actual nonzero Binary64 perturbations.
    assert REFS['symmetric-springs']['m']==8 and REFS['symmetric-springs']['v']==0
    assert REFS['asymmetric-balanced']['m']==8 and REFS['asymmetric-balanced']['v']==0
    assert REFS['asymmetric-unbalanced']['m']==Q(96,11) and REFS['asymmetric-unbalanced']['v']==Q(24,11)
    assert REFS['near-shear-52']['v']==Q(24,8*2**52+3)
    assert affine_perturbation(Q(0))=={'m':Q(0),'v':Q(0)}
    for p in (10,20,30,40,52):
        d=Q(1,2**p)
        assert Q(float(8192*(1+d)))==8192*(1+d)
        assert Q(float(-3072+2048*d))==-3072+2048*d and float(-3072+2048*d)!=-3072
        assert REFS[f'near-shear-{p}']['v']==24*d/(8+3*d)
        assert REFS[f'near-moment-{p}']['v']==REFS['near-moment-10']['v']*Q(2**10,2**p)
        assert REFS[f'near-moment-{p}']['m']==REFS['near-moment-10']['m']*Q(2**10,2**p)


def verify_result(row):
    r=row['result']; s=r['stress']; ref=REFS.get(row['id'],{})
    # Independent exact check of the public output contract (not an independent solution of every case).
    for name in ('w','v','m'):
        c=r[name]; v,l,u=map(q,(c['value'],c['lower'],c['upper']))
        check(0<=l<=u and v>=0,f'{name} invalid bounds')
        check((u==0 and v==0) or (l>0 and max(abs(v-l),abs(u-v))<=TAU*l),f'{name} relative gate')
        if name in ref:check(l<=ref[name]<=u,f'{name} analytical reference not enclosed: {ref[name]}')
    ls=max(q(a['lower']) for a in s); us=max(q(a['upper']) for a in s)
    lu=max(q(a['lower'])/q(a['strength']) for a in s); uu=max(q(a['upper'])/q(a['strength']) for a in s)
    imax=max(range(len(s)),key=lambda i:q(s[i]['value']))
    igov=max(range(len(s)),key=lambda i:q(s[i]['upper'])/q(s[i]['strength']))
    check(r['maximumStressIndex']==imax and r['governing']==igov,'stress/governing index')
    check(q(r['maximumStress'])==q(s[imax]['value']),'global stress not max local witness')
    if 'stress' in ref:check(ls<=ref['stress']<=us,'analytical stress reference not enclosed')
    if row['id']=='strength-governance':check((imax,igov)==(0,1),'incorrect independent stress/governing indices')
    for a in s:
        v,l,u,R=map(q,(a['value'],a['lower'],a['upper'],a['strength']))
        check(0<=l<=u and v>=0 and R>0,'invalid stress enclosure')
        check(u!=0 or v==0,'proved local zero not published as zero')
        check(max(abs(v-l),abs(u-v))<=TAU*min(ls,R*lu),'local stress accuracy')
    if us==0:
        check(r['safety']=='Infinity','zero global stress without infinite safety')
    else:
        check(ls>0 and lu>0,'positive stress without positive lower bound')
        safety=q(r['safety']); v=q(r['maximumStress'])
        check(safety>0 and safety*uu<=1 and safety*lu>=1-TAU,'safety accuracy')
        check(max(abs(v-ls),abs(us-v))<=TAU*ls,'global stress relative gate')
        check(q(s[imax]['lower'])>=(1-TAU)*us,'stress witness not near-governing')
        check(q(s[igov]['lower'])/q(s[igov]['strength'])>=(1-TAU)*uu,'safety index not near-governing')


def stats(values):
    if not values:return None
    a=sorted(values)
    return {'n':len(a),'min':a[0],'median':statistics.median(a),'p95':a[math.ceil(.95*len(a))-1],'max':a[-1]}

def read_rows(path,expected):
    obj=json.loads(path.read_text()); rows=obj['rows']; byid={r['id']:r for r in rows}
    check(len(byid)==len(rows) and set(byid)==set(expected),'missing/duplicate fixture in '+path.name)
    return obj,byid

def summary(out):
    manifest=json.loads((out/'manifest.json').read_text()); nround=manifest['rounds']; n=manifest['iterationsPerRound']
    perf={}; environments={}; acceptance={}; failures=[]; findings=[]; boundaries=[]
    for rev in REVS:
        env=[]; rounds=[]
        for k in range(1,nround+1):
            obj,rows=read_rows(out/f'perf-{rev}-{k}.json',PERF); env.append(obj['environment']); rounds.append(rows)
            check(obj['mode']=='perf' and obj['count']==n and obj['warm']==manifest['warmup'],'wrong measurement protocol')
        environments[rev]=env[0]; check(all(e==env[0] for e in env),'environment changed within revision')
        perf[rev]={}
        for name in PERF:
            phases={}; raw={}; perround={}; statuses=[]
            for rows in rounds:
                row=rows[name]; samples=row.get('samples',[]); prep=row.get('prep',[])
                statuses.append({'success':row.get('success'),'failure':row.get('failure'),'preparationFailure':row.get('preparationFailure')})
                check(not(samples and prep),'inconsistent timing row '+name)
                if samples:
                    check(row['success'] and len(samples)==n,'failed or incomplete measured sample '+name)
                    pairs={p:[x[p] for x in samples] for p in ('prepareMs','prepareBytes','solveMs','solveBytes','engineeringMs','engineeringBytes','totalMs','totalBytes')}
                elif prep:
                    check(len(prep)==n,'incomplete prepare timing '+name)
                    pairs={'prepareMs':[x['ms'] for x in prep],'prepareBytes':[x['bytes'] for x in prep]}
                else:pairs={}
                for key,vs in pairs.items():
                    check(all(math.isfinite(x) and x>=0 for x in vs),'invalid timing/allocation')
                    raw.setdefault(key,[]).extend(vs); perround.setdefault(key,[]).append(statistics.median(vs))
            for key,vs in raw.items():
                phases[key]=stats(vs)|{'roundMedians':perround[key]}
                check(len(vs)==n*nround,'incomplete comparable samples '+name)
            perf[rev][name]={'phases':phases,'statuses':statuses,'path':rounds[0][name].get('path')}
        obj,rows=read_rows(out/f'accept-{rev}.json',REQUIRED+PREP); acceptance[rev]=rows
        if rev=='current':
            for name in REQUIRED:
                row=rows[name]
                if not row['success'] or row.get('preparationFailure'):
                    failures.append(f"{name}: {row.get('failure')} {row.get('message')} {row.get('preparationFailure') or ''}")
                    continue
                try:verify_result(row)
                except (ValueError,KeyError,OverflowError,ZeroDivisionError) as e:failures.append(name+': '+str(e))
            for name in PREP:
                if rows[name].get('preparationFailure'):failures.append(name+': '+rows[name]['preparationFailure'])
            for name in PERF:
                st=perf[rev][name]['statuses']
                if any(x['preparationFailure'] or (name not in PREP and not x['success']) for x in st):failures.append(name+': timing preflight refused')
            r1,r2=rows['net-ramp'],rows['cancel-ramp']
            if r1['success'] and r2['success'] and r1['result']!=r2['result']:failures.append('exact cancellation vs net ramp output differs')
    check(all(environments[r]==environments['current'] for r in REVS),'environments are not comparable')
    for name in (BOUNDARIES[:2] if manifest['smoke'] else BOUNDARIES):
        file=out/f'boundary-{name}.json'; ref=REFS[name]
        row={'id':name,'reference':{k:str(v) for k,v in ref.items()},'referenceApprox':{k:float(v) for k,v in ref.items()}}
        if file.exists():
            _,rows=read_rows(file,[name]); x=rows[name]; row.update(x)
            if x['success']:
                try:verify_result(x)
                except (ValueError,KeyError,OverflowError,ZeroDivisionError) as e:failures.append(name+': '+str(e))
                row['disposition']='accepted'
            else:
                row['disposition']='typed-refusal' if x.get('failure')=='IllConditionedSystem' else 'unexpected-refusal'
                if row['disposition']=='unexpected-refusal':failures.append(name+': '+str(x.get('failure')))
        elif (out/f'boundary-{name}.timeout').exists():
            row['disposition']='timeout'; failures.append(name+': investigation timeout')
        else: raise ValueError('Missing boundary result '+name)
        boundaries.append(row)
    comparisons=[]
    for base in ('block1','block2c'):
        for name in PERF:
            for phase in ('prepareMs','solveMs','engineeringMs','totalMs','prepareBytes','totalBytes'):
                a=perf[base][name]['phases'].get(phase); b=perf['current'][name]['phases'].get(phase)
                if a is None or b is None:continue
                ratio=b['median']/a['median'] if a['median']>0 else None
                delta=b['median']-a['median']; p95delta=b['p95']-a['p95']
                direction=sum(y>x for x,y in zip(a['roundMedians'],b['roundMedians']))
                entry={'base':base,'id':name,'phase':phase,'ratio':ratio,'medianDelta':delta,'p95Delta':p95delta,'slowerRounds':direction}
                comparisons.append(entry)
                # Review trigger only. Do not equate added work with a regression of the same output contract.
                if phase=='totalMs' and ratio is not None and ratio>=1.25 and delta>=2 and direction>=2:
                    findings.append(f'{base} / {name}: +{delta:.3f} ms median ({ratio:.2f}x), investigate if material')
    report={'manifest':manifest,'environment':environments['current'],'ordinaryAcceptanceFailures':failures,
        'perf':perf,'acceptance':acceptance,'boundaries':boundaries,'comparisons':comparisons,'timingReviewTriggers':findings,
        'status':'SMOKE ONLY' if manifest['smoke'] else 'INVESTIGATE' if failures else 'MEASURED; REVIEW BOUNDARIES AND TIMINGS'}
    (out/'summary.json').write_text(json.dumps(report,indent=2,allow_nan=False)+'\n')
    lines=['# DEV-96 2D.2 — measurement summary','',report['status'],'',
       'Timings are milliseconds, allocations are bytes on the calling thread. No UI/renderer measurements.',
       'Total = one public Solve + one Engineering.Analyze; Prepare is independently measured and not additive.',
       'Older block1 outputs have different semantics; their timings do not prove equal-work regression.',
       '', '| Model | Phase | Block 1 p50/p95 | 2C p50/p95 | Current p50/p95 | Current vs 2C p50 |',
       '|---|---|---:|---:|---:|---:|']
    def cell(x): return f"{x['median']:.3f} / {x['p95']:.3f}" if x else 'n/a'
    for name in PERF:
        for phase in ('prepareMs','solveMs','engineeringMs','totalMs'):
            a,b,c=(perf[rev][name]['phases'].get(phase) for rev in REVS)
            if not any((a,b,c)):continue
            ratio=f"{c['median']/b['median']:.2f}x" if c and b and b['median']>0 else 'n/a'
            lines.append(f'| {name} | {phase} | {cell(a)} | {cell(b)} | {cell(c)} | {ratio} |')
    lines+=['','## Acceptance','',f'Current ordinary/mandatory cases: {sum(acceptance["current"][x]["success"] for x in REQUIRED)}/{len(REQUIRED)} successful.',
        'Historical refusals and raw/current result enclosures remain in summary.json.','']
    lines+=['- '+x for x in failures] or ['No mandatory-case or contract-check failures.']
    lines+=['','## Near-zero boundary cases','','| Case | Exact V max (approx N) | Exact M max (approx Nm) | Outcome | One-shot ms |',
        '|---|---:|---:|---|---:|']
    for r in boundaries:
        a=r['referenceApprox']; ms=f"{r['oneShotMs']:.3f}" if 'oneShotMs' in r else 'n/a'
        lines.append(f"| {r['id']} | {a['v']:.5g} | {a['m']:.5g} | {r['disposition']} | {ms} |")
    lines+=['','## Proof budget probes','']
    for name in PREP:
        lines.append(f"- {name}: {acceptance['current'][name].get('proof')}")
    lines+=['','## Performance review triggers','']+(['- '+f for f in findings] or ['No 25% + 2 ms median slowdown in at least two rounds. This is not a performance guarantee.'])
    lines+=['','Record machine/thermal conditions and interpret allocation, per-round variability and all refusals before accepting. No policy change is authorized by this report.','']
    (out/'summary.md').write_text('\n'.join(lines))

if __name__=='__main__':
    ap=argparse.ArgumentParser(description=__doc__);ap.add_argument('directory',type=pathlib.Path,nargs='?');ap.add_argument('--verify-reference',action='store_true');ap.add_argument('--write-references',type=pathlib.Path)
    args=ap.parse_args();verify_reference()
    if args.verify_reference:print('Independent reference checks PASS')
    if args.write_references:args.write_references.write_text(json.dumps({k:{n:str(v) for n,v in s.items()} for k,s in REFS.items()},indent=2)+'\n')
    if args.directory:summary(args.directory)
