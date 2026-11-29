# Floating-point contract

This is the numerical contract for the bending solver. The reference is the
exact mechanics on the stored Binary64 inputs, with the error of rounding the
adapter's E · I product also enclosed. Upstream input preparation, such as
unit conversion and derivation of section properties, is outside this error
budget. The product mechanics are defined in [SOLVER.md](../../../docs/SOLVER.md).
The independent research implementation is [state/fpc.py](state/fpc.py).
See the [literature audit](LITERATURE_AUDIT.md) for the sources and research
history.

## Preconditions and operation order

The model must pass domain validation and exact kinematic stability checks.
The exact reduced bending operator must be nonsingular. Certified scalar
operations use Binary64 round-to-nearest, ties-to-even. Where a subnormal
operand matters, read its stored value or enclose its possible loss.
The directed primitives need sign-correct neighbors, exact binary
decomposition and scaling independent of denormals-are-zero (DAZ).

Materialize operations where range, flush, rounding counts or directed bounds
are checked. This applies to scaling and classification, residual products
and accumulators, and individual bound operations. Fused operations can
generate candidates in factorization, substitution and refinement. In the
proof path, fusion needs a bound for the fused sequence and must satisfy the
same range assumptions. The contract has no global JIT or FMA assumption.

## Primitives and local bounds

**Scaling.** `PowerOfTwoExponent(x) = floor(log₂(x))` for a positive finite
stored value, determined by binary decomposition. `ScaleByPowerOfTwo`
applies the integer exponent directly. It is exact when the exact result is
normal and representable. Underflow is checked or enclosed by an absolute
term. Overflow on a required path is a range failure. The reference power
itself is never materialized as a double.

**Directed enclosure.** Let λ = 2⁻¹⁰²² be the smallest positive normal value.
For a correctly rounded result, take the directional Binary64 neighbor and
project subnormal bounds outward as follows.

| Rounded value | Lower bound | Upper bound |
| --- | --- | --- |
| Proven exact zero | 0 | 0 |
| Rounded ±0 of uncertain sign | −λ | λ |
| Positive subnormal | 0 | λ |
| Negative subnormal | −λ | 0 |
| +λ | 0 | Next higher normal |
| −λ | Next lower normal | 0 |
| Other finite normal | Predecessor | Successor |
| +∞ | MaxDouble | +∞ |
| −∞ | −∞ | −MaxDouble |

Directed scaling retains the known sign through underflow and preserves
exact normal results. Bounds can be normal, zero or infinite. Bounds used
for acceptance must be finite. NaN causes rejection.

**Relative error.** For normal, cancellation-free coefficient chains, use
`u = 2⁻⁵³` and `γ_k = ku/(1 − ku)`. Products and quotients add the operands'
rounding counts and one. Same-sign addition uses the maximum count plus one.
Exact binary scaling adds no rounding. Summing m positive normally scaled
spring coefficients requires at most m − 1 addition roundings. For
`0 < k < 2⁵³` the product ku is exact. The upper gamma bound rounds the
denominator down and the quotient up. Zero roundings give zero. Reject
`ku ≥ 1` and require `γ̄ < 1` to apply the directed
`γ̄/(1 − γ̄)` bound to the computed magnitude.

**Absolute error.** Each bounded operand carries a computed value, a
magnitude bound A and an absolute error bound a. Potential DAZ loss adds at
most `min(A, λ)` to a. Addition and subtraction sum the operand errors.
Multiplication uses `a(B + b) + A b`. Division with stored normal divisor
magnitude d and positive lower bound `d_low ≤ |d_exact|` uses
`(a + (A/d)b)/d_low`. Each operation adds an outward bound for
`u × operationMagnitude + λ` and includes the local rounding contribution
in the new magnitude bound. Shortcuts for zero require proven exact zero.
The absolute term covers gradual underflow and flush-to-zero (FTZ), including
results at λ. Within an open piece, the error expressions are monotone in
the growing distances and the active divisors are constant. The other side
of an event has its own check.

## Range and normalization

- Each nonzero scalar passed to the kernel must be finite and normal. Compare the
  exact product E · I with `[λ, MaxDouble]` before rounding.
  Length and each EI must be positive, finite and normal. Require
  `L ≥ 2⁻⁹⁶⁸ m`. Consecutive mechanical stations must be farther apart
  than λ in stored SI coordinates.
- Use `e_L = ilogb(L)` and `e_EI = ilogb(max EI)`. Scaled reference length
  and maximum stiffness lie in [1, 2), and every scaled EI must be normal.
  Translational and rotational stiffness use the exact factors
  `2^(3e_L − e_EI)` and `2^(e_L − e_EI)` and must stay normal.
  Distances use stored global positions. The local field distance error
  includes the bound `u |d̂| + λ 2^(−e_L) + λ`.
- Each nonzero normalized load primitive must be finite and have magnitude
  strictly above λ. Original and clipped distributed-load widths must be
  at least 2⁻⁹⁶⁹ in normalized coordinates. Transfer coefficients use the
  ordered forms `a/e`, `((a*a)/2)/e` and `(((a*a)*a)/6)/e` and require
  normally representable nonzero intermediates. Load terms apply intensities
  before distance powers.
  The interior ramp uses `rise·(n/d)·n^p` with an explicit divisor check.
  Clipped load intensities propagate their interpolation error.
- Ruiz row and column factors are integer exponents. The correction
  approximates the square root of the maximum using its binary scale.
  Each matrix entry is scaled by the sum of its row and column exponents.
  A subnormal right-hand side is allowed when its loss is in the data bound.
  The primary and adjoint candidates undergo refinement. Back-scaling
  loss for state and output functionals is enclosed separately.

## Excitation and reference scales

Excitation is zero exactly when all stored point forces, applied moments
and both intensities of every distributed load are zero. Otherwise use

```text
F_exc = Σ |P| + Σ ((|q_a| + |q_b|)/2) l + Σ |C|/L
```

Here l is the load length. The trapezoid term uses absolute end intensities
even across a sign change, so it can differ from the integral of |q|.
Mantissas and exponents permit directed accumulation, retaining contributions
that would vanish if formed directly. An exact comparison selects the
exponent if the enclosure straddles a power of two.

Let A_M, A_θ and A_w be the respective exact maximum absolute values at
event stations, including each physically available side. For a segment
stiffness scale K the exact reference formulas are

```text
S_M = max(A_M, F_exc L)
S_V = max(S_M/L, F_exc)
S_θ = max(A_θ, S_M L/K)
S_w = max(A_w, S_M L²/K, S_θ L)
```

For the tight error reference use the largest section stiffness for K.
For the range upper reference use the smallest. The solver encloses both
references using directed bounds on station magnitudes, excitation and
length. The lower-scale divisor is an upper bound on the largest EI.
The upper-scale divisor is a lower bound on the smallest EI. For w and θ
use the corresponding reference scale. For shear, moment and their
reactions the reference also includes the local exact magnitude through
the maximum of the scale and that magnitude.

## Residual and contraction proof

Let Ŝ and ŝb be the computed equilibrated matrix and right-hand side, with
data error bounds δS and δsb. For the stored candidate ŷ, form the residual
r̂ using normal or zero matrix and solution operands. A subnormal
right-hand side is flushed in a controlled way and budgeted by λ. For
each nontrivial product and subtraction, use `u |result|` above λ and
use λ at or below λ. In the latter case, flush the stored product or
accumulator before reuse so that DAZ cannot introduce an unbudgeted loss.
Intermediate errors enter the addition chain with coefficient ±1. Their
directed sum δr gives

```text
d ≥ |r̂| + δr + δS |ŷ| + δsb ≥ |sb_exact − S_exact ŷ|.
```

The rows of R are stored adjoint solutions. A verified adjoint residual
bound SB gives `|I − R S_exact| ≤ M = SB + |R| δS`. For the actual error
`e = y_exact − ŷ`,

```text
|e| ≤ RawBound + M |e|,    RawBound ≥ |R| d.
```

Prove componentwise `Mv ≤ μv` with a finite vector `v > 0` satisfying
`v ≥ RawBound` and with μ < 1. Then
`max_i |e_i|/v_i ≤ 1/(1 − μ)` and the upward evaluation of
`RawBound + Mv/(1 − μ)` is `VerifiedStateBound`. A candidate with no
contraction proof cannot yield a verified output bound. Iteration limits
and weight selection affect which candidates can be certified.

For a reaction functional, apply the residual proof to its adjoint and
multiply the discrepancy from the adjoint product by the state bound.
Add coefficient, constant and evaluation errors separately. When
back-scaling the stored state, multiply its loss by the functional
coefficient's magnitude. For scaling the adjoint right-hand-side
coefficient, multiply the loss by the equilibrated state error bound.
The field and reaction bounds also include evaluation and conversion to SI.

## Continuous gate and SI checks

`VerifiedOutputBound` encloses the output error in SI. Require
`|y_computed − y_exact| ≤ VerifiedOutputBound ≤ τ × ReferenceScale`, with
the exact `τ = 1/100_000_000`. The verified unloaded path returns exact
zeros after validation and setup and needs no relative test.

Event sides and reactions are checked individually. For an open piece
take an upper error bound B from the two inner endpoint sides. The
monotonicity of the absolute error expressions encloses the interior.
For V and M, improve the lower scale with a lower bound for the absolute
value over the piece. Bound the maximum change using V′ = q, M′ = V and
an upper bound on the sum of exact absolute load intensities, including
clipped-intensity data error. The deduction of 2B covers uncertainty at
an endpoint and error inside the piece, so the bound applies to both
the exact and computed magnitudes. The same change bounds, with
`|θ′| = |M|/EI` and `|w′| = |θ|`, also bound magnitudes inside the piece.

Enclose the loss of flushing subnormal normalized outputs before
scaling, then include the absolute SI term λ at or below the normal
boundary. Budget both terms in the continuous bound. SI reference scales
must lie in `[2⁻⁹⁶⁹, 2¹⁰⁰⁰]` and SI magnitude bounds must not exceed
2¹⁰⁰⁰. At the lower scale limit λ/S ≤ u.

For directed lower SI scale D, compare the outward SI bound with
`ThresholdDown(D)`. The threshold starts with the nearest Binary64
value to D/100,000,000. An exact integer comparison detects upward
rounding and selects the predecessor in that case. A positive subnormal
threshold is projected to zero. Thus the comparison is conservative
against the mathematical threshold. The rounded diagnostic ratio has no
role in acceptance. The [public error contract](../../../docs/SOLVER.md#public-errors)
maps range, pivot, proof and gate failures.

## Independent checks

| Stage | Independently checked quantity |
| --- | --- |
| A | Primitive and local formula bounds against rational results and boundary values. |
| B | Matrix, right-hand-side and residual enclosures against exact data. |
| C | Adjoint matrix products and the contraction inequality. |
| D | State bound against the exact reduced-system solution. |
| E | Output bounds against independent fields, reactions and candidate values. |
| F | SI ranges and the exact acceptance threshold, including boundary rejections. |

The certified decision and bounds apply on each supported platform.
Bitwise comparisons can diagnose discrepancies. Exact comparisons of test
cases complement the proof. The research evidence exercises four underflow
modes and keeps historical comparisons distinct from current kernel checks.
The independent piece oracle uses square-free decomposition and Sturm
sequences over rationals, with dyadic isolation and multiplicities. It
checks root completeness and position error separately from the output
bound at a rounded candidate. See the [investigation record](README.md)
and the [validation evidence](../../../docs/VALIDATION.md).
