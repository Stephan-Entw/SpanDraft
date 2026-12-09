# DEV-96 Block 2D.2: performance and acceptance investigation

## Scope and reproducibility

This headless investigation used candidate `647a49a451ce93cbfcc35fddf8d3bc10e4e0c4b7`, Block 2C `4972ce3f71668fdc3d502971153c42bc09f6ab14` and Block 1 `498148978f5ca856761c97f291cf203344596785`. The candidate's [CI run](https://github.com/Stephan-Entw/SpanDraft/actions/runs/48278845882) completed successfully for that exact SHA. Its existing [independent acceptance report](../../results/acceptance-dev-96-block-2d-zero.json) remains applicable: 469 tests, 40 cases, 33,228 comparisons and solver hash `3dba69802452e9f2ce32fe71cd732200a2fa19797805e484c6d9acf702abccf4`. No solver source changed here and validation was not repeated.

Machine: Apple M5, 10 logical processors, macOS 27.2.1 (26B131), ARM64, .NET SDK 10.0.403 and runtime 10.0.14, workstation GC. AC power, battery charging, low-power mode off; no debugger or concurrent builds/tests during measurement. Thermal state and other background workload were not instrumented. Results are one-machine evidence, not an SLA.

Run from a checkout containing all three commits:

```sh
python3 validation/investigations/dev96-block2d-performance/summarize.py --verify-reference
python3 validation/investigations/dev96-block2d-performance/test_summary.py
python3 validation/investigations/dev96-block2d-performance/run.py --repo . --output /tmp/spandraft-2d2-new
```

The first prepared build failed because Analysis's project reference did not expose Core, Solver and Engineering types to the probe. `Probe.csproj` adds direct references to those existing projects; the same corrected project and fixtures were used for all revisions. No product project was changed. The reference verifier and three summary tests passed. The runner builds three detached temporary worktrees, cleans up only those worktrees, and measures three cyclically ordered rounds, eight excluded warmups and 20 samples per round. Each reported phase has 60 samples; the nine ordinary inputs dispatched through their intended scalar, coupled and manual routes in each revision. Preparation is separately timed, excludes adaptation, and is not additive to Solve. Total is one Solve plus one Engineering.Analyze. The Block 1 workload lacks the later resultant and strict accuracy contract, so its numbers are not equal-work regressions. Calling-thread allocations are not process peak memory. Boundary calls are isolated one-shot diagnostics, not warmed timing samples.

The focused follow-up applied [diagnostic.patch](diagnostic.patch) only to a temporary copy of the probe, built against the candidate with `FULL_RESULTANTS;CURRENT`, and invoked `accept` for `proof-16` and `proof-64`. It averages ten direct calls to each proof after one call, without timing the complete preparation. This is diagnostic only; direct proof calls may differ from actual dispatch. Its two JSON outputs are included in the archive.

[summary.md](summary.md) and [summary.json](summary.json) contain the full statistics, allocations, per-round medians, acceptance and exact references. [raw-evidence.tar.gz](raw-evidence.tar.gz) contains all nine raw round files, three acceptance files, ten boundary files, manifest and focused diagnostic outputs. SHA-256: `29db74df179cd259141ea67017a0d25352b7f54cb31932b8b56043160ede6610`. The manifest records probe source hashes; additional SHA-256: `test_summary.py` `a8d3acbf86d643ce020f0fde5c1233fd5fc891a83cb07d5ee12f3d22fb498c19`, `reference-values.json` `3db72f068a57ff36478922dbaf737b25f17d507a0fccbdc7aefd6d72f999174f`, `diagnostic.patch` `2f67e44c7903b3eb792fa2ee067c214c197a1207604fd4f394d43b5fe0efb762`.

## Findings

All 24 current mandatory full analyses succeeded and their output certificates passed the independent stored-binary rational contract checks. The two preparation-only cases completed. The independent analytic references and exact ramp/cancellation comparison passed. Block 2C refused the asymmetric balanced spring and all four affine/hinge cases with `IllConditionedSystem` in installed postprocessing; the candidate accepted them. Block 1 accepted the catalog under its older, different contract. No timeouts or unexpected failures occurred.

For current ordinary 1-segment scalar/coupled/manual cases total p50/p95 was 9.119/9.321, 76.945/78.579 and 1.397/1.571 ms; for 14 segments it was 68.220/69.745, 918.014/929.525 and 42.116/43.316 ms. Current vs 2C median total ratios were respectively 1.00, 0.99, 1.05 and 1.01, 0.99, 1.01. No case met the investigation trigger of both 25% and 2 ms slowdown in two rounds. The 14-segment coupled case is dominated by Engineering (909.422 ms median), a substantial absolute cost already present in 2C (916.364 ms); this synthetic probe does not establish UI latency. The asymmetric balanced case cannot be timed as a successful pair against 2C because that revision refused it.

The intentionally demanding heterogeneous proof cases show a preparation cost increase. For 16 sections current p50/p95/max is 4.921/5.151/5.215 ms and median allocation 940,984 bytes, against 2C p50 0.060 ms and 118,448 bytes. For 64 sections it is 55.006/55.380/65.368 ms and 5,888,672 bytes, against 0.205 ms and 413,752 bytes. The separately invoked moment proof was disproved in both; the shear proof was disproved for 16 and exhausted its budget for 64. The focused ten-call diagnostic averaged moment/shear 0.017/5.518 ms and 0.051/61.560 ms respectively, localizing the increased cost to the shear feasibility calculation on these inputs. It does not measure exact operation counts or establish the internal exhaustion reason. Budget exhaustion remains unknown and does not prove zero. These synthetic preparation-only cases do not establish end-to-end impact or common user frequency; no optimization or budget change is justified by this measurement alone.

## Near-zero decision

All six refusals below are `IllConditionedSystem` from installed Engineering postprocessing, with the structured message that the resultant cannot meet the existing accuracy contract; Solve itself is not reported as the refusing stage. The input perturbations are exactly represented. Accepted cases passed exact reference enclosure and the unchanged Engineering output gate. Numerical magnitudes below are independently computed maxima; shear is N, moment is Nm and stress is Pa.

| p | Near-zero shear V; outcome | Near-zero curvature M = V; stress; outcome |
|---:|---|---|
| 10 | 2.929e-3; accepted | 2.190e-2; 2.296e4; accepted |
| 20 | 2.861e-6; accepted | 2.138e-5; 22.42; accepted |
| 30 | 2.794e-9; refused | 2.088e-8; 2.190e-2; refused |
| 40 | 2.728e-12; refused | 2.039e-11; 2.138e-5; refused |
| 52 | 6.661e-16; refused | 4.979e-15; 5.221e-9; refused |

For the shear family, the applied end couples are 16 Nm and the reference bending stress remains about 8.39 MPa; at the first refusal the shear is about 1.75e-10 of the 16 N characteristic force (16 Nm / 1 m). For the curvature family the applied forces are approximately 1,024–3,072 N and the first refused residual stress is 0.0219 Pa; its perturbation is about 1.91e-6 N, or 6.21e-10 of the largest applied force. These are deliberately near-cancelling synthetic models, not evidence that every practical near-zero case is harmless. The trade-off is explicit: the strict relative guarantee refuses a complete engineering result when a physically nonzero residual cannot be certified, even while other fields may be substantial. Whether a future scale-aware contract is desirable is a separate engineering decision before Block 3; this investigation neither changes nor endorses a new threshold.

Block 2D.2 measurement is complete. The near-zero acceptance policy and the observed large proof-preparation cost are findings for a separate decision, not grounds for silently weakening the numerical contract.
