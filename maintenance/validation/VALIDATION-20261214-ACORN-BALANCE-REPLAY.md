# Stock balance review on the completed calibration

On December 14 the 8.7.3 balance checker corrected **15 of the 22 incorrect reviewable proposals** from the [December 12 stock calibration](VALIDATION-20261213-ACORN-STOCK-REPLAY.md). It kept all 43 correct proposals intact and declined the remaining seven. The original 320 receipts and their grades are unchanged. This was an offline simulation on copies. No model was called, no workbook was sent for approval and no delivery or learning success was recorded.

## Results by host and task

| Endpoint | Task | Eligible | Originally matched | Newly matched | Refused | Matched after review |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| 1 | Supplier receipt | 19 | 9 | 9 | 1 | 18 |
| 1 | Customer shipment | 26 | 23 | 0 | 3 | 23 |
| 2 | Supplier receipt | 10 | 2 | 6 | 2 | 8 |
| 2 | Customer shipment | 10 | 9 | 0 | 1 | 9 |
| Both | Both tasks | 65 | 43 | 15 | 7 | 58 |

Each successful correction changed one quantity. Twelve proposals gave zero, two copied the amount received and one left the opening stock unchanged. All 15 were on the supplier receipt task, whose original wording was ambiguous. Five layout errors and two incorrect total formulas were refused. There were no remaining mismatches among the accepted copies. The other 255 planned cases lacked a reviewable proposal. They include nine ungraded failures and remain outside the balance check.

The [replay](../../tests/NutsCaseAccounting/StockBalanceReplay.cs) passes only item names and opening, received and issued quantities to the existing policy along with the proposal. The independent stock diagnostic checks the returned sheet, headers, labels, order, quantities and formula. A separate comparison verifies that only the reported column B cells changed. Rechecking an accepted copy must produce identical content and no further corrections.

Two fresh processes produced identical output. All original run files had unchanged checksums. The existing `--replay-direct` command produced its previous output byte for byte. A mismatched ledger pin, plan pin, scenario revision and a copy with only the plan each failed closed. Synthetic checks also covered a changed sheet name despite corrected arithmetic, a refusal, a missing change address, an unexpected non-cell change and the original proposal remaining intact.

## Implications for qualification

The observed difference was 15 additional matching proposals in 320 planned cases, or 4.69 percentage points. All of it came from deterministic validation of one exposed task. It cannot be credited to a learned routing decision. These two tasks do not supply independent held-out families, even though several models and hosts attempted them.

For the next development comparison, keep the same balance checks, execution budget and receiver verification in all arms. Measure whether the chosen author can produce an eligible typed proposal and whether the complete service ultimately delivers the correct workbook. Keep the two outcomes separate. An approval, a model answer or an ungraded team observation alone cannot verify the business effect. The [stored workbook link](VALIDATION-20261214-WORKBOOK-EVIDENCE.md) verifies delivery of the approved content. An independent task-specific verifier still needs to check that content against the requested result.

Before any held-out dispatch, record actual route and policy revisions, action and time limits, scoped training provenance, fresh families, mandatory refusal controls, assignment order and the independent verifier identities. Include comparable authorization for each consequential operation. Preserve failed, missing and unmeasured outcomes. Require new family review and exclude the original stock cases, the wording variant and their paraphrases.

The [three-strategy evaluator](../../src/LocalGPT/Services/NutsStrategyComparison.cs) applies a simultaneous radius of `sqrt(2 × ln(120) / families)`. With 50 assessment families, one mandatory control and three repetitions per strategy, 459 slots would be required and the radius would be about 0.438. A measured gain of exactly 0.10 can only clear the positive lower bound at 958 or more independent families. The [boundary controls](../../tests/NutsTransfer/StrategyControls.cs) verify 957 and 958. A separate power calculation still requires development data. No workbook strategy trial was frozen or authorized.

## Reproduction

Build the current Release application and NutsCaseAccounting against the same binaries. Use the original calibration evidence locally. The ledger digest below covers the checked-in bytes, including line endings.

```sh
suite=tests/NutsCaseAccounting/bin/Release/net10.0/NutsCaseAccounting.dll
run="$HOME/Library/Application Support/LocalGPT/BenchmarkEvidence/8fd6323bfdeb48b8961ed1cd8747578f"
dotnet "$suite" --check-stock-balances "$run" maintenance/validation/NUTS-ACORN-WORKBOOK-STOCK-V1.json \
  --plan-sha256 d88b6fb538239012436e8d031d4fb2124cc34fb5d7f6c6be050d89b90abd5c97 \
  --stock-ledger tests/NutsCaseAccounting/StockLedger.json \
  --ledger-sha256 e9959e4a81295a3b9fd74a1f4f6a81257aa0874b6351efcbca47c7ff24ba4bb1
```
