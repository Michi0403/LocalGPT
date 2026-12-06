# Baseline and intervention comparisons · 6 December 2026

The current candidate has zero qualifying installed Council comparisons. None of the recorded interventions qualifies for activation. The direct serving pilot below measured responses on an independently named, archived adapter.

| Intervention | Observed result | Decision |
| --- | --- | --- |
| Deterministic fallback | The source tests exercise existing role routing. No matched installed cohort with joined Council and evaluator receipts. | Baseline effect unestimated. |
| Approved contextual guidance | SQLite consent, role/revision scoping and actual outgoing request content were tested. | Request consumption established within the tested transport. Task gain unestimated. |
| Persistent neural policy | The source regression trained a ranking policy on controlled evidence, persisted parameters, reloaded inference and exercised governed trial, activation and rollback. | A real installed candidate still needs independent held-out outcomes. |
| Historical all57 LoRA | Both exact routes returned 500. Reconstruction recovered the original base in every merged tensor. | Zero assessable pairs. Exclude from activation. [Installed diagnostic](VALIDATION-20261206-NUTS-INSTALLED.md) |
| Separate SmolLM2 JSON LoRA | Both endpoints served. The base passed 0/9 and the adapter passed 0/9. | Zero observed gain in this pilot. Both failed the negative control on all three seeds. |
| Combined intervention | No admitted installed comparison with verified task effects. | Gain unestimated. |

## Direct serving pilot

An isolated copy of the archived Ollama QA model store served the SmolLM2 base and the JSON adapter at loopback port 58134, using Ollama 0.40.21. The frozen manifest bound the exact model digests, three tasks, scoring conditions, settings and three seeds. Arm order alternated. The scorer required one complete JSON object with the expected keys and typed values and rejected duplicate keys. Two tasks requested arithmetic and ordering. The control requested an empty array.

All 18 calls produced answers of 22–299 characters. Twelve ended at a stop and six reached the common token limit. Both arms failed all three repetitions of all three tasks. The archived training job had reported a decrease in evaluation loss from 4.19015 to 0.39792 on four examples. These direct responses supply no evidence of improved ordinary Council outcomes. The run did not establish semantic independence from training families. [Frozen pilot](VALIDATION-20261206-NUTS-PILOT-MANIFEST.json) · [Per-request receipts](VALIDATION-20261206-NUTS-PILOT-RECEIPT.json)

## Qualification rule and prior evidence

Schema v1 freezes arm revisions, conditions and prompt digests, the practical threshold, at least 50 independent held-out families, a separate control and three paired stochastic repetitions. Each observed slot requires a distinct later Council run ID and evaluator receipt. Missing observations preserve the denominator. The implementation averages the paired difference by family, applies a two-sided 95% Hoeffding interval for family means in [−1, 1], and requires a positive lower bound, the frozen practical gain and passing controls. The 306 synthetic outcomes in the regression exercise this arithmetic. They contribute zero installed observations. [Implementation at 1e2c4c7f](https://github.com/Michi0403/LocalGPT/blob/1e2c4c7fab9fa5df4cc0c353775a5e3a669e0df5/src/LocalGPT/Services/NutsTransferEvaluation.cs)

In the earlier structured M1 Max trial the base scored 2/4 and the adapter 1/4 at each of five settings. The RTX report's 4/24 and 10/24 came from differently worded task sets. Their difference cannot estimate a paired treatment effect. The historical family attestations and live receiver effects needed for the mandatory 18-step chain are still missing. [Host reports and original revisions](VALIDATION-20261206-NUTS-QUALIFICATION.md)
