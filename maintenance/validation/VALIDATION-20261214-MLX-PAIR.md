# LocalGPT 8.7.3 paired MLX comparison

December 14, 2026 on Apple silicon. The [operator guide](../../docs/guide/learning-exchange.md#pair-compatibility-in-873) describes the new selection in Install → Learning exchange.

## Result

Two independently packaged LoRAs ran together on an isolated synthetic Qwen2 checkpoint. The compiled DevExpress panel selected the second adapter, reviewed both and completed a confirmed comparison. Removing the second reproduced the earlier single result. Swapping the pair needed a different review signature. Both orders and a fresh reapplication gave the same decoded output in this fixture.

The [packaged worker](../../src/LocalGPT/Runtime/Python/localgpt_mlx_trial.py) checked the declared layers against the actual projection names and dimensions before inference. It concatenated the input factors and the independently scaled output factors in memory. The [independent CPU reference](VALIDATION-20261214-MLX-COMPOSITION.md) and packaged worker agreed within `8.34465027e-7` absolute logit error across seven projections and 48 logits per selection. The reference includes single, paired and reversed selections and catches an omitted scale. No combined weight file was saved.

| Selection | Scale | Recipient package | Mean validation loss |
| --- | ---: | --- | ---: |
| Base | — | — | 3.0777806 |
| Rank 2 | 2 | `61422C927A7D94163A301ECCCFD14E70F4921220EB285728A46598AD64F97F0C` | 2.7133021 |
| Rank 3 | 1 | `5D3070320734D1972F2345D43626B5410034FCE0FE93ABE8CA5BCB1B11870D36` | 2.6685191 |
| Both | Per adapter | Both packages above | Unmeasured |

The training split had four synthetic rows. The two validation rows supplied six scored tokens. Each individual adapter passed eleven saved-weight checks and reproduced all six token scores in aggregate within tolerance. The initial replay assumed the recipient contained one package. The corrected test finds the exact originating export by its manifest digest and compares its bytes at the recipient. The original, both single selections and the pair all scored zero exact answers on the three previously exposed ascending-digit probes. Each adapted selection changed all three decoded answers. These results establish execution and rollback only. There is no demonstrated gain in task accuracy.

## Guards exercised

- Both selections shared one review bound to the installation, base and templates, ordered package identities, inference settings and prompt tokens. Changed scale, reversed order with the old signature, missing consent, repeated package and modified second weights were rejected.
- Portable library checks covered two different manifests with identical weights, incompatible declared targets and layer counts, total rank over 1,024 and a single rank of 1,024. The worker checked incompatible matrix shapes, unsupported target selection, nonfinite scale and quantization.
- Archiving the second selection while queued blocked comparison. Once admitted, shared locks prevented archiving either selection. Cancellation released both, allowing archive and restore. The panel cleared approval on selection change and cleared the prompt on model change. These checks exercised the compiled component and service directly. No live application was started or updated.
- Single-selection replay also passed in a separate process, including file changes, template changes, prompt drift, reader exclusion, base rollback and reapplication.

## Reproduction

Use the [Release harness preparation](VALIDATION-20261214-MLX-EXCHANGE.md#reproduction) and [isolated offline environment](VALIDATION-20261213-GRAFT-MLX-RELOAD.md#reproduction-on-a-mac-with-mlx) for each job. Keep `HOME`, `CFFIXED_USER_HOME` and model caches inside each fresh scratch folder. With the managed interpreter and Release application path resolved before changing the environment, run the rank-three job first.

```sh
pwsh -NoProfile -File tests/GraftMlx/New-Checkpoint.ps1 -Python "$p" -Scratch "$second" -Rank 3
dotnet tests/GraftMlx/bin/Release/net10.0/GraftMlx.dll "$second" "$p" "$app" --exchange
```

Use the newly produced rank-three package ID under `$second/recipient/LearningExchange/library`. In the first job's separate profile, run the rank-two job with that second package.

```sh
pwsh -NoProfile -File tests/GraftMlx/New-Checkpoint.ps1 -Python "$p" -Scratch "$first" -Rank 2
dotnet tests/GraftMlx/bin/Release/net10.0/GraftMlx.dll "$first" "$p" "$app" --exchange \
    --pair "$second/recipient/LearningExchange/library/$secondId"
```

Read the rank-two ID from `$first/LearningExchange/outgoing`. Run the saved-adapter test in each profile and the [composition reference](VALIDATION-20261214-MLX-COMPOSITION.md#reproduction) with these exact IDs. The reference checks that the packaged worker matches the current source before importing it.

## Other checks

The cross-platform audit passed. The Release build had four existing nullable warnings. The portable library and 45 synthetic strategy controls passed. NativeCouncilContext passed 40 context checks plus route, consent and recovery fixtures. The isolated CouncilLearning and NutsNeural harnesses exercised training, attribution, refusal and rollback. The continuation fixture covered host loss, cancellation, child mapping, stale previews, writer exclusion, operational retries, interruption and closure.

All eight workbook sender profiles passed against the PublisherStudio native receiver. Separate ZIP and XML inspection verified 14 typed cells, two absences, the SUM and the returned bytes with SHA-256 `2EEAA4F88F34568E8A58504C807F30405E09EFD5A223D5C764FD2848F4EC12B5`. Memory-disabled profiles kept zero observations. The 15 cold EF Core review hosts, GRAFT Whisper Story reopen and replay, offline SSH and SFTP, training inputs, scoring and synthetic image adapter removal and rollback checks also passed.
