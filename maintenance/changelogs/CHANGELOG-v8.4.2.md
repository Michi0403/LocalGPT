# LocalGPT 8.4.2 candidate

## Changes

- The approvals inbox shows the saved participant name, flags an unsaved name and lists who recorded each decision. A change to the saved reviewer during review requires a fresh check. Previous records stay intact.
- ACORN accepts a single unambiguous JSON code fence. With a compatible PublisherStudio, the operator can supply an exact worksheet name independently of the workbook title. LocalGPT binds the name before approval and hashing while preserving the typed rows and SUM ranges. Standard requests keep the proposed name. The model's proposal score still measures its own envelope.
- NUTS distinguishes format failures from wrong values and reports recoveries and regressions for comparable profiles. Budget guidance requires observed improvements with all comparisons present. Rejected independent reviews have clearer failure reasons.
- GRAFT rejects unscorable and overlapping Whisper transcript splits before loading weights and checks the reported error counts against the held-out word totals.
- The database logger drains its final batch before service disposal. The 1-Wire tests check persistent storage after two shutdown calls.
- Includes the saved-peer MFA renewal flow, managed Python fallback when macOS rejects embedded CPython, and native Council route corrections prepared in 8.4.1.

## Qualification

The [approval retest](../validation/VALIDATION-20261212-APPROVAL-RETRY.md) distinguishes installed behavior from candidate tests. See [feedback checks](../validation/VALIDATION-20261212-ACORN-GRAFT-NUTS-FEEDBACK.md) and [previous signed builds](../validation/VALIDATION-20261212-ARM64-RENEWAL.md).

The full NUTS run is active. The learned routing comparison, ordinary installed renewal, signed trained media acceptance and a signed build of this exact candidate remain open. Cross-platform delegation is [planned separately](../../docs/architecture/peer-builds-plan.md).
