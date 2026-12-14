# LocalGPT 8.6.9 text package compatibility

## Reproduced mismatch

The [8.6.8 relocation check](VALIDATION-20261214-MLX-EXCHANGE.md) exposed a gap between the model files used by the tokenizer and the exchange checkpoint hash. Prefixing a synthetic `chat_template.jinja` with the byte `1` changed the tokens for a fixed user message. The original exchange hash stayed the same.

New text packages use schema 2 to include standalone templates and more tokenizer files. The [file contract](../../docs/guide/learning-exchange.md#reviewing-older-text-packages) lists the covered extensions. The original schema still identifies existing files. An operator can review and confirm a new local copy with the old ID as its parent. This operation cannot establish which template the original author used. Private reviews, prior approvals and archived originals stay separate.

## Verification

- Built the Release application with zero errors and four existing nullable warnings. Rebuilt the four fixtures against this binary.
- The portable library suite passed with nested and mixed-case tokenizer files, schema 1 handling, cancellation, consent, child identity and archive controls. The original image identities remained stable. A separate CPU test checked the base image, one layer, two layers, removal and return to the base.
- The compiled panel exercise covered explicit re-review, consent reset, refusal, restart, pre-start changes and a queued template change. Native checks included 40 Council context checks, seven loopback HTTP calls, 96 same-name routes, SQLite consent controls and resumed attachment verification.
- Replayed the archived Whisper Story using two protected status reads with PublisherStudio 5.3.3. No new dispatch occurred. Typed EF Core recovery checks passed across 15 cold hosts. The in-memory SSH and SFTP suite and compiled NUTS evidence checks passed.
- Ran both ordinary and exchange training on a generated one-layer, 16-token Qwen2 checkpoint in separate offline test profiles. Each fixture used four synthetic training rows, two evaluation rows and six scored completion tokens. Each rejected ten modified receipts. The exchange workflow refused an unconfirmed DX request. Only the disposable scheduler ran training.

## Independent recipient

Copied the synthetic base to an isolated recipient and previewed the outgoing package. Changing one byte of the template before confirmation prevented the import and left the library empty. Restoring the file allowed import. The three outgoing files contained no fixture directory path. A separate CPU process reconstructed the checkpoint hash from the recipient's five files and verified the expected prompt tokens changed under the same template edit.

| Receipt | Value |
| --- | --- |
| Exchange attempt | `354e53e501c24dd1b34ee95e58fe94a8` |
| Ordinary attempt | `fcd07a9f8bb248048dc42644ac28c673` |
| Adapter weights SHA-256, both runs | `19A7B625F400F02AB7968A49D3F97AED78691F7C46A47AB6B84F2F4A9B77D7A8` |
| Recipient checkpoint | `96B368D6C7229F56C79632479FD3795FDBE45BFB33AE14FA0A75D666606CE4B3` |
| Recipient package | `2F7C7324355E99EB687E74F232638F1E494F4900400128CB17B56096D886D98E` |
| Base mean loss, MLX and CPU | 3.0777806 and 3.0777807 |
| Adapter mean loss, MLX and CPU | 2.7133021 and 2.7133022 |
| Saved adapter tests | Exchange 11 passed. Ordinary 10 passed with one exchange-only check skipped. |

The CPU process reproduced the aggregate losses within 0.00001 on adapter load, fresh base load and adapter reapplication. These results establish repeatable scoring for this fixture. They do not establish task improvement, identical tokenizer behavior across runtime versions or text serving support. Installed models, live jobs, policy choices and user data were left alone.

## Selected adapter generation

The follow-up check ran on copies of the 8.6.9 and 8.7.0 recipients. It required an explicit package ID, held the library's shared lock across CPU generation and used the exchange service to test archive and restore. The disposable consumer independently checked the selected schema, model, revision, checkpoint and payload receipts. It compared two reviewed tokenizer prefixes with the ones actually returned by MLX-LM. Changes to a template, model weight, adapter configuration, adapter weight or expected prefix were refused. Missing weights and an archived ID failed without silently selecting the base.

Both fixtures gave the same result. First-token logits changed on both probes, and fresh loads reproduced both the base and adapted results exactly. Neither greedy output changed within the expected answer lengths of one and three tokens. Allowing one more position for the expected end marker exposed a difference on one probe. Neither the base nor the adapter produced an exact sequence including the end marker on either probe. Repeated regression prompts cannot demonstrate held-out improvement. The consumer is a test and does not enable text serving in the app.

Run after the exchange fixture using the full ID recorded in the recipient manifest's directory name. The test makes a temporary copy and leaves the original package, archive and training receipts alone.

```powershell
pwsh -NoProfile -File tests/GraftMlx/Test-SelectedAdapter.ps1 -Python $python -Scratch $scratch -Package $reviewedPackageId
```

## Reproduction

Use the [ordinary and exchange commands](VALIDATION-20261214-MLX-EXCHANGE.md#reproduction) with fresh directories. The exchange run now creates the independent recipient and checks the refusal before importing. Run `tests/GraftMlx/Test-SavedAdapter.ps1` for each job. Keep network access off and use only generated examples. Run `tests/Test-CouncilReviewRecovery.ps1`, `tests/Test-ManagedSsh.ps1` without a remote, and the paired evidence tests against the rebuilt binaries.
