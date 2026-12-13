# LocalGPT 8.4.4 candidate

This update follows [8.4.3](CHANGELOG-v8.4.3.md) and pairs with PublisherStudio 5.3.2.

## Workbook learning

For ordinary verified workbook requests, ACORN records results only when Council learning and memory are enabled and one successful provider step supplied the final proposal. The two revision 1 evaluators have different denominators.

| Evaluator | What a pass means | What a failure means |
| --- | --- | --- |
| `acorn.workbook.proposal-envelope` | The proposal contains a readable worksheet name and bounded rows. | The answer cannot be read as a workbook proposal. |
| `acorn.workbook.typed-cells` | A readable proposal contains supported cells and valid SUM ranges. | At least one cell or SUM range fails the typed checks, or the rows have no usable contents. |

An unreadable proposal has no cell result. The operator's sheet name override cannot change the model's cell score. The application still validates the final name before requesting approval. Existing evidence keeps its original meaning and there is no historical backfill.

Use the exact evaluator and revision when inspecting NUTS receipts. Training requires separate reviewed datasets, split assignments, model revisions and approval. The operator view identifies the prediction target and explains why activation is unavailable. Neither check establishes semantic correctness, publisher delivery or an improvement on a fresh task.

The [checkpoint](../validation/ACORN-ZERG-CHECKPOINT.md) records qualification and outstanding work.
