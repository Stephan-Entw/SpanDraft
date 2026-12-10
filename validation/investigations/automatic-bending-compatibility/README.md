# DEV-96 automatic bending compatibility — independent design investigation

Baseline `43fb8ef6f9ed7112b7faed24f80aa4600c12f92d`; technical contract: [design](https://github.com/Stephan-Entw/SpanDraft/blob/72ed168ef068ae86d4948e257802a4ba8e93dc8f/docs/AUTOMATIC_BENDING_COMPATIBILITY.md).

Run with a recent Node.js (no dependencies):

```sh
node validation/investigations/automatic-bending-compatibility/verify.mjs > /tmp/automatic-bending-result.json
diff -u validation/investigations/automatic-bending-compatibility/result.json /tmp/automatic-bending-result.json
```

The function was executed in an isolated JavaScript runtime and the exact generated output is committed. A standalone Node invocation was not separately performed here. The script uses BigInt rational arithmetic and only uses native binary64 in the final arithmetic probes. It is independent of SpanDraft's production C#.

- 25 models: exact Hermite weak form with consistent line-load vector, split slope at vertical hinge, interior load bubble, compared with independently assembled direct state transfer. Five positions per piece, four fields, nodal forces/moments and global equilibrium. Exact input h/E/I and line intensities in source; result.json includes reduced EI, end fields and reactions. Labels manual/geometry signify the intended adapter inputs, not fabricated geometric sections.
- 128 signed stress polynomial-box cases (64 pairs), synthetic unequal directed W (current manual domain keeps W+=W-=W), exact Bernstein control boxes and sampled independent polynomial members, witness bound order and subdivision upper monotonicity. Sampling is a regression probe, not the mathematical containment proof or a production branch-and-bound acceptance run. Proof is in the design.
- 64 lateral constraint patterns: exact affine rank versus independent Gram determinant; z-only spring flags add no lateral rows. This checks rank identity, not the C# station adapter.
- 121 binary64 E/I product combinations, 84 within exact normal range and 37 outside; native RN-even checked against exact rational neighboring values for accepted products. 121 directed safety quotient probes incl underflow and saturation. This is not a managed FTZ/DAZ test.
- Total 10,498 assertions PASS (mechanics 1,249; stress/rank 8,770; arithmetic 479).

The model with a fixed left end, two 1 m sections with EI=2 and EI=1 and tip force -1 N has end displacement -3/2 m, slope -5/4 rad, M=0, V=1 N, reactions +1 N/+2 Nm. All numerical values are abstract SI test data. Full C# product verification, near-cardinal tensor fixtures, actual cancellation certificates, UI, persistence and recovery are implementation gate tasks; no claim that the standalone investigation already executes them.
