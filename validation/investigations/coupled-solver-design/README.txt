SpanDraft DEV-96 — Etappe 2 concept review, 2026-12-06
Repository baseline: 813495f3f12bfff687531d067abc5394b33994a7.
Independent experiments, not production implementation or product acceptance.
Python 3, SymPy 1.14.0 for the concept, rank, events and review scripts;
compliance uses only the standard library.

python spandraft_dev96_concept.py
  Eight exact rational state-transfer vs Hermite finite-element cases, three segments, linear distributed loads,
  point loads at modeled stations, y/z kinematics, selective z hinges and z springs. Interior recovery uses a
  zero-endpoint-value/slope load bubble. 896 exact comparisons passed. Uses rational test stiffness matrices,
  not product geometry, and puts the point loads at stations in this experiment.
python spandraft_dev96_rank.py
  160 deterministic support/spring/hinge cases, exact affine mode rank vs FE energy matrix nullity;
  81 stable and 79 unstable including a separate axial restraint test.
python spandraft_dev96_events.py
  80 exact tests of direct load convolution vs propagation across interior force and moment events,
  640 field components passed. Does not test product event-assignment code.
python spandraft_dev96_compliance.py
  1,200 deterministic extreme spectral inputs, 3,600 exact normalized compliance coefficient comparisons
  against exact inversion of the UNROUNDED tensor; 2,773 normal nonzero coefficients have relative
  nearest-Binary64 rounding error <= 2^-53 (max observed 0.9883151978835242 u).
  655 nonzero coefficients outside the chosen coefficient range; zero coefficients excluded from rounding stats.
  711 of 1,200 samples have both principal products in the finite normal range; this sample intentionally
  covers a wide range, not a practical-model acceptance rate.
  Deterministic Etappe-1 projection fixture has determinant -2^-160.
python spandraft_dev96_review.py
  Exact independent-coefficient-box witnesses for fixed-fixed bending,
  normal-direction/subnormal-moment coupling, representable interior
  rounding discrepancy, isolated threshold and full-gate emulation,
  and the extra coupled subnormal-direction witness with normal SI
  stiffnesses but unrepresentable normalized weak stiffness. These are
  concept checks, not managed execution or a certified production solve.
cc -O2 spandraft_daz.c -o daz && ./daz   (x86-64 SSE only)
  Hardware demonstration: with DAZ enabled, a floating equality comparison treats stored double.Epsilon
  as zero, although its bit pattern is unchanged. Not an execution of the .NET property/JIT.

No local C# build or test run; these scripts do not prove the eventual floating-point solver or its acceptance rate.
