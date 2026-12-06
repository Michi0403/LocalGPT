# Prospective Python Council trial audit

On December 6, 2026, Codex testing reran the independent stdout calculation for all 51 prompts after correcting the operator manifest's guest metadata. All 51 exact strings and all 51 UTF-8 output digests matched. The audited manifest SHA-256 is `011070753F2E225DD8DCC63FB2CD9EDF6C0B97B559277FDE8E1388BCCEC69F39`. [Audited manifest](VALIDATION-20261206-NUTS-PROSPECTIVE-FAMILIES.json)

The corrected header declares `sandboxProviderId = hyperlight-unikraft`, `languageKey = hyperlight-python` and `runtime = python`. These values match the native provider's registered Python guest. The maintained manifest check passed with the corrected header. [Native guest registration](../../src/LocalGPT/Services/HyperlightUnikraftSessionSandboxProvider.cs), [manifest check](../../tests/Test-NutsProspectiveTrialManifest.ps1)

The reference calculator used the data and rules stated in each exercise. For example, it enumerated committee membership, path choices and domino placements, simulated the Josephus circle and traced jug states by breadth-first search. It calculated exact fractions and half-even decimals where required. It compared its results with the manifest only after calculating all 51. The three replacement cases returned `4` for Josephus, `22` for the segment display, and `479` for Sudoku candidates. The local calculator at `artifacts/validation/prospective-oracle-audit.py` has SHA-256 `EBEFEB893790E2E727EDEBE958F84CCC3C921F8B5A884CEE67CEB2BA794266E8`.

All 51 normalized prompt hashes matched and were distinct. The independent check and the maintained manifest check agreed on 50 assessment tasks, one literal control, two arms and three repetitions, totaling 306 planned Council executions. The sandbox stdout comparison accommodates a final line ending. [Manifest check](../../tests/Test-NutsProspectiveTrialManifest.ps1), [sandbox output digest](../../src/LocalGPT/Services/SessionSandboxExecutionService.cs)

## Semantic comparison

Reviewing the requested operation and result of each prompt found zero restatements of the four supplied training and validation topics.

| Source topic | Closest feature in the prospective prompts | Operation that determines the answer |
| --- | --- | --- |
| Library subtraction and returns | FIFO warehouse sale | Assign the oldest units' costs across differently priced batches. |
| Case-insensitive station-list sorting | Recipe order and Sudoku candidates | Choose among eligible graph nodes by dependency or exclude digits under Sudoku constraints. Neither exercise has case-insensitive names. |
| International Morse | Run-length text, note transposition and seven-segment digits | Count contiguous runs, shift pitches on a chromatic scale, or sum display segments. None requires the Morse alphabet. |
| Gregorian leap years | Shuttle departures | Count intersections of two periodic schedules. The problem contains no dates or leap-year exceptions. |

This comparison covers the four named source topics. Broader training corpora and model pretraining remain unaudited. Each prospective family has one prompt, so the three repetitions measure variation on the same exercise. No provider calls or sandbox receipts were produced by this audit.
