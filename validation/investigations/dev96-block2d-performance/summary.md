# DEV-96 2D.2 — measurement summary

MEASURED; REVIEW BOUNDARIES AND TIMINGS

Timings are milliseconds, allocations are bytes on the calling thread. No UI/renderer measurements.
Total = one public Solve + one Engineering.Analyze; Prepare is independently measured and not additive.
Older block1 outputs have different semantics; their timings do not prove equal-work regression.

| Model | Phase | Block 1 p50/p95 | 2C p50/p95 | Current p50/p95 | Current vs 2C p50 |
|---|---|---:|---:|---:|---:|
| ordinary-1-scalar | prepareMs | 0.032 / 0.083 | 0.051 / 0.092 | 0.050 / 0.072 | 0.97x |
| ordinary-1-scalar | solveMs | 1.467 / 2.595 | 0.878 / 1.259 | 0.872 / 0.912 | 0.99x |
| ordinary-1-scalar | engineeringMs | 8.174 / 11.123 | 8.261 / 14.282 | 8.243 / 8.418 | 1.00x |
| ordinary-1-scalar | totalMs | 9.621 / 13.784 | 9.142 / 15.345 | 9.119 / 9.321 | 1.00x |
| ordinary-1-coupled | prepareMs | 0.036 / 0.061 | 0.056 / 0.083 | 0.059 / 0.099 | 1.06x |
| ordinary-1-coupled | solveMs | 0.633 / 0.748 | 0.523 / 0.703 | 0.509 / 0.736 | 0.97x |
| ordinary-1-coupled | engineeringMs | 76.181 / 77.463 | 77.026 / 77.982 | 76.426 / 77.736 | 0.99x |
| ordinary-1-coupled | totalMs | 76.813 / 78.175 | 77.567 / 78.641 | 76.945 / 78.579 | 0.99x |
| ordinary-1-manual | prepareMs | 0.009 / 0.013 | 0.017 / 0.025 | 0.022 / 0.032 | 1.36x |
| ordinary-1-manual | solveMs | 0.296 / 0.424 | 0.196 / 0.244 | 0.215 / 0.255 | 1.10x |
| ordinary-1-manual | engineeringMs | 0.951 / 1.102 | 1.130 / 1.388 | 1.179 / 1.346 | 1.04x |
| ordinary-1-manual | totalMs | 1.252 / 1.460 | 1.328 / 1.589 | 1.397 / 1.571 | 1.05x |
| ordinary-4-scalar | prepareMs | 0.073 / 0.085 | 0.113 / 0.126 | 0.115 / 0.128 | 1.02x |
| ordinary-4-scalar | solveMs | 1.587 / 1.917 | 0.937 / 1.898 | 1.004 / 1.228 | 1.07x |
| ordinary-4-scalar | engineeringMs | 18.764 / 19.822 | 18.726 / 19.045 | 18.919 / 19.419 | 1.01x |
| ordinary-4-scalar | totalMs | 20.440 / 21.714 | 19.678 / 20.628 | 19.940 / 20.576 | 1.01x |
| ordinary-4-coupled | prepareMs | 0.083 / 0.092 | 0.130 / 0.144 | 0.129 / 0.137 | 0.99x |
| ordinary-4-coupled | solveMs | 2.428 / 2.578 | 1.686 / 2.363 | 1.720 / 2.360 | 1.02x |
| ordinary-4-coupled | engineeringMs | 261.602 / 263.508 | 263.142 / 264.497 | 261.618 / 264.467 | 0.99x |
| ordinary-4-coupled | totalMs | 264.117 / 266.893 | 264.832 / 266.149 | 263.544 / 266.717 | 1.00x |
| ordinary-4-manual | prepareMs | 0.060 / 0.071 | 0.104 / 0.131 | 0.103 / 0.112 | 0.99x |
| ordinary-4-manual | solveMs | 1.432 / 1.614 | 0.896 / 1.240 | 0.880 / 1.138 | 0.98x |
| ordinary-4-manual | engineeringMs | 10.797 / 11.130 | 11.335 / 12.232 | 11.324 / 11.873 | 1.00x |
| ordinary-4-manual | totalMs | 12.247 / 12.552 | 12.267 / 13.472 | 12.309 / 12.767 | 1.00x |
| ordinary-14-scalar | prepareMs | 0.213 / 0.231 | 0.352 / 0.634 | 0.350 / 0.553 | 0.99x |
| ordinary-14-scalar | solveMs | 5.395 / 5.500 | 3.606 / 4.307 | 3.566 / 4.269 | 0.99x |
| ordinary-14-scalar | engineeringMs | 65.000 / 65.472 | 63.937 / 67.131 | 64.405 / 66.165 | 1.01x |
| ordinary-14-scalar | totalMs | 70.422 / 70.945 | 67.730 / 71.272 | 68.220 / 69.745 | 1.01x |
| ordinary-14-coupled | prepareMs | 0.246 / 0.333 | 0.385 / 0.447 | 0.382 / 0.565 | 0.99x |
| ordinary-14-coupled | solveMs | 10.272 / 10.436 | 7.984 / 8.922 | 8.193 / 8.734 | 1.03x |
| ordinary-14-coupled | engineeringMs | 913.441 / 923.072 | 916.364 / 938.190 | 909.422 / 920.889 | 0.99x |
| ordinary-14-coupled | totalMs | 923.610 / 933.342 | 925.369 / 946.042 | 918.014 / 929.525 | 0.99x |
| ordinary-14-manual | prepareMs | 0.209 / 0.231 | 0.344 / 0.380 | 0.344 / 0.371 | 1.00x |
| ordinary-14-manual | solveMs | 5.552 / 5.733 | 3.556 / 4.151 | 3.592 / 4.160 | 1.01x |
| ordinary-14-manual | engineeringMs | 38.341 / 39.285 | 38.201 / 39.552 | 38.503 / 39.750 | 1.01x |
| ordinary-14-manual | totalMs | 43.890 / 44.899 | 41.760 / 43.296 | 42.116 / 43.316 | 1.01x |
| net-ramp | prepareMs | 0.008 / 0.012 | 0.010 / 0.012 | 0.011 / 0.015 | 1.10x |
| net-ramp | solveMs | 0.194 / 0.369 | 0.164 / 0.188 | 0.169 / 0.269 | 1.03x |
| net-ramp | engineeringMs | 3.285 / 3.477 | 3.213 / 3.380 | 3.239 / 3.423 | 1.01x |
| net-ramp | totalMs | 3.489 / 3.719 | 3.390 / 3.577 | 3.415 / 3.639 | 1.01x |
| overlapping-ramps | prepareMs | 0.013 / 0.018 | 0.058 / 0.071 | 0.060 / 0.069 | 1.04x |
| overlapping-ramps | solveMs | 1.067 / 1.223 | 0.476 / 0.651 | 0.479 / 0.612 | 1.01x |
| overlapping-ramps | engineeringMs | 11.701 / 11.894 | 11.074 / 11.429 | 11.052 / 11.364 | 1.00x |
| overlapping-ramps | totalMs | 12.793 / 12.960 | 11.592 / 11.964 | 11.562 / 11.852 | 1.00x |
| symmetric-springs | prepareMs | 0.015 / 0.016 | 0.017 / 0.018 | 0.019 / 0.023 | 1.13x |
| symmetric-springs | solveMs | 0.062 / 0.069 | 0.063 / 0.064 | 0.065 / 0.074 | 1.04x |
| symmetric-springs | engineeringMs | 0.114 / 0.118 | 0.145 / 0.177 | 0.147 / 0.164 | 1.01x |
| symmetric-springs | totalMs | 0.176 / 0.286 | 0.208 / 0.249 | 0.213 / 0.330 | 1.02x |
| asymmetric-balanced | prepareMs | 0.015 / 0.019 | 0.014 / 0.015 | 0.019 / 0.020 | 1.37x |
| asymmetric-balanced | solveMs | 0.062 / 0.076 | n/a | 0.066 / 0.070 | n/a |
| asymmetric-balanced | engineeringMs | 0.116 / 0.146 | n/a | 0.146 / 0.153 | n/a |
| asymmetric-balanced | totalMs | 0.178 / 0.233 | n/a | 0.213 / 0.228 | n/a |
| proof-16 | prepareMs | 0.059 / 0.064 | 0.060 / 0.063 | 4.921 / 5.151 | 81.71x |
| proof-64 | prepareMs | 0.205 / 0.220 | 0.205 / 0.251 | 55.006 / 55.380 | 267.99x |

## Acceptance

Current ordinary/mandatory cases: 24/24 successful.
Historical refusals and raw/current result enclosures remain in summary.json.

No mandatory-case or contract-check failures.

## Near-zero boundary cases

| Case | Exact V max (approx N) | Exact M max (approx Nm) | Outcome | One-shot ms |
|---|---:|---:|---|---:|
| near-shear-10 | 0.0029286 | 8.001 | accepted | 41.783 |
| near-moment-10 | 0.021898 | 0.021898 | accepted | 40.956 |
| near-shear-20 | 2.861e-06 | 8 | accepted | 40.868 |
| near-moment-20 | 2.1385e-05 | 2.1385e-05 | accepted | 41.952 |
| near-shear-30 | 2.794e-09 | 8 | typed-refusal | 36.856 |
| near-moment-30 | 2.0883e-08 | 2.0883e-08 | typed-refusal | 36.506 |
| near-shear-40 | 2.7285e-12 | 8 | typed-refusal | 36.538 |
| near-moment-40 | 2.0394e-11 | 2.0394e-11 | typed-refusal | 36.313 |
| near-shear-52 | 6.6613e-16 | 8 | typed-refusal | 36.158 |
| near-moment-52 | 4.979e-15 | 4.979e-15 | typed-refusal | 35.844 |

## Proof budget probes

- proof-16: {'isZeroBending': False, 'isZeroMoment': False, 'isZeroShear': False, 'diagnosticMoment': 'Disproved', 'diagnosticShear': 'Disproved'}
- proof-64: {'isZeroBending': False, 'isZeroMoment': False, 'isZeroShear': False, 'diagnosticMoment': 'Disproved', 'diagnosticShear': 'BudgetExceeded'}

## Performance review triggers

No 25% + 2 ms median slowdown in at least two rounds. This is not a performance guarantee.

Record machine/thermal conditions and interpret allocation, per-round variability and all refusals before accepting. No policy change is authorized by this report.
