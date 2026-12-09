# DEV-96 radial contour pruning

Measured on Apple M5, macOS 27.2.1 ARM64, .NET SDK 10.0.403 and runtime 10.0.14 in Release. Run `bash validation/investigations/dev96-radial-pruning/measure.sh` from the target checkout. The script uses the existing 2D.2 model catalog and isolated copies of baseline 442ebdf and its two modified kernel files. It runs each fixture in baseline/candidate/candidate/baseline order. Each process performs four warmups and eight timed samples. Separate instrumented one-shot processes count radial bracket calls and explicit exact rejections. [Raw measurements](measurements.json) include timing samples and matching before/after result snapshots.

| Fixture | Median Engineering ms before → after | Allocations MB before → after | Radial brackets before → after | Explicitly rejected |
|---|---:|---:|---:|---:|
| 14-section coupled | 911.6 → 837.2 | 329.74 → 259.67 | 33,788 → 9,899 | 15,501 (61.0%) |
| 4-section coupled | 261.1 → 231.1 | 95.53 → 71.91 | 9,648 → 2,411 | 4,730 (66.2%) |
| 14-section scalar | 65.8 → 88.5 | 57.45 → 53.78 | 17,904 → 5,170 | 10,100 (66.1%) |

The explicit rejection rate divides rejections by radial evaluations reached (brackets plus rejections). Leaving a losing witness fibre early also avoids later corners, so the total bracket reductions are larger: 70.7%, 75.0% and 71.1%. The scalar control allocates less but takes about 34% longer in this run. Its smaller exact arithmetic workload leaves less time to recover the cost of the new comparisons. The coupled results demonstrate the intended gain, while these short samples do not establish a uniform speedup across contours or solver routes.

For the upper comparison, the previous enclosure is at most `f + 2^-96 |f|`. The signed threshold preserves the previous maximum entry even on a tie. For the lower witness, one exact corner value at or below the incumbent proves that the previous lower enclosure of that fibre could not improve it. Equal lower bounds keep the first candidate in contour order. The existing algebraic bracket runs for unproved exclusions. The focused exhaustive comparison checks the full stress search certificate in both signs, including witness and split count. Analytic comparisons cover cancellation, exact ties and extreme exponents. The independent solver baseline is recorded centrally in [VALIDATION.md](../../../docs/VALIDATION.md).
