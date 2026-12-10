# Coupled solver design

The current contracts are [mechanics](COUPLED_BENDING.md), [solver](SOLVER.md), [numerical verification](NUMERICS.md) and [engineering assessment](ENGINEERING.md).

The completed development plan is available in the [historical revision](https://github.com/Stephan-Entw/SpanDraft/blob/72ed168ef068ae86d4948e257802a4ba8e93dc8f/docs/COUPLED_SOLVER_DESIGN.md). This path is retained for existing source and historical references; it is not an active specification.

<!-- Compatibility anchors for existing deep links. The original sections live at the historical revision above. -->
<a id="1-authority-scope-and-decisions"></a>
<a id="2-existing-implementation-and-reuse-boundary"></a>
<a id="3-dispatch-and-exact-reference"></a>
<a id="31-structural-zeros-and-floating-point-modes"></a>
<a id="4-mechanics-and-analytic-transfer"></a>
<a id="5-supports-releases-and-exact-stability"></a>
<a id="6-authoritative-compliance-and-scaling"></a>
<a id="61-exact-coefficient-formation"></a>
<a id="62-initial-range-policy-deliberately-conservative"></a>
<a id="63-certification-limitation-review-f1"></a>
<a id="7-reduced-system-and-verified-solution"></a>
<a id="8-fields-reactions-and-continuous-output-gate"></a>
<a id="81-exact-reference-scale"></a>
<a id="82-continuous-enclosure-obligation-not-an-endpoint-assumption"></a>
<a id="83-extrema-and-analytic-result-data"></a>
<a id="9-public-integration-and-failure-semantics"></a>
<a id="10-implementation-boundaries-and-review"></a>
<a id="11-implementation-record"></a>
<a id="111-exact-order-and-gradual-arithmetic"></a>
<a id="112-coefficients-and-range"></a>
<a id="113-lemma-l1-bounded-operations"></a>
<a id="114-lemma-l4-si-conversion-of-a-bound"></a>
<a id="115-native-arithmetic-inventory"></a>
<a id="116-exact-comparison-audit"></a>
<a id="117-mechanics-and-reduced-system-block-2"></a>
<a id="118-verified-state-block-3"></a>
<a id="119-fields-reactions-output-gate-and-extrema-block-4"></a>
<a id="1110-extremum-candidates-and-corrections-of-the-block-4-review"></a>
<a id="1111-result-dispatch-and-application-boundary-block-5"></a>
<a id="1112-verification-campaign-block-6"></a>
<a id="12-certified-maximum-of-the-resultant-displacement"></a>
<a id="block-2b-three-resultant-certificates"></a>
<a id="121-result"></a>
<a id="122-pieces"></a>
<a id="123-search"></a>
<a id="124-engineering-resultant-accuracy"></a>
<a id="13-certified-combined-bending-stress"></a>
<a id="131-result-and-meaning"></a>
<a id="132-stress-gradient-and-installation"></a>
<a id="133-represented-geometry-and-support"></a>
<a id="134-search-and-tolerance"></a>
<a id="14-exact-net-loads-of-the-global-path"></a>
<a id="141-net-data"></a>
<a id="142-excitation-range-and-acceptance-changes"></a>
<a id="143-proved-zeros"></a>
