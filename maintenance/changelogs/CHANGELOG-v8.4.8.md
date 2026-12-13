# LocalGPT 8.4.8 candidate

This update follows [8.4.7](CHANGELOG-v8.4.7.md) and pairs with PublisherStudio 5.3.2.

## Independent workbook readback

ACORN records a digest of the expected worksheet before dispatch. LocalGPT now reads the single-sheet XLSX produced by PublisherStudio and compares the worksheet name, dimensions, populated cells, types, SUM expressions and computed totals. The check covers a file whose bytes match the authenticated receiver digest even when one cell is wrong.

ZERG records a rejected readback separately from a missing or damaged transfer. The original Goal can show the failed attempt after restart. Reconciliation never inserts another workbook. Existing decisions keep their original verification rules.

The NUTS receiver observation remains ungraded and respects the original memory choice. The [workbook guide](../../docs/guide/chat-and-council.md#checking-a-publisherstudio-workbook) describes what still needs human review. See the [qualification record](../validation/ACORN-ZERG-CHECKPOINT.md) for the development checks and outstanding installed acceptance.
