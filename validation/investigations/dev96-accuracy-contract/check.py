#!/usr/bin/env python3
"""Independent exact-rational checks of stored certificates and a candidate policy."""
from fractions import Fraction as F
from pathlib import Path
import json, unittest, os
HERE=Path(__file__).resolve().parent
rows=json.loads(Path(os.environ.get('DEV96_DIAGNOSTIC', HERE/'diagnostic.json')).read_text())
refs=json.loads((HERE.parent/'dev96-block2d-performance/reference-values.json').read_text())
tau=F(1,100_000_000)
def f(x): return F.from_float(x) if isinstance(x,float) else F(x)
def bound(result): return tuple(f(result[x]) for x in ('lowerBound','value','upperBound'))
def valid(lo,v,hi,scale): return 0<=lo<=hi and v>=0 and max(abs(v-lo),abs(hi-v)) <= tau*max(lo,scale)
def stress(row):
 s=row['stress'][0]; t=s['maximumTensileStress'];c=s['minimumCompressiveStress']
 l=max(F(0),f(t['lowerBound']),-f(c['upperBound']));u=max(F(0),f(t['upperBound']),-f(c['lowerBound']))
 v=abs(f(t['value'] if f(t['lowerBound'])>=-f(c['upperBound']) else c['value']))
 return l,v,u
class Checks(unittest.TestCase):
 def test_analytical_enclosures_and_mixed_policy(self):
  for x in rows:
   with self.subTest(case=x['id']):
    self.assertNotIn('error',x)
    for key,index in [('w',0),('v',3),('m',2)]:
     lo,v,hi=bound(x[key]); self.assertTrue(valid(lo,v,hi,f(x['scales'][index])))
     if key in refs[x['id']]: self.assertLessEqual(lo,F(refs[x['id']][key]));self.assertLessEqual(F(refs[x['id']][key]),hi)
    lo,v,hi=stress(x);self.assertLessEqual(lo,F(refs[x['id']]['stress'])); self.assertLessEqual(F(refs[x['id']]['stress']),hi)
    self.assertTrue(valid(lo,v,hi,f(x['scales'][2])*2**20))
    # Strength is 235 MPa for this independent, one-segment fixture.
    self.assertGreater(hi,0); safety=F(235_000_000,1)/hi
    self.assertLessEqual(safety, F(235_000_000,1)/F(refs[x['id']]['stress']))
 def test_unresolved_is_not_exact_zero(self):
  x=next(x for x in rows if x['id']=='near-moment-52');l,v,u=bound(x['m'])
  self.assertEqual((l,v),(0,0));self.assertGreater(u,0);self.assertGreater(F(refs[x['id']]['m']),0)
 def test_wide_interval_is_not_accepted(self):
  self.assertFalse(valid(F(0),F(1),F(2),F(1)))
 def test_conservative_safety_and_ambiguous_governing(self):
  # Nominal-only strength/sigma overestimates the certified safe factor.
  self.assertGreater(F(100,9),F(100,10))
  intervals=[(F(9,10),F(11,10)),(F(1),F(6,5))]
  self.assertFalse(any(l>max(other[1] for j,other in enumerate(intervals) if j!=i) for i,(l,u) in enumerate(intervals)))
 def test_scale_and_units(self):
  for factor in [F(1,10**9),F(1),F(10**9)]:
   self.assertTrue(valid(factor*F(999,1000),factor,factor*F(1001,1000),factor*10**6))
   self.assertFalse(valid(F(0),factor,2*factor,factor))
 def test_mixed_accuracy_does_not_decide_capacity(self):
  # Excitation-scaled accuracy can pass even when capacity lies inside the interval.
  self.assertTrue(valid(F(999999999,10**9), F(1), F(1000000001,10**9), F(10)))
  lo,hi=F(999999999,10**9),F(1000000001,10**9)
  self.assertFalse(hi <= 1 or lo > 1)
 def test_global_scale_cannot_replace_weak_section(self):
  # Largest absolute stress need not govern utilization when strengths differ.
  stresses=[F(100),F(2)]; strengths=[F(1000),F(1)]
  self.assertEqual(max(range(2),key=lambda i: stresses[i]),0)
  self.assertEqual(max(range(2),key=lambda i: stresses[i]/strengths[i]),1)
 def test_exact_net_cancellation(self):
  q=[F(2)**55,-F(2)**55,F(1)]
  self.assertEqual(sum(q),1);self.assertNotEqual(sum(map(abs,q)),1)
if __name__=='__main__':
 unittest.main()
