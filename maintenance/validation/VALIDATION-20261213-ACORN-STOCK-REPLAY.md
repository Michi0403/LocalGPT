# Independent stock calculation on the December 12 workbook proposals

**Of 65 proposals that LocalGPT 8.4.9 could send for review, 22 failed an independent check against the stock movements.** Twelve of these proposals reported zero Poppy packs on the incoming case. The wording “No Poppy packs left” can mean either that nothing went out or that nothing remained. The observed answers are consistent with that ambiguity. They do not establish its cause.

## Method and results

This is retrospective calibration. The [movement ledger](../../tests/NutsCaseAccounting/StockLedger.json) transcribes opening stock, receipts, removals and presentation requirements from [revision 1](NUTS-ACORN-WORKBOOK-STOCK-V1.json). It contains no closing balances. The test verifies the exact scenario and run plan, replays all 320 terminal receipts, and applies the production proposal and typed cell checks. For the reviewable proposals, a separate calculation adds receipts to opening stock and subtracts removals. It checks row order and labels, numeric cells, worksheet name and SUM coverage. A mismatch between its verdict and the archived grade stops the audit.

| Result among reviewable proposals | Supplier receipt | Customer shipment |
| --- | ---: | ---: |
| Matches quantities, labels and formula | 11 | 32 |
| Wrong table dimensions | 3 | 2 |
| Aster count unchanged after sale | 1 | 0 |
| Poppy count zero | 12 | 0 |
| Poppy count equal to receipt alone | 2 | 0 |
| Incorrect total formula | 0 | 2 |
| Total reviewed offline | 27 | 38 |

The original run had 43 exact results across 320 planned cases. The 255 cases outside this table include nine ungraded failures, 34 proposals with an envelope but unsupported cells, and 212 other graded responses. The production checks selected the 65 proposals in the table, so their success rate does not estimate overall quality. No candidate was repaired, delivered, graded again in the application, or entered into training.

## Wording control for a future calibration

[Revision 2](NUTS-ACORN-WORKBOOK-STOCK-V2.json) keeps the scenario ID and replaces the ambiguous sentence with “No Poppy packs were sold, shipped or otherwise removed from stock.” The first prompt and revision number are the only changes. The outgoing case remains a control. Both definitions passed the production scenario freeze and the movement calculation. Revision 2 has not been dispatched.

| Revision | Application scenario SHA-256 |
| --- | --- |
| 1 | `5F27CF2BAAE71DD6BFDCE606540D4D7D5BE385B92B928CE81235B54A9FF94643` |
| 2 | `A560BE6E68603EDF438DE73F0B81B82C19DB843AB102B31B3A97D66BC0AA3EF3` |

For the next comparison, pair both prompts on identical route revisions, settings and budgets. Alternate order across routes. Report gains and losses, missing pairs, calls, elapsed time and the unchanged case separately. Treat this as a check of wording. Keep these cases out of held-out learning evaluation. A task-level workbook repair still needs an independent source available during ordinary work, the original and revised proposals, a bounded retry and a fresh review of any changed effect. The assessment ledger and its scores must stay outside that loop.

## Reproduction

From the checkout after building NutsCaseAccounting in Release, run the following read-only checks.

```sh
suite=tests/NutsCaseAccounting/bin/Release/net10.0/NutsCaseAccounting.dll
sourceFile=maintenance/validation/NUTS-ACORN-WORKBOOK-STOCK-V1.json
revision=maintenance/validation/NUTS-ACORN-WORKBOOK-STOCK-V2.json
ledger=tests/NutsCaseAccounting/StockLedger.json
run="$HOME/Library/Application Support/LocalGPT/BenchmarkEvidence/8fd6323bfdeb48b8961ed1cd8747578f"
dotnet "$suite" --check-stock-revision "$sourceFile" "$revision" "$ledger"
dotnet "$suite" --replay-direct "$run" "$sourceFile" --plan-sha256 d88b6fb538239012436e8d031d4fb2124cc34fb5d7f6c6be050d89b90abd5c97 --stock-ledger "$ledger"
```

The normal accounting suite also passed new quantity, label, order, worksheet, layout, formula, calibration-only and conflicting-verdict controls. Separate temporary changes to the revision, sheet name, second case name, held-out flag, issued count, omitted count and original scenario bytes were rejected.
