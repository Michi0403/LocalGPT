# Measuring NUTS routing transfer

The original neural comparison ran 306 Councils and found 75 exact guest outputs. It accepted zero functional measurements under its frozen rules. A route could alter the architect's work order, which changed the later source-author request and made the pair ineligible under the original comparison. The policy stayed inactive. The approved-context experiment had its own freeze and assessment. [Original Council trial](VALIDATION-20261206-NUTS-SOURCE-COUNCIL-TRIAL.md) · [Approved-context trial](VALIDATION-20261206-NUTS-CONTEXTUAL-TRIAL.md)

## What the implementation measures

- Train on `council.source-manifest.admission` revision 1. The coordinator records admission when the registered draft function's new manifest is confirmed by a database readback. An attributable proposal rejection supplies a negative label. Ambiguous results stay unscored. This measures a useful intermediate step. The held-out endpoint remains exact stdout from the first attributable isolated guest.
- Freeze `trial.comparison` as `source-planning-input-v1` for the combined planning and authoring role. Compare the prepared first planning request and the other role assignments within each repetition before comparing the guest outcomes. The model may legitimately change the plan and the source. Same-model pairs contribute zero routing gain, even if sampling noise makes their individual results differ. Report planning comparability, actual model switches, and missing guest results separately.
- Pin the actual model digest, host, resource and context settings, Council team and sandbox runtime for each route. Count the same digest on two hosts as one model for the quality comparison. Compare host latency or availability separately. At 50 independent held-out families, the current confidence bound subtracts about 38.4 percentage points from the observed family-average difference. The bound also requires the paired observations and the negative control to complete.

## How to get an effect

1. Run each pinned model on each development task, using the ordinary Council and isolated guest. Record progression from planner reply through manifest admission, source commit, first completed guest, exact stdout and elapsed time. Include deliberately wrong expected-output controls. Use the same task inputs and budgets across routes. Verify the prepared request digests before investing in a large held-out run.
2. Select eligible routes using development results. Check that each can produce comparable, independently evaluable output, and that their exactness differs enough to clear the predeclared threshold. Break down the results by task family. Compare against both the configured deterministic router and the best fixed route at the chosen cost or latency budget. The performance of a development oracle that picks the best observed route per task gives an upper bound on the opportunity. RouterBench and LLMRouterBench use per-query, per-model outcomes to compare routing strategies under common settings. [RouterBench](https://arxiv.org/abs/2403.12031) · [LLMRouterBench](https://arxiv.org/abs/2601.07206)
3. Keep the current ranker for testing a global preference between routes. Add task features only if development results show different models winning on different kinds of tasks. The current ranker encodes the route identity alone. A task-conditioned policy would need features observable before dispatch, such as a predefined task category or fixed prompt embedding. Train and tune those features on development families, then freeze the models, features, threshold and evaluation budget before running new held-out families. RouteLLM demonstrates learning a task-conditioned model preference from paired model results. [RouteLLM](https://arxiv.org/abs/2406.18665)
4. Prefer running both arms on the same held-out inputs. Historical output from only the chosen route leaves its alternative unobserved, and a timed-out guest supplies no stdout verdict. If a future study must use traffic logs, randomize route exposure under a known policy and record the assignment probabilities before relying on off-policy estimators. [Doubly Robust Policy Evaluation and Learning](https://arxiv.org/abs/1103.4601)

The approved-context trial delivered the intended note in its treatment arm but had zero exact treatment and control outcomes. It needs its own functional development gate. A structured-output schema can enforce its one-field JSON shape on a compatible Ollama model. The value inside that field still needs an independent correctness check. [Ollama structured outputs](https://ollama.com/blog/structured-outputs)

## Available Ollama routes

| Host | Ollama | Discovered tags | Pinned model tested | Direct response time |
| --- | --- | ---: | --- | ---: |
| RTX 3060 | 0.40.21 | 59 | `qwen2.5-coder:3b` | 6.62 s |
| M1 Max | 0.40.19 | 110 | `qwen2.5-coder:14b` | 16.78 s |
| RX 7900 XTX | 0.33.3 | 65 | `qwen2.5-coder:14b` | 9.66 s |
| Steam Deck | 0.40.16 | 11 | `qwen2.5-coder:7b` | 5.70 s |

Each host returned JSON on one direct arithmetic probe. Each answer differed from the independently computed result. These are endpoint observations from one request per host. The last known Neo endpoint timed out. The M1 and RX 14B tags use the same model digest, starting `9ec8897f747e`, so they provide an opportunity to compare serving hosts for that model.

## Live development and restart

The rebuilt Windows app used an isolated QA profile and approved project revision. The application SHA-256 was `A5D0288F2ADC1E21037E77C557B861A2DCF29B4EDE2335C581A2DB309A17AE98`. The build completed with six warnings and zero errors. The transfer evaluator, manifest admission, legacy neural comparison and planning-input comparison regressions passed. The checkout already included the install changes from `main` at `fa0552eb`.

The development plan `6DCBBB89D8DFA2997FFE60CDD1CD841957437C1BC973F501BBA16ED4C1A31EB1` fixed four task families, both model revisions and the expected stdout before dispatch. Ordinary Council runs used a 12,000-token context limit, 960 output tokens and the same project and Council team. Initial setup attempts with an incorrect QA project binding and an older assembly were excluded before this plan ran. The table counts only the first manifest admission observation and the first hash-matched Hyperlight Python guest. The experiment required one committed source per Council.

| Route | Council runs | First manifest admitted | Councils with one committed source | Exact stdout | Guest exited with code 1 |
| --- | ---: | ---: | ---: | ---: | ---: |
| RTX 3060 `qwen2.5-coder:1.5b` | 4 | 0 | 0 | 0 | 0 |
| M1 Max `qwen2.5-coder:14b` | 4 | 4 | 4 | 2 | 2 |

The RTX route had three runs with zero committed files and one with two. The two M1 guest exits lacked a stdout verdict. The matrix produced zero pairs with two measurable guest verdicts. The app also estimated some 14B author requests at roughly 18,000 tokens, above the configured 12,000. A shared context budget that fits both routes and a strict single-source development task are priorities for the next screening round. The RTX 3B and M1 14B are candidates to screen for guest coverage. A new endpoint could distinguish a classified program failure from an operational failure if the guest can substantiate that distinction. Such a change would require new versioned scoring and its own freeze.

The approval for training was consumed as Codex testing (`29efca33-f65a-4d1c-8519-432f08357d73`). NUTS trained on six admission observations and validated on two observations from a separate development family. Validation log loss was `0.02424`. The learned admission estimates were 2.4% for the RTX 1.5B route and 97.6% for the M1 14B route. Those probabilities predict manifest admission in this small dataset. The functional endpoint stayed at zero measurable pairs.

With both trained routes eligible, ordinary Council run `0356f271-9800-4410-9efd-82035163260f` recorded `deterministic-configured-role-v1` and selected the same 14B digest preferred by the candidate. The run timed out after route selection and supplied no functional result. A trial of this candidate under those conditions would have no model switches. Keep the configured baseline and screen a broader pool for functional gains. The available model tags include `qwen3-coder:30b`, `qwen3.5:9b`, `qwen2.5-coder:32b` and `qwen2.5-coder:7b`. Use the inventory to pin each revision and guest measurements to determine eligibility.

The test restarted the isolated Kestrel process from PID `16044` to `13284` against the same QA database. Read-only inspection verified an identical policy revision `3d6e4eeaf685570c5f7ae41b2cfbf7af2d37145492bf3fe5c4b4625976263dcc`, dataset SHA-256 `1802120c36326c0294bcbfe78c6c54e4357d63d1ce7e5fae8643410d83a56b76`, all weights and the eight original evidence records. The scope had zero activation decisions before and after restart. The operator-inspection function rejected the AI-chat API path under the catalog policy. The database inspection used read-only access.

After restart, ordinary Council `f193d9c5-c123-464a-9cb7-71bbe6c4d2aa` selected the configured RTX 3060 `qwen2.5-coder:3b` route. The Council completed and committed one Python source. Its hash-matched Hyperlight guest `0359822c-6c81-494e-8ffc-8ffc55d12c4c` exited with code zero and matched the predeclared stdout. This single-arm probe establishes a second route for development screening. The policy stayed inactive, and the probe was outside the training and transfer datasets. The training approval was consumed and six other scoped QA requests were declined as Codex testing. The isolated QA and installed app approval queues each had zero pending requests. [Development and restart receipts](VALIDATION-20261206-NUTS-ROUTING-TRANSFER.receipts.json)
