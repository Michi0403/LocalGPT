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

At 11:10:39 UTC LocalGPT completed one approved fit in one attempt. The CPU ranker used 12 development labels, four hidden units, 80 epochs, learning rate 0.05 and seed 20261217. The Radeon ran the Council inference that supplied the labels. Reconciliation matched all 16 original receipts to their saved splits and reproduced both SHA-256 digests and the loss from the saved weights. The policy remains inactive. No base model weights changed.

| Candidate | Dataset | Diagnostic validation log loss |
| --- | --- | ---: |
| `73bc83c8b0db` | `b0a2dd8c1826` | 1.558925 |

The candidate was overconfident on these four validation labels. It estimated a 98.45% chance of parseable JSON for 0.5B and 84.91% for 1.5B. Each passed one of two checks. As a descriptive comparison, predicting the overall development pass rate of 11/12 for every response gave lower log loss (1.285959). That comparison does not measure the performance of the default Council router.

Only one development response failed the JSON check. Neither model produced an admitted validation manifest. This small sample cannot establish suitability for routing. Independent held-out qualification still requires fresh families, negative controls and repeated strategy comparisons under the [ACORN and ZERG specification](../ACORN-ZERG-SPECIFICATION.md).

[Direct NUTS calibration](VALIDATION-20261217-RX-NUTS-CALIBRATION.md) remains at 7,454 final RX positions and 64,254 across all three hosts, including the separately reconciled interrupted route. None of the 16 Council submissions contributes to the calibration grid.

## Separate chat baseline check

At 11:27 UTC an exploratory Council run finished in 86.719 seconds. Both Qwen revisions matched the original digests. Ollama reported the full allocation of each model in VRAM at 32,768 context tokens. The run produced no NUTS selection receipt. The chat client had wrapped the task in its standard instructions, so comparing the entire rendered prompt with the goal failed. This single submission is excluded from all splits and will not be replayed.

The RX change recognizes a single intact user message through the chat request builder. It checks the goal and rendering again at selection time and distinguishes that input in the conditions digest. A disposable SQLite test verifies the saved digest and rejects copied framing, earlier turns, modified text, extra content and attachments. These checks use synthetic data.

LocalGPT preserved the supplied team and saved the reviewed role change under a new team key. The new team did not use the coordinated source workflow. The original candidate cannot be evaluated under that different scope. Qualification still needs a matching team, eligible routes, an observed selection and an independent frozen trial. No held-out result or activation is claimed.

## Windows configuration regression

The isolated RX profile needed an additional coordinated file-work route for the custom team. On two attempts the Data Management editor reported success while the original three routes remained in SQLite. No Council request was submitted during these checks.

On the Windows Release build with the editor fix, saving an untouched record showed “No changes to save.” Editing the multiline JSON and saving once retained the original three routes and added only the reviewed fourth route. The entire value matched after reopening the page. A separate read-only SQLite check verified the route list before and after restarting the idle test app. The supplied team and its permissions stayed unchanged.

For Mac regression testing, use a disposable profile. Select an existing multiline value, save without edits, then paste a changed value and save. Reopen the record in a fresh session and compare the full text. Confirm protected fields still require review after each change. These editor checks do not qualify a policy or contribute assessment cases.

## Live chat and the composite client

At 12:35 UTC a fresh RX task entered the coordinated source workflow and finished in 40.399 seconds. Both Qwen revisions were fully resident in VRAM at 32,768 context tokens. The selected architect was the 1.5B route. Its first manifest passed JSON parsing but failed admission. No guest ran. The Council reported a prompt and goal mismatch and recorded no neural selection. This exploratory submission stays outside the training and evaluation sets and must never be resubmitted.

The original test started at the Council client. The interactive path also uses the composite client, which adds local system instructions before the Council renders the user's goal. A fresh request could fail the single-message check even when its rendered text matched the goal exactly. The RX fix records the original turn shape before enrichment and checks the full user text after budgeting. Caller-supplied system messages, uploads, edited goals and previous turns still disqualify the request.

For Mac review, include the composite and streaming cases in the offline neural checks. The streaming fixture stops at unavailable-route preflight. It needs no model, live approval or guest. A synthetic pass does not establish a live baseline. RX must obtain a selection receipt under the exact training conditions before registering guest families.

On Windows, the isolated Release builds with and without the benchmark fixtures passed on the first revision of the fix over `585b4ca3`. All eight offline modes passed, including the composite and streaming checks, mixed-runtime rejection, strategy drafts, transfer arithmetic and the two workspace scenarios. These checks contribute zero live assessment positions.

## Live selection and guest evidence on Windows

The integrated RX build `8876332e` over `9fc819cb` passed both Release builds and the eight offline modes. In an isolated chat the baseline selected Qwen2.5-Coder 1.5B from the two pinned Q4_K_M routes. Its receipt matched the original goal and settings. The probe took 43.909 seconds. Three planning responses parsed, including two bounded recoveries. None passed admission, so the probe supplied no guest result.

Before the next runs we registered eight development and four diagnostic families with fixed stdout digests. Both routes used the local RX endpoint with 32,768 context and 4,096 output tokens. The sampler observed full VRAM allocation for both models. Council times include concurrent developer build activity and are unsuitable for speed comparisons.

| Development case | Selected Qwen2.5-Coder | Council seconds | Result |
| --- | --- | ---: | --- |
| 1 | 0.5B | 392.287 | Two files violated the single-file contract. Recovery ended after clarification. No guest execution or label. |
| 2 | 1.5B | 33.532 | First plan admitted, one source commit, one inspection schema failure. One reviewed Hyperlight Python execution exited successfully and matched the preregistered stdout digest. |
| 3 | 1.5B | 53.982 | First plan admitted. One committed file, one inspection schema failure. First guest execution passed. |
| 4 | 1.5B | 58.508 | First plan admitted. One committed file, one inspection schema failure. First guest execution passed. |
| 5 | 0.5B | 55.665 | Four planning responses. Three parsed, one failed formatting. The first admission verdict was missing and the next three were negative. No guest execution or label. |
| 6 | 0.5B | 34.507 | All four planning responses parsed. Three admissions failed and one was ungraded. No guest execution or label. |
| 7 | 1.5B | 44.083 | First plan admitted. One committed file, one inspection schema failure. First guest execution passed. |
| 8 | 0.5B | 153.296 | Two rejected plans followed by an admitted C# project with two files. Recovery ended after clarification. No eligible guest execution or label. |

Each scored case has one consumed approval, one execution, one bound training effect and one matching evidence row. The selected model, source author, project revision and source receipt agree. The guest used protocol 0.19.1. The inspection format failures concern separate Council responses. Only execution against the frozen stdout digest supplies a guest label. These are development observations. They add no direct NUTS positions, held-out scores or policy activation.

The eight development cases produced four correct first executions on 1.5B, zero guest retries and no graded guest failures. The four 0.5B cases never reached eligible execution. The ranker requires at least two training routes and both outcomes. This split cannot train a guest policy. Keep the four reserved diagnostics out of training.

Before any diagnostic dispatch we fixed a secondary exploratory measure using the first recorded manifest admission per Council. Omit a missing verdict even if a later response is graded. Five first verdicts were positive, two negative and one ungraded. The eight families had eight additional planning responses in total. The first 0.5B case illustrates why admission alone cannot establish program correctness. It admitted two files for a one-file task.

## G01 diagnostic split and exploratory fit

All twelve families reached a terminal decision. Each diagnostic first planning response parsed. Five additional plans included one format failure. Three committed drafts each had a separate inspection schema failure. No guest execution was retried.

| Diagnostic | Qwen2.5-Coder | Council seconds | First admission | Guest result |
| --- | --- | ---: | --- | --- |
| 1 | 0.5B | 76.545 | Rejected | Four rejected plans. No guest label. An automatic child without a mutation was excluded. |
| 2 | 1.5B | 40.052 | Missing | Later admission. A comments-only draft exited successfully with empty output and failed the stdout check. |
| 3 | 0.5B | 43.718 | Accepted | Correct output. An unused math import separately violated the instructions. |
| 4 | 1.5B | 74.080 | Accepted | Correct output. The single file was in a subdirectory. |

Across both splits six first executions matched, one was wrong and five cases had no eligible program. The guest training split still lacks an eligible 0.5B example and a graded failure. The diagnostic executions remain excluded from fitting. Auto GPU kept both models fully resident during observed inference. Development and the first two diagnostic timings include overlapping Windows build work.

The secondary fit used the first admission verdict from each family. We fixed this measure after development started and before diagnostic dispatch. One missing verdict per split was excluded. The isolated LocalGPT training operation ran once, with four hidden units, 80 epochs, learning rate 0.05 and seed 20261217. Recomputing predictions from the stored weights reproduced diagnostic log loss 0.522110 on three labels, compared with 0.641902 for the constant development rate of 5/7. This small exploratory result measures planning only. Candidate `ef210e03982bba4d4d4be7d84ddae6e5b7cfd56669db4da67dc33dd26611fcb6` remains inactive. No held-out qualification, base-model training or release claim follows from it.

## G02 programming results

The second plan registered six new development families and two diagnostics before dispatch. The same two Q4_K_M revisions, 32,768 context tokens, 4,096 output tokens, role and single-file guest rules apply. Council time includes internal recovery and any wait for guidance. It excludes later guest approval and execution. Windows build work overlapped this batch. The table gives primary attempts only.

| Case | Split | Qwen2.5-Coder | Council seconds | Failed JSON checks / plans | Guest result |
| --- | --- | --- | ---: | ---: | --- |
| Clock | Development | 0.5B | 90.274 | 2/4 | No admitted plan |
| Squares | Development | 0.5B | 33.483 | 0/4 | No admitted plan |
| Circular | Development | 1.5B | 52.834 | 0/4 | Wrong output |
| Basin | Development | 0.5B | 57.805 | 1/4 | No admitted plan |
| Routes | Development | 0.5B | 100.822 | 1/4 | Two files, no eligible script |
| Modulus | Development | 1.5B | 44.467 | 0/3 | Empty output |
| Coins | Diagnostic | 1.5B | 45.184 | 0/1 | Correct first execution |
| Temperatures | Diagnostic | 0.5B | 275.062 | 3/4 | Two files, no eligible script |

Eight initial planning responses and twenty additional planning responses yielded seven failed JSON checks. The two multi-file cases also failed eight file schema checks between them. Each of the three eligible programs failed its separate inspection schema check. All three ran once in the approved guest with exit code zero. None was retried. Automatic recovery started three separate child Councils for Clock, Squares and Basin. None delivered a guest label. These are excluded from primary counts. Held work stays closed to automatic replay.

The audit matched 20 distinct primary runs against the two registrations, model revisions, original splits and guest receipts. The 14 development cases yielded four correct executions, two wrong answers and eight without a guest label. The six diagnostics yielded three correct, one wrong and two without a guest label. The only graded 0.5B execution was a diagnostic. Moving it to development would leak evaluation data. There is still no two-route guest fit or held-out result.

G03 registers eight distinct new families with an explicit one-key file manifest example. The example supplies no implementation or expected result. The six development and two diagnostic assignments were fixed in advance. Any pooled fit must preserve the original splits across all three plans. The changed wording limits comparisons between batches.

## Third guest batch · G03

The same revisions, token limits, role and guest rules apply. Ollama reported both models entirely in VRAM. Windows build work overlapped some development runs. Council durations include internal recovery and exclude subsequent guest review and execution.

| Case | Split | Qwen2.5-Coder | Council seconds | Failed JSON checks / plans | Guest result |
| --- | --- | --- | ---: | ---: | --- |
| Vowels | Development | 1.5B | 40.172 | 0/1 | Empty output |
| Triangle | Development | 0.5B | 33.462 | 1/3 | No admitted plan |
| Distance | Development | 0.5B | 45.581 | 0/3 | No admitted plan |
| Upper | Development | 0.5B | 64.126 | 1/3 | No admitted plan |
| Ascending | Development | 1.5B | 105.735 | 0/1 | Correct first execution |
| Factorial | Development | 0.5B | 35.830 | 0/3 | No admitted plan |
| Alternating | Diagnostic | 1.5B | 25.695 | 0/2 | Correct first execution |
| Binary | Diagnostic | 0.5B | 44.518 | 0/3 | No admitted plan |

Eight first plans and eleven additional plans produced two failed JSON checks. Three programs passed the file schema check and failed the separate inspection schema check. Each ran once after review with exit code zero. There were two first-execution passes, one wrong answer, five ungraded cases and no guest retries.

All 28 primary runs now match their registrations, original splits and revision identifiers. The audit verified 13 guest labels against their approvals and output hashes on one guest runtime. Development yielded five correct, three wrong and twelve ungraded. Diagnostics yielded four correct, one wrong and three ungraded. All twelve 0.5B development cases lack an executable label. The single correct 0.5B diagnostic remains reserved. The two-revision guest ranker cannot train from this pool. No held-out qualification or activation took place.

Eight 0.5B development planning replies included both C# example paths from the built-in planning instructions despite requests for Python. Two of those plans were admitted. This observation alone does not establish cause. A changed instruction or build requires a separate evaluation.

## Separate development registration with Qwen2.5 Coder 1.5B and Qwen2.5 3B

The next registration reserved eight development families and four diagnostic families. The first development case selected Qwen2.5 Coder 1.5B. Its first manifest passed JSON and admission checks. File and inspection schemas passed. The single approved Python guest execution exited with code zero and matched the registered output hash. There were no guest retries. The separate .NET build review reported no build target for this Python source. Council elapsed time was 5,071.638 seconds including approval waits, so it cannot serve as a model latency measurement.

The isolated app was rebuilt to keep unrelated help replies out of Council briefings. This changed the assembly identity used in the conditions fingerprint. The second submission selected Qwen2.5 3B but did not bind to the original registration. Four JSON checks passed, no source was admitted and no guest ran. Both routes were resident in GPU memory at 32,768 context. One Windows engine sample reached 99%. The submission is excluded from training and will never be repeated. The ten unsent cases are held. A new registration needs fresh families and the current build identity.

This leaves one verified guest pass under the new pairing. No held-out evaluation, policy activation or model-weight training is implied.

## G05 · Fresh cases on the rebuilt Windows host

The new registration covers eight development and four diagnostic families. The first selection matched the registered build, conditions, prompt hash and route revisions. The previous registration stays closed to new submissions on this build.

| Case | Split | Selected model | First JSON check | Further checks | Format failures | Council seconds | Guest result |
| --- | --- | --- | --- | ---: | ---: | ---: | --- |
| Divisors | Development | Qwen2.5 3B | Pass | 3 | 0 | 844.604 | Ungraded, no admitted program |

The Council recorded 17 steps and one error. No draft or guest execution followed the four valid JSON replies. There were no guest retries, verified passes or verified wrong answers. All provider steps recorded 32,768 context and 4,096 maximum output tokens. None returned separate thinking content. Ollama reported the full allocation of both Qwen2.5 3B and Qwen2.5 Coder 1.5B in VRAM at the sampled times. These samples measure residency only. The elapsed time covers the whole Council run. The eleven unsent cases remain separate from any future independent held-out evaluation.
