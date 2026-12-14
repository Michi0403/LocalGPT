# LocalGPT 8.7.1 offline MLX comparison

## Scope

[Learning exchange](../../docs/guide/learning-exchange.md#compare-an-mlx-adapter-on-apple-silicon) now supports a single operator-confirmed test of a registered Qwen2 text checkpoint on Apple silicon. The worker uses one selected schema 2 MLX adapter on CPU. It compares the answer from the base with the answer after applying the adapter, using separate generation caches. The installed model, chat, training jobs, Council defaults and policy approvals stay unchanged.

The process scheduler reserves capacity and applies cancellation to both review and comparison. After admission the service takes a shared package lock, resolves the installed model again and checks the package and checkpoint. The offline worker verifies the selected manifest and file receipts. Before loading the model it checks the actual token IDs, end markers, runtime package versions and expected token count against the review. New weights must cover the selected LoRA matrices exactly and have the expected shapes and finite values. A changed input fails the comparison. The panel retains no approval for reuse.

The managed process uses redirected input, a limited environment, disabled model downloads, bounded output and a five-minute timeout. A completed or cancelled comparison releases the selection after worker exit. The output is displayed as ordinary escaped text. This feature has no automatic DX or Council route.

## Execution

The Release build completed with four existing nullable warnings and zero errors. An incremental rebuild with the final worker also passed. The application and four compiled fixtures used matching Release binaries. The packaged Python file matched the source.

| Check | Observation |
| --- | --- |
| Exchange attempt | `55259d6b17944484bc3078190669c2f9` |
| Ordinary attempt | `62281c4edb904e9aa1cf1b0a5cfd0a9a` |
| Adapter weights SHA-256, both attempts | `19A7B625F400F02AB7968A49D3F97AED78691F7C46A47AB6B84F2F4A9B77D7A8` |
| Relocated recipient package | `72DC8339FFE87C03988A7AE05608D696F847B170339303A373C525384F51156E` |
| Recipient checkpoint | `96B368D6C7229F56C79632479FD3795FDBE45BFB33AE14FA0A75D666606CE4B3` |
| Mean base loss, trainer and independent CPU calculation | 3.0777806 and 3.0777807 |
| Mean adapted loss, trainer and independent CPU calculation | 2.7133021 and 2.7133022 |

The generated one-layer checkpoint and private four-row training split were isolated from the installed application. The exchange run refused an unconfirmed comparison, a changed prompt, a substituted token signature, modified templates, changed weights and changed settings. Archiving while waiting prevented the queued comparison from running. Archiving failed under an active shared lock, then succeeded after cancellation. A new review of the restored model reproduced the original identity.

The compiled panel used the real packaged worker and disposable service dependencies. It cleared a cancelled review, refused missing consent, ran one confirmed comparison, consumed the approval, and cleared the private prompt and results on a model change. A second consumer reproduced both answers for the first probe. This was a component and service exercise without a live browser session.

## Separate evaluation

Three ascending digit sequences and their expected next digits were fixed before testing this family. They were outside the four training rows and two loss evaluation rows. Scoring compared the complete decoded text with the expected digit, without normalization. Both arms used the same tokenizer and greedy decoding with a 32-token ceiling.

| Result | Count |
| --- | --- |
| Base exact | 0 of 3 |
| Adapter exact | 0 of 3 |
| Different decoded answers | 3 of 3 |

The lower loss on the previous numeric rows did not translate to any correct sequence answers. These three probes now serve as regression cases. They are too few to estimate model quality. No policy was activated.

The [separate four-token verifier](VALIDATION-20261214-TEXT-PACKAGE-TEMPLATES.md#selected-adapter-generation) reproduced the earlier two-probe result, with no change within the expected answer lengths and one difference at the expected end marker. Both arms again had zero exact sequences. The PEFT CPU check reproduced the original, relocated, base and reapplied logits exactly.

## Paired regression checks

The Release fixtures passed 40 Council checks with seven loopback requests, native assessment cancellation and resume, consent controls, image layer removal and rollback, typed EF Core recovery on 15 cold hosts, the managed SSH and SFTP in-memory suite and the paired NUTS evidence checks. Two protected reads reopened the existing synthetic Whisper Story in PublisherStudio 5.3.3 without a new dispatch.

## Platform qualification

The [first Linux preflight](https://github.com/Michi0403/LocalGPT/actions/runs/49214042771) rejected a direct OS check in the new service. The corrected service uses the injected platform identity and checks the process architecture. The original cross-platform guard passed locally across 1,328 sources and 35 contracts. The fixture refused a simulated Linux host before opening any model, then repeated the panel, scheduling, comparison and reload tests successfully on Apple silicon with the same results.

The corrected Release build passed with four existing nullable warnings. The CouncilLearning and NutsNeural fixtures exercised typed SQLite receipts, consent, restart, source attribution, workbook candidate training, refusal of activation on proposal evidence alone and guest verdict admission. The system interpreter lacked the tokenizer dependency. Running the input suite with the managed interpreter passed seven dataset controls, one recipe control and three tokenizer vocabulary checks. No installed policy or training record was changed.

## Paired workbook evidence on corrected binaries

The first scratch location was rejected by the receiver's macOS profile isolation check before launch. The [documented paired workbook directory](VALIDATION-20261213-PAIRED-WORKBOOK.md) then passed with the same checks enabled. The native PublisherStudio receiver saved and reopened the document, handled a lost acknowledgement and concurrent replay, and rejected conflicting input. The transport and Council proposal were fixture inputs. No live delivery was requested.

The [sender checks](../../tests/OneWireInteraction/PairedWorkbookGoal.cs) linked the ACORN decision, ZERG attempt, receiver document, input, worksheet and dispatch to the originating run. Independent ZIP and XML inspection confirmed 14 typed cells, two absent cells, preserved whitespace, a leading-zero string, literal formula-like text and a single sum with a cached result of 20. The 3,544-byte workbook matched the receiver bytes and had SHA-256 `514EAB3BD8DEDD735BC2EA9D7BF43020BDC84597FEFFA68F7C0A724D4934FB25`.

| Sender variant | Memory on, observations / graded | Memory off, observations / graded |
| --- | --- | --- |
| Canonical | 4 / 2 | 0 / 0 |
| Encoded with name override | 4 / 2 | 0 / 0 |
| Matching balances | 5 / 3 | 0 / 0 |
| Revised balances | 5 / 3 | 0 / 0 |

All eight typed EF Core reads reported zero neural records and zero learning decisions. The original wrong balance retained its failed grade after correction. Verified team delivery remained ungraded. The synthetic transfer suite also passed 45 three-strategy controls. These validate the evaluation rules and receipt handling. They do not measure actual model transfer.

## Reproduction

Follow the [ordinary and exchange fixture instructions](VALIDATION-20261214-MLX-EXCHANGE.md#reproduction) on Apple silicon with fresh scratch directories. Build the Release application and portable exchange suite first. The `--exchange` run now exercises both service and panel. Keep model downloads disabled. Use the independent selection script on the new recipient with its explicit package ID. Do not supply an installed application profile or real training data.
