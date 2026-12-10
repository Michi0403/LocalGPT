# ACORN and ZERG implementation checkpoint

December 10, 2026. Scope and acceptance criteria are in the [complete operation specification](../ACORN-ZERG-SPECIFICATION.md). This records the workbook and Hyperlight development milestones separately from installed acceptance and releases.

## Source and release baseline

| Repository | Main when fetched | Published version | Topic checkout on the external SSD |
| --- | --- | --- | --- |
| LocalGPT | `155bf27b` | `v8.3.9` at `261f651e` | `localgpt-managed-pdf-fix`, branch `codex/acorn-zerg` |
| PublisherStudio | `981bb6dd` | `v529` | `publisherstudio-pdf-main-merge`, branch `codex/acorn-zerg-publisher-receiver` |

LocalGPT's topic contains the five SSD and RTX commits ending at `fc8c49aa`, the installer protection and acceptance changes from `4d3ed158`, `1fab8f62`, and `934532dc`, and the complete specification at `ac25058c`. PublisherStudio already contains the earlier paired integration. Its specification is at `69a0aa70`, with the typed receiver at `94dd6660`. Neither main was moved for this milestone. Historical workflow results on `155bf27b` and `4d3ed158` remain attributable to their tested commits. The installed pair is still running its existing version.

## Historical worksheet failure

The contextual worksheet trial ran 318 ordinary Council requests using Qwen2.5-Coder 3B. Each arm produced zero importable worksheet rows across 150 held-out cases and nine controls. The assisted arm received the correct scoped note in 150 of 150 held-out cases. The importer expected a single `entry` string with a strict schema. The separate audit counted 164 fenced replies and 154 embedded one-field JSON replies. Semantic accuracy inside those replies was unmeasured. At least one answer calculated 28 in prose, which still failed its delivery contract. This isolates an output-shape failure downstream of successful retrieval and publishing. The original record is at `82a087d1:maintenance/validation/VALIDATION-20261206-NUTS-CONTEXTUAL-TRIAL.md`.

Historical signed TCP evidence covers creation and independent readback of an XLSX. The separate signed restart/replay fixture covered Word. The new typed workbook case executes native insertion and same-workbook reconciliation across separate test processes with disposable storage.

## Implementation ledger

| Acceptance area | Current implementation and evidence | Required next result |
| --- | --- | --- |
| §4 typed workflow contract | `AcornExecutionModels`, `AcornWorkbookPolicy`, protected document delivery store, and the typed receiver contract record the approval operation, consumer capability, verifier, workbook input hash and result. | Join the same stage and attempt identities to the originating ordinary Council task, model and knowledge revisions, and adopted learning candidate. |
| §§5, 7 configured deterministic path | The explicit document function and ordinary `organic.plugin.invoke` route use the same configured workbook decision, approved operation identity and `ZergWorkbookDelivery`. The receiver independently verifies values, types and allowed SUM results before acknowledging the saved effect. | Run ordinary new prompts with scoped facts through both apps and expose decision/attempt details through the application. |
| §§7, 11 receiver durability | PublisherStudio's two-process native fixture saved and independently reopened the workbook and recovered exact bytes and object identity after a lost acknowledgement. Concurrent replay created no additional insertion. Malformed input and changed replay were rejected. | Exercise the authenticated installed route, publisher restart, and approved replay with the actual UI and exact paired binaries. |
| §§4, 11 sender evidence | LocalGPT requires a receipt for the approved input and matching transferred bytes before reporting the verified workbook effect. Protected records preserve it. Recovery queries the original peer and operation through signed status. | Verify receiver and sender reconciliations over the paired transport, with both inline and chunked XLSX and the ordinary Chat download. |
| §12 Hyperlight evaluator | Hyperlight commit `c86cba25` adds nullable typed outcomes, trusted launcher and guest image identity, and a versioned evaluator. The Apple silicon fixture passed eight execution outcomes and two restart controls. Existing stdout scores remain unchanged. The current CLI combines infrastructure errors and language exceptions in one nonzero exit; the pinned native API can distinguish the cases. | Integrate the typed result into shared orchestration and a real ordinary repair attempt. Extend the production host protocol before claiming named language exceptions. |
| §§5–10 shared execution and operator controls | The configured workbook path permits one external effect per approval. Existing NUTS approval and lifecycle services are available. | Add a shared, finite candidate budget, parallel and sequential routes, failure-directed repair and outcome reporting for both workflows. Expose decisions, evidence, budget and stop/approval controls. |
| §§6, 8, 13–14 learning and measured overflow | December 10 development evidence records RTX base 0/60 and candidate 15/60, and Mac JSON-constrained base 0/20 and candidate 20/20. Those prompts share training families. | Freeze independent families and the three comparison arms. Verify exact deployment, ordinary opt-in use after approved activation and restart, rollback and safe reapplication, then calculate task-level success and cost. |
| §15 destination | Existing main and public tags are recorded above. | Integrate qualified work, fetch exact new main SHAs, run required builds including Windows, exercise resulting artifacts and record publication independently. |

The published CR ledger remains at [NUTS acceptance](NUTS-ACCEPTANCE-7.9.4.md). CR01–CR07 and CR09–CR10 retain their prior evidence and scope. CR08 gains a typed workbook native fixture and protected receipt design. The paired installed round trip and its learned contribution are still open. The new sandbox evidence adds no historical pass counts.

## Verified source checks

- LocalGPT's standard Release configuration compiled with four pre-existing nullable warnings, zero errors and its PowerShell architecture checks. The compiled evidence harness tested the durable legacy effect join, exact workbook input and file digests, and existing NUTS scope and evaluation controls. It used synthetic data on an external SSD.
- PublisherStudio's licensed build and two separate .NET receiver processes reopened and validated the artifact. The native fixture preserves a formula and its cached value, text with leading zeros, boolean cells, and nulls. Status recovery and installed trust checks are tracked separately in the receiver topic.
- No installed process was restarted. No release was built or published for this work.

## Dependencies and next executable check

- The December 10 report and the original SmolLM2 evidence name `HuggingFaceTB/SmolLM2-135M-Instruct` at `12fd25f77366fa6b3b4b768ec3050bf629380bac`. No independent identity for `SmolB` was located. Its exact model or service identifier, revision or endpoint, role, and deployment authority require the owner's definition.
- RTX is offline. The previously saved Steam Deck endpoint did not answer the last probe. Local Apple silicon is sufficient for the first workbook and sandbox fixtures. Keep existing application identities and user work intact.
- Run the LocalGPT Release compilation and `tests/Test-NutsEvidenceScoring.ps1 -LocalGptAssembly <built assembly>`. Pair isolated normal app builds for a first cross-process test, then repeat against the correctly installed versions with the user's trust and approval. Use a fresh ordinary prompt that requires real scoped inputs and independent cell checks. Preserve the exact request, binary revisions and result hashes using synthetic data.
