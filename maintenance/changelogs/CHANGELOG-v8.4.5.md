# LocalGPT 8.4.5 candidate

This update follows [8.4.4](CHANGELOG-v8.4.4.md) and pairs with PublisherStudio 5.3.2.

## What did the retries recover?

The benchmark audit compares the first and final attempts for each retried case once. A recovery begins with a wrong answer or a recorded provider failure and ends with a correct answer. A lost success begins with a correct answer and ends with a wrong answer or a provider failure. Further attempts on the same case add time and calls without increasing the case count.

The comparison requires a matching plan and unique receipts. It shows the comparable count alongside the total retried count. Missing attempt details, inconsistent verdicts, cancellations, ungraded responses and interrupted calls cannot establish a recovery or a loss. The time shown sums recorded durations of additional calls for comparable cases. It excludes the first attempt and can include overlapping calls.

The same calculation is available in the read-only [direct replay](../validation/ACORN-ZERG-CHECKPOINT.md). These are benchmark answer outcomes. Workbook acceptance, guest execution and learned-policy transfer have separate evidence requirements.
