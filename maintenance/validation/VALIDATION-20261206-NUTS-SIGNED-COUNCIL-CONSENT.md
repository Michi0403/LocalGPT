# Signed ordinary Council memory consent

On December 6, 2026, Codex testing sent four Council requests from an enrolled disposable PublisherStudio peer to LocalGPT. All four passed through the exact-request Human Collaboration approval and returned an encrypted, signed `WorkResult` accepted by PublisherStudio. The consent fix was `05de8d81`. The receiving LocalGPT process loaded assembly SHA-256 `60DB446B7D9A45B51AAD33CA1C0043E54B8F908510C7113C7A4D64F7184D7FB9`.

| Request | Save to memory | Provider observations | Durable learning | Signed goal state |
| --- | --- | --- | --- | --- |
| Signed serial roster | Off | 18 steps, 14 answers, 4 errors | 0 rows | `NeedsApproval` |
| `qwen2.5-coder:3b`, default document workflow and its delivery continuation | On | 12 answers across two runs | 2 consent records | `NeedsVerification` |
| `qwen2.5:1.5b`, single document tool | On | 1 step, no answer | 1 consent record and 1 incomplete-participant record | `NeedsApproval` |
| `qwen2.5-coder:1.5b`, single document tool, 4K context | On | 2 answers across two runs | 2 consent records | `NeedsVerification` |

Every request explicitly disabled memory retrieval. The receiving goal journal preserved each signed preference. A fresh reader reopened the six completed Council spool snapshots and queried learning rows by their exact run IDs. The signed memory-off result omitted the conversation ID. Each signed memory-on result contained one. The application returned the individual participant failure as incomplete evidence without assigning a positive or negative functional verdict. The machine extract includes the approved request, signed result, work item, goal, run and evidence identities. [Selected machine receipts](VALIDATION-20261206-NUTS-SIGNED-COUNCIL-CONSENT.receipts.json)

The three document requests targeted a dedicated live editor. An independently approved `publisher.sessions.list` call had verified its session `98a5f670-5f3b-4df2-b9b9-e7aad39ca4f7` and publication `bb1c4128-841c-4ed3-a9cd-23140e7e17c8`. The two single-tool requests used a saved team with a strict one-function allow-list. The three requests produced zero deferred invocations and zero verified `publisher.document.created` learning receipts. An ordinary model-driven Publisher business effect remains unverified. Separate operator-dispatched Publisher work did not contribute to these counts.

The isolated regression also passed seven signed preference shapes, three recovery cases, a reopened memory-off spool snapshot, and four signed interaction modes with altered approvals rejected. The local archive `artifacts/qualification-20261206-wire-memory/signed-consent-evidence.zip` contains the sanitized capture and machine extract. SHA-256 is `826D9EF51F7D981EC4144656BBE694773092F8B03612F421A24642E1C6A7D2E7`.
