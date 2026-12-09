#!/usr/bin/env python3
"""Synthetic protocol regression tests only; never product performance evidence."""
import json, math, tempfile, pathlib, unittest
from fractions import Fraction as Q
import summarize as s

def box(value):
    v=float(value)
    if v==0:return {'value':0.,'lower':0.,'upper':0.,'position':0,'side':'Right'}
    return {'value':v,'lower':math.nextafter(v,-math.inf),'upper':math.nextafter(v,math.inf),'position':0,'side':'Right'}

def sample_result(name):
    ref=s.REFS.get(name,{})
    stress=box(ref.get('stress',Q(1)))|{'index':0,'strength':500e6}
    segments=[stress]
    gov=0
    if name=='strength-governance':
        segments.append(box(ref['stress']/2)|{'index':1,'strength':100e6});gov=1
    u=max(Q(a['upper'])/Q(a['strength']) for a in segments)
    safety='Infinity' if u==0 else repr(math.nextafter(float(1/u),0))
    return {k:box(ref.get(k,Q(1))) for k in ('w','v','m')}|{'stress':segments,'maximumStress':stress['value'],
        'maximumStressIndex':0,'governing':gov,'safety':safety}

class ProtocolTest(unittest.TestCase):
    def test_summary(self):
        with tempfile.TemporaryDirectory() as d:
            out=pathlib.Path(d)
            def write(name,obj):(out/name).write_text(json.dumps(obj))
            write('manifest.json',{'rounds':3,'iterationsPerRound':2,'warmup':1,'smoke':False})
            env={'runtime':'.NET simulated','architecture':'Arm64'}
            for rev in s.REVS:
                rows=[]
                for name in s.REQUIRED:
                    fail=rev!='current' and name=='asymmetric-balanced'
                    rows.append({'id':name,'success':not fail,'failure':'IllConditionedSystem' if fail else None,
                        'result':None if fail else sample_result(name),'path':'test'})
                # Identical fixture outputs for cancellation/net ramp in this synthetic catalog.
                rows += [{'id':name,'prepareOnly':True,'proof':{'diagnosticShear':'BudgetExceeded'}} for name in s.PREP]
                write(f'accept-{rev}.json',{'rows':rows,'environment':env})
                for round in range(1,4):
                    timed=[]
                    for row in rows:
                        if row['id'] not in s.PERF:continue
                        value=4.0 if rev=='current' else 1.0
                        t={k:value for k in ('prepareMs','prepareBytes','solveMs','solveBytes','engineeringMs','engineeringBytes','totalMs','totalBytes')}
                        if row.get('success'):
                            timed.append(row|{'samples':[t,t],'prep':[]})
                        else:timed.append(row|{'samples':[],'prep':[{'ms':value,'bytes':value}]*2})
                    write(f'perf-{rev}-{round}.json',{'mode':'perf','count':2,'warm':1,'environment':env,'rows':timed})
            for name in s.BOUNDARIES:
                ok=name.endswith('-10')
                write(f'boundary-{name}.json',{'rows':[{'id':name,'success':ok,'failure':None if ok else 'IllConditionedSystem',
                    'result':sample_result(name) if ok else None,'oneShotMs':1}]})
            s.summary(out); report=json.loads((out/'summary.json').read_text())
            self.assertEqual(report['ordinaryAcceptanceFailures'],[])
            self.assertTrue(report['timingReviewTriggers'])
            self.assertTrue(all(c['phase'] in ('prepareMs','prepareBytes') for c in report['comparisons'] if c['id']=='asymmetric-balanced'))
            self.assertEqual(sum(r['disposition']=='typed-refusal' for r in report['boundaries']),8)
            # A hidden missing fixture is a protocol failure, not a pass.
            p=out/'perf-block2c-2.json'; obj=json.loads(p.read_text()); obj['rows'].pop();write(p.name,obj)
            with self.assertRaises(ValueError):s.summary(out)
    def test_reference(self):s.verify_reference()
    def test_contract(self):
        row={'id':'near-shear-52','result':sample_result('near-shear-52')}
        s.verify_result(row)
        row['result']['v']=box(Q(0))
        with self.assertRaises(ValueError):s.verify_result(row)
        row={'id':'strength-governance','result':sample_result('strength-governance')}
        s.verify_result(row);row['result']['governing']=0
        with self.assertRaises(ValueError):s.verify_result(row)

if __name__=='__main__':unittest.main()
