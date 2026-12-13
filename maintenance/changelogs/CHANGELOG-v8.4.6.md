# LocalGPT 8.4.6 candidate

This update follows [8.4.5](CHANGELOG-v8.4.5.md) and pairs with PublisherStudio 5.3.2.

## Which workbook did PublisherStudio receive?

Inspect the `PublisherDocumentCreationOutcome` in a verified Goal through `GET /api/goals/{id}`. Its `WorkbookExecution` records the ACORN contract, the ZERG attempt and owning Council run, the publication, page and object IDs, and the XLSX file digest. The contract records the approved workbook input digest. This additional evidence contains no worksheet names, rows or file bytes. Older records can omit it.

Both ordinary refresh and restart recovery check the approved Goal operation against the deferred dispatch and protected readback. A verified workbook from another operation in the same editor cannot satisfy this check. A saved execution alone cannot complete a pending Goal when the protected file is unavailable. Rechecking the same readback keeps the original attempt and timestamps.

These checks establish delivery of the approved workbook. Answer accuracy and learned routing still require independent evaluation. See the [qualification checkpoint](../validation/ACORN-ZERG-CHECKPOINT.md).
