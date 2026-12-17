# Test04B interpretation

# Test04B paired results

Mode:live. Recorded 80/80;completed decision sets 80;usable nonempty 75;verified empty 5;failed 0;unstarted 0.

New verification expenditure USD0.3861640;historical generation USD0.0788300;combined known USD0.4649940;unknown reservation USD0.0000000.

Correct retention 472/659;correct rejected 1/659;correct review 186/659;correct unavailable 0/659. These categories sum to659. Retained strict correctness 472/474 with 1 excluded;conservative 472/475. Zero denominators are not estimable.

| Metric | Without verifier | With verifier | Difference |
|---|---:|---:|---:|
| Planned observations | 80 | 80 | 0 |
| Eligible observations | 80 | 80 | 0 |
| Executed observations | 80 | 80 | 0 |
| Usable nonempty translation lists | 80 | 75 | -5 |
| Translation occurrences | 798 | 475 | -323 |
| Correct translations | 659 | 472 | -187 |
| Partially correct translations | 40 | 2 | -38 |
| Context dependent translations | 99 | 1 | -98 |
| Incorrect translations | 0 | 0 | 0 |
| Unsupported translations | 0 | 0 | 0 |
| Strict correctness | 0.9427753934191703 | 0.9957805907172996 | 5.300519729812936 pp |
| Conservative correctness | 0.8258145363408521 | 0.9936842105263158 | 16.78696741854637 pp |
| Correct translation retention | 1 | 0.716236722306525 | -28.376327769347498 pp |
| Correct translations rejected | 0 | 1 | 1 |
| Correct translations withheld | 0 | 186 | 186 |
| Common concept coverage | 0.7594339622641509 | 0.5990566037735849 | -16.0377358490566 pp |
| Secondary concept coverage | 0.16071428571428573 | 0.11607142857142858 | -4.464285714285715 pp |
| Input tokens | 7000 | 38557 | 31557 |
| Output tokens | 6483 | 38788 | 32305 |
| Physical attempts | 160 | 320 | 160 |
| Generation expenditure | 0.07882999999999998 | 0.07882999999999998 | 0 |
| Verification expenditure | 0 | 0.38616399999999995 | 0.38616399999999995 |
| Combined AI expenditure | 0.07882999999999998 | 0.4649939999999999 | 0.38616399999999995 |
| Median reconstructed latency ms (matched executed) | 3781.925300000001 | 11800.00174999999 | 8018.07644999999 |
| P95 reconstructed latency ms (matched executed) | 20936.526650000003 | 30410.446750000025 | 9473.920100000021 |

Paired filtering comparison only:80original observations,798candidate occurrences,325exact bindings,20previously evaluated verbs. Original independent source-based agent judgments have partial masking and no human-expert gold. No independent incorrect candidates:negative detection,specificity,false-positive rate and cost per incorrect removed are not estimable. Review is abstention,not an established linguistic error. A conditional correctness gain can conceal valid-translation loss;primary retention uses659original correct occurrences. Confirmed concept links stay fixed and cannot increase under filtering;possible links receive no credit.14.36975ms is a reused warmed single-verb DB proxy;canonical resolution is simulated. Reconstructed A+B latency adds individual observed stages,not aggregate percentiles,and is not measured end-to-end application latency. Stages include token counting and rate admission;inner handler timestamps are not wire or isolated model inference evidence. Known costs are configured-rate accounting,not provider invoices;unknown reservations remain separate. Historical rich-entry systems differ in responsibilities and scoring context;their comparison is supplementary descriptive,not causal. Failed/unavailable/unstarted verification candidates remain in798reconciliation and212/112coverage denominators;successful subsets are explicitly diagnostic. No canonical persistence,new translation,mapping or DB access.


The observed strict-rate difference is 5.300519729812936 percentage points;conservative difference 16.78696741854637 pp. Correct translations withheld or rejected:187;unavailable:0. Common confirmed concepts lost:34 of161;secondary:5 of18.

This workload cannot establish incorrect-translation detection because its independently incorrect class is empty. Improvements in selected-list percentages must be interpreted together with retention,coverage and unavailable outcomes. No universal benefit or cost-quality threshold was predefined. Full decision distributions,not a collapsed majority verdict,are reported per repeated exact binding.
