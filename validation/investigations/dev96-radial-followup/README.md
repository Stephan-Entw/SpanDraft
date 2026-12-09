# DEV-96 radial arithmetic follow-up

The selected implementation prepares each direction's squared norm once per fibre. If the nonzero fibre direction equals the gradient, the radial square reduces from `R²(d·g)²/(d·d)` to `R²(g·g)` with a positive root sign. The identity avoids a dot product, multiplication and division. The general evaluation reuses the same squared norm and retains the original bracket. The implementation uses this algebraic criterion for every contour and route.

Run `bash validation/investigations/dev96-radial-followup/measure.sh /tmp/dev96-radial-new` from the checkout. The script reuses the 2D.2 probe and reconstructs its four variants in temporary copies. It measures two opposite-order blocks with three excluded warmups and six samples per model and variant per block. The second pass instruments the exact comparison and bracket call counts independently of the timing runs. The final pass compares all resultant and signed stress certificates, including position, side, error bounds, fibres, search tolerances and split counts. Hardware was Apple M5, macOS 27.2.1 ARM64 with SDK 10.0.403/runtime 10.0.14 in Release. [Raw timing, allocation and counter data](measurements.json).

| Engineering median time / thread allocation | Original 442ebdf | Exact pruning 35d3092 | Arithmetic reuse | Combined |
|---|---:|---:|---:|---:|
| Coupled, 14 sections | 900.1 ms / 329.8 MB | 836.1 ms / 259.7 MB | 847.2 ms / 317.8 MB | 723.3 ms / 237.9 MB |
| Coupled, 4 sections | 261.6 ms / 95.5 MB | 231.4 ms / 71.9 MB | 246.6 ms / 92.1 MB | 200.1 ms / 65.7 MB |
| Scalar, 14 sections | 69.4 ms / 57.7 MB | 89.7 ms / 53.7 MB | 61.6 ms / 54.6 MB | 79.6 ms / 49.9 MB |

On the scalar control, 35d3092 made 15,270 exact comparisons per analysis and used 5,170 radial brackets versus 17,904 in the original. The comparison body accounted for approximately 46 ms and 16.8 MB per analysis in the instrumented pass. This does not include threshold construction or shared radicand cost. The combined variant saved 10.5% of comparison calls by taking an additional exact sign shortcut and using the simpler radicand. The same 5,170 brackets remained, and the instrumented comparison body still cost about 44 ms. On the coupled 14-section case, the instrumented comparison body was about 211 ms and 53.2 MB for 35d3092, and 179 ms and 45.9 MB for the combined variant. These inclusive diagnostics include timing overhead and warmup and are not additive to the uninstrumented medians.

Arithmetic reuse improves all three measured models over the original. Its scalar median is about 11% faster than the original. The combined variant remains about 15% slower there despite winning on both coupled fixtures. Select arithmetic reuse alone and remove the candidate-pruning path. The choice avoids dispatch conditions and additional heuristics. The selected source also makes the cached direction immutable, so a record copy cannot invalidate its norm.

The exact bracket and full search comparison tests cover both stress signs, ties, extreme scales and cancellation. Removing the squared norm from the aligned radicand failed the comparison, and the restored calculation passed. The original signed bounds, deterministic witnesses, search budgets and bracket precision are retained. The current independent acceptance is linked from [the validation record](../../../docs/VALIDATION.md).
