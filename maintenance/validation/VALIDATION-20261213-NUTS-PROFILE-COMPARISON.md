# Direct NUTS calibration by route and budget

The [pinned replay](ACORN-ZERG-CHECKPOINT.md#direct-evidence) through 05:48:56 UTC on December 13 found 23,517 final cases and one unfinished case in the 56,800-case run. All 23,517 were on the first endpoint, with 99 planned routes and 35,145 cases. Of these, 23,329 had grades and 188 ended without a grade. No receipts had arrived for the 61 routes and 21,655 cases on the second endpoint. These are provisional counts.

The separate stock workbook run matched its terminal report. The first endpoint had 32 correct among 198 final cases, including three ungraded cases. The second had 11 correct among 122, including six ungraded cases. Of the 65 proposals eligible for review, 43 were exact. The replay dispatched none.

## Matched comparison

The first 66 complete routes had one consistent recorded identity per route across all five profiles and 71 tasks. Each row below uses the same 4,588 route-task pairs. A further 98 of 4,686 pairs lacked a grade at one or more settings and were excluded at every setting. HTTP failures, repetition stops and timeouts remain in the full endpoint totals. Invalid format and wrong content are graded failures.

| Context / output tokens | Correct | Invalid format | Gained (from invalid format) | Lost | Routes up / same / down | Calls | Summed attempt ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 2,048 / 128 | 2,412 | 581 | — | — | — | 4,590 | 20,682,874 |
| 9,728 / 352 | 2,465 | 509 | 72 (62) | 19 | 2 / 61 / 3 | 4,591 | 18,501,872 |
| 17,408 / 576 | 2,466 | 502 | 6 (1) | 5 | 3 / 61 / 2 | 4,592 | 18,517,208 |
| 25,088 / 800 | 2,468 | 502 | 3 (0) | 1 | 2 / 63 / 1 | 4,591 | 18,242,443 |
| 32,768 / 1,024 | 2,467 | 502 | 1 (0) | 2 | 1 / 63 / 2 | 4,592 | 18,992,723 |

Gains and losses compare the final grade of a pair with the preceding row. The route columns compare total correct answers per route. Calls and durations include retries on the matched pairs. Summed durations do not measure wall time. These profile comparisons are separate from recoveries within a single case.

The first increase gave a net 53 more correct answers. One route gained 59, consistent with the [earlier single-route observation](VALIDATION-20261212-ACORN-GRAFT-NUTS-FEEDBACK.md#matched-deepseek-r1-8b-results). The other 65 routes together lost six. Higher settings produced little further change in the aggregate. Context and output varied together in a fixed order. The sample is calibration data from one endpoint, so it cannot establish a learned improvement, isolate a token limit or justify a global default change.

## Reproduction and follow-up

Run the two commands under [Direct evidence](ACORN-ZERG-CHECKPOINT.md#direct-evidence). The live cohort will grow. The CLI labels calibration separately from held-out runs and numbers endpoints in plan order. It only compares matching profile sequences with stable GPU settings, nondecreasing context and strictly increasing output. A second calculation over the original receipts reproduced the matched counts, adjacent transitions, route changes, calls and durations. The Release NutsCaseAccounting controls also passed for blocked routes, duplicate terminal profiles, missing receipts, identity drift, interrupted calls, different runtime settings and offsetting gains and losses.

Continue reconciling receipts through the terminal report. For a prospective test, vary the two token limits independently on fresh families, counterbalance execution order and keep the model revision and host fixed. Preserve the separate review, training and policy activation decisions.
