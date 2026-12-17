# RX 7900 XTX · ACORN and ZERG policy evidence

On 17 December 2026, an isolated LocalGPT 8.9.1 profile recorded 16 original Council submissions on Windows. The Program architect role in `program-compiler-team` used one local Ollama route at a time. Six development families and two separate diagnostic validation families each ran once per model. The same family never appears in both sets.

## First planning response

The primary outcome is whether the first source manifest parses as JSON under `council.source-manifest.json` revision 1. This measures format only. Every submission has a first verdict. Semantic correctness and execution success remain unscored. Median time runs from Council intake to that first verdict, including orchestration. Additional verdicts count internal planning attempts after the first within the original run.

| Set | Qwen2.5 Coder | First JSON pass | First format failures | Missing | Additional verdicts | Median time |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Development | 0.5B | 6/6 | 0 | 0 | 12 | 7.131 s |
| Development | 1.5B | 5/6 | 1 | 0 | 7 | 10.727 s |
| Diagnostic validation | 0.5B | 1/2 | 1 | 0 | 5 | 8.530 s |
| Diagnostic validation | 1.5B | 1/2 | 1 | 0 | 6 | 24.155 s |

Ollama 0.33.3 reported full ROCm placement at 32,768 tokens on the Radeon RX 7900 XTX with 24 GB VRAM and 64 GB system RAM. The 0.5B route (`4ff64a7f502a`) offloaded 25/25 layers with 2,823,542,537 bytes in VRAM. The 1.5B route (`d7372fd82851`) offloaded 29/29 layers with 3,691,732,008 bytes in VRAM.

## Can the planner use the manifest?

The separate admission check became an exploratory measure after eight development submissions. It did not supply the labels for training. A missing verdict stays unknown.

| Set | Qwen2.5 Coder | First accepted | First rejected | First missing | Final accepted | Final rejected | Final missing |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Development | 0.5B | 0 | 2 | 4 | 0 | 5 | 1 |
| Development | 1.5B | 3 | 3 | 0 | 5 | 1 | 0 |
| Diagnostic validation | 0.5B | 0 | 2 | 0 | 0 | 2 | 0 |
| Diagnostic validation | 1.5B | 0 | 2 | 0 | 0 | 2 | 0 |

One 0.5B validation submission produced a second internal Council run in the same conversation. All child observations were excluded, including four JSON verdicts. A 1.5B validation case raised a gateway health warning and remained in the sample. No submission was replayed. The profile retained generated drafts locally. Three requests to execute generated code were declined.

## Decision and scope

As of 11:07 UTC, LocalGPT is waiting for human approval of one candidate policy fit using the 12 development labels and four diagnostic validation labels. The recipe uses four hidden units, 80 epochs, learning rate 0.05 and seed 20261217. The ranker fits on CPU. The Radeon ran Council inference. No policy has been activated and no base model weights have changed.

Only one development response failed the JSON check. Neither model produced an admitted validation manifest. This small sample cannot establish suitability for routing. Independent held-out qualification still requires fresh families, negative controls and repeated strategy comparisons under the [ACORN and ZERG specification](../ACORN-ZERG-SPECIFICATION.md).

[Direct NUTS calibration](VALIDATION-20261217-RX-NUTS-CALIBRATION.md) remains at 7,454 final RX positions and 64,254 across all three hosts, including the separately reconciled interrupted route. None of the 16 Council submissions contributes to the calibration grid.
