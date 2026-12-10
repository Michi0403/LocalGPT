# ACORN and ZERG implementation checkpoint

December 10, 2026. Scope and acceptance criteria are in the [complete operation specification](../ACORN-ZERG-SPECIFICATION.md). This records the workbook and Hyperlight development milestones separately from installed acceptance and releases.

## Source and release baseline

| Repository | Main when fetched | Published version | Topic checkout on the external SSD |
| --- | --- | --- | --- |
| LocalGPT | `155bf27b` | `v8.3.9` at `261f651e` | `localgpt-managed-pdf-fix`, branch `codex/acorn-zerg` |
| PublisherStudio | `981bb6dd` | `v529` | `publisherstudio-pdf-main-merge`, branch `codex/acorn-zerg-publisher-receiver` |

LocalGPT's topic contains the five SSD and RTX commits ending at `fc8c49aa`, the installer protection and acceptance changes from `4d3ed158`, `1fab8f62`, and `934532dc`, and the complete specification at `ac25058c`. PublisherStudio already contains the earlier paired integration. Its specification is at `69a0aa70`, with the typed receiver at `94dd6660`. The LocalGPT topic also integrates the sandbox verifier at `49f5e547`. PublisherStudio’s typed worksheet UI is at `8e9bdb73`. Neither main was moved for this milestone. Historical workflow results on `155bf27b` and `4d3ed158` remain attributable to their tested commits. The installed pair is still running its existing version.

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

## Live signed workbook on disposable app builds

LocalGPT `49f5e547` and PublisherStudio `845707ed` ran in separate local test profiles on the external SSD while the installed apps continued running. Through the public security panels, the disposable identities completed reciprocal MFA and exact 1-Wire link approval. PublisherStudio's normal round-trip control succeeded. No installed identities or settings were reused.

The LocalGPT DX Function workbench submitted typed synthetic cells through `organic.plugin.invoke`. The LocalGPT approval inbox approved dispatch, and PublisherStudio separately approved `Create document` in the open editor. LocalGPT recorded work and correlation `31f7b145-3ec9-4ed3-a9b2-cd22566ce9b8` as completed with native object `78886160-7ba5-4e94-99d8-41e1b3307647`. PublisherStudio displayed the native workbook, two numeric item rows and Total 20. Both apps returned the identical 3,446-byte XLSX, SHA-256 `7f739b3677c5983f8de597a341ffd0017b0f65e75890e9011ddef3d1f6b2fe4b`. Independent XML readback confirmed sheet `July Inventory`, headers Item and Quantity, Acorn 18, Chipmunk 2, `SUM(B2:B3)`, cached numeric 20 and exactly eight cells.

After gracefully restarting only the disposable PublisherStudio process on the same profile at `8e9bdb73`, the editor reopened one workbook and still displayed Total 20. The sender and receiver fixtures separately verified status-only reoffer. Live status reoffer for that same signed operation, model reasoning and approved learning remain open. The direct workbench provided the cells for this test. The earlier ordinary AI Assist flow required CSV/Markdown and chose `ornith-1.5:35b` with an approximately 80K context for a four-row table. That routed the task away from typed XLSX. The new PublisherStudio profile requests typed output for a specific open editor and uses bounded configuration with no automatic CSV insertion. Its live Council run must still verify independent model reasoning and a saved workbook.

## Additional ordinary workbench checks

On the second isolated LocalGPT build, the normal Chat sandbox controls ran Python, C# JIT, PowerShell, QuickJS, Node.js, PHP, Java JShell, and BusyBox. All eight passed their frozen stdout checks and exited 0. A separate Python mismatch correctly reported failed verification even though the program exited 0. The browser compiler compiled and ran standalone C and C++, printed 42 in each, and independently passed stdout verification. Their WebAssembly hashes were `ab13c50391c58c32becdb3dfe3e0aabba9062575c818c0f03d2cab74c355a8c4` and `b06bab5a5a61102e9e037fee7e9e0acb004f8de49a21fbdbadf738167e885018`. These are user-entered workbench programs. The ordinary Council-generated code and guided repair workflow is still open.

The legacy workbook Council returned planning text and several pending broker actions. Its independently inspected workbook proposal contained the correct July rows and SUM, and it omitted the editor session. The exact publication effect remained unverified. Its approval inbox hid the public capability name for all organic broker actions. The typed-workbook review now identifies the trusted capability, row count, original editor and approved workbook digest without persisting the cells in the approval description.

## Ordinary workbook development failures

The first ordinary October request on the older build selected the Publisher panel team through Auto. PublisherStudio now resolves Auto for this profile to its advertised Spreadsheet Team or the advertised General Council fallback. An explicit Spreadsheet Team run still produced a textual tool-call wrapper with row objects. That isolated a conflicting prompt: the Council requested native submission after PublisherStudio had asked for a final JSON fallback. The paired fix gives the Council a cells-only final phase and keeps the original trusted destination and application-owned approval. LocalGPT also limits the exact verified workbook request to its selected Council and one configured delivery goal. [PublisherStudio routing and prompt changes](https://github.com/Michi0403/BlazorPublisher/commit/b228d73e5d88a6d3bd9382141329f9ab54e2facc)

On the paired disposable builds, the Winter Nursery request `f535951f-cb05-4674-9614-63606a9ecbc2` used Auto · Spreadsheet Team and Qwen2.5-Coder 3B. Goal `0df64f90-09d7-4820-85ba-37356311b700` returned a fenced cell matrix. The Ollama presentation formatter had encoded the JSON quotes, so the machine parser rejected it. It also proposed 8 usable Beech seedlings when the request said to subtract one, giving 7. These are separate failures. The formatter correction now decodes only exact final text supplied by a successful provider step marked as encoded. The arithmetic result failed its independent oracle. No workbook from this trial was submitted for approval or inserted.

The December follow-up `a7ec656e-4718-4e3f-b6d4-f3f35cb952f4` reached the normal LocalGPT workbook approval after the provider decoding repair. Qwen2.5-Coder 3B proposed counts of 21 and 12 instead of the available counts of 17 and 9. The independent cell check detected the error and the exact approval was declined. The alternate Qwen3 4B run uses the same calculation with targeted guidance about the subtraction. This is a development intervention and is outside a frozen learning comparison.

The normal LocalGPT Chat Council `68e61688-8640-40d4-acce-d1ad04b0bf09` produced a Python snippet that squared and summed the values at even indexes. Hyperlight run `7540428f` printed the independently computed 105 and passed. Under a changed odd-index requirement, run `225347e1` used the same source and failed the frozen check despite exiting 0. The evidence was sent through the ordinary Council human contribution UI with the passing value withheld. The Council returned an odd-index repair. Hyperlight run `55b5e8a9` executed the exact repaired snippet, printed 10 and passed. Both snippets were entered in the ordinary Chat workbench. Automated Council guest dispatch, automatic choice of repair and the learned contribution remain open.

## GRAFT implementation and acceptance

The [model compatibility matrix](GRAFT-MODEL-COMPATIBILITY.md) records the exact current Mac inventory, upstream architecture, data and backend requirements.

| Family | Current evidence | Remaining acceptance |
| --- | --- | --- |
| Text, including SmolLM and Qwen | Existing text training and December 10 adaptation reports. Their historical objectives and model revisions remain attributable. | Independent task families and approved use of the exact fitted revision after restart and rollback. |
| Image generation | A pinned tiny Stable Diffusion UNet adapted on CPU, passed exact opt-in serving, rejected tampering, and returned to byte-identical baseline after rollback. | Qualify semantic image content on a representative useful checkpoint and verify publication insertion, reopen and replay. [Image evidence](VALIDATION-20261210-GRAFT-IMAGE-LORA.md) |
| Image editing | PublisherStudio exposes image manipulation. | An edit-specific training adapter, independent fidelity checks, and publication round trip. |
| Speech recognition | Pinned Whisper Tiny trained, reloaded and served on CPU via an exact approved held-out test through ordinary transcription. Three isolated processes verified cold reload, tamper rejection and persistent revocation. WER stayed at 4/15. | Establish improvement on independent representative audio and qualify approved activation, installed UI and publication captions. [Whisper evidence](VALIDATION-20261210-GRAFT-WHISPER-LORA.md) |
| Speech synthesis and audio generation | Media inference and playback paths require separate compatibility checks for each model and purpose. | Adaptation and reload, intelligibility or task-quality checks, exact serving identity, and playable media after delivery and reopen. |
| Text-to-video and image-to-video | Generation is backend-specific. Each conditioning mode requires its own compatible data and tested trainer. | Separate end-to-end trials with decoded temporal output, correct task content, approved exact reload and publication replay. |
| Media understanding | LocalGPT exposes vision and OCR, and PublisherStudio can consume analysis results. | Verify model/objective compatibility, evaluate independently, confirm the adapted revision through the same ordinary tool. |

The published CR ledger remains at [NUTS acceptance](NUTS-ACCEPTANCE-7.9.4.md). CR01–CR07 and CR09–CR10 retain their prior evidence and scope. CR08 gains a typed workbook native fixture and protected receipt design. The paired installed round trip and its learned contribution are still open. The new sandbox evidence adds no historical pass counts.

## Verified source checks

- LocalGPT's standard Release configuration compiled with four pre-existing nullable warnings, zero errors and its PowerShell architecture checks. The compiled evidence harness tested the durable legacy effect join, exact workbook input and file digests, and existing NUTS scope and evaluation controls. It used synthetic data on an external SSD.
- PublisherStudio's licensed build and two separate .NET receiver processes reopened and validated the artifact. The native fixture preserves a formula and its cached value, text with leading zeros, boolean cells, and nulls. Status recovery and installed trust checks are tracked separately in the receiver topic.
- No installed process was restarted. No release was built or published for this work.

## Dependencies and next executable check

- The owner resolved “SmolB” as a name mix-up for the existing SmolLM experiments. The verified historical model remains `HuggingFaceTB/SmolLM2-135M-Instruct` at `12fd25f77366fa6b3b4b768ec3050bf629380bac`. GRAFT adds media training, with a separate compatibility matrix and per-model acceptance.
- RTX is offline. The previously saved Steam Deck endpoint did not answer the last probe. Local Apple silicon is sufficient for the first workbook and sandbox fixtures. Keep existing application identities and user work intact.
- Run the LocalGPT Release compilation and `tests/Test-NutsEvidenceScoring.ps1 -LocalGptAssembly <built assembly>`. Pair isolated normal app builds for a first cross-process test, then repeat against the correctly installed versions with the user's trust and approval. Use a fresh ordinary prompt that requires real scoped inputs and independent cell checks. Preserve the exact request, binary revisions and result hashes using synthetic data.
