# Two MLX adapters on one synthetic Qwen2 checkpoint

December 14, 2026 on Apple silicon. The [8.7.2 application](https://github.com/Michi0403/LocalGPT/commit/36a2e8e65a19c4e36060b5a181ce1c620e4dbee6) trained each adapter separately. The [composition test](../../tests/GraftMlx/Test-AdapterComposition.ps1) ran outside the application on CPU. The application still accepts a single MLX selection in each comparison.

## Scope

Two disposable recipients held the same one-layer, 16-token Qwen2 checkpoint, including the tokenizer and template. Both used the same four synthetic training rows and two validation rows. The rank, scale and training seed differed. Each package passed independent import and a single-adapter comparison. The four training rows and two validation rows stayed local.

| Recipe | Rank | Scale | Seed | Mean loss from trainer | Independent mean loss |
| --- | ---: | ---: | ---: | ---: | ---: |
| Base | — | — | — | 3.0777806 | 3.0777807 |
| First | 2 | 2 | 123 | 2.7133021 | 2.7133022 |
| Second | 3 | 1 | 321 | 2.6685191 | 2.6685191 |

The checkpoint SHA-256 was `96B368D6C7229F56C79632479FD3795FDBE45BFB33AE14FA0A75D666606CE4B3`. Both recipes reproduced their earlier adapter weights byte for byte. The recipient package identifiers are specific to their source lineage.

| Rank | Recipient package | Weight file SHA-256 |
| --- | --- | --- |
| 2 | `9EB06DF8235735CB2A84061748CAD0FAB2660C5C6334DA0CB843EE8DBA15EB67` | `19A7B625F400F02AB7968A49D3F97AED78691F7C46A47AB6B84F2F4A9B77D7A8` |
| 3 | `E8090234F6F643F3C716BB97F3BBB6B5DEB5E95723947602FFFF0776E13A5560` | `5828A17460A2078BB7F0AAF4E28977AB93E3564F098617EDA25D82D36088D513` |

Both saved-adapter tests passed 11 checks and six per-prefix scores. Both managed training attempts passed changed-receipt rejection, review and consent, archive, cancellation, restore and queue checks. The compiled panel cleared consent when the selection changed. The three ascending digit probes were already exposed regression examples. The base and each single adapter all scored zero exact answers on these probes.

## Composition result

The test combined the two low-rank updates across seven projection matrices. It concatenated the input factors horizontally and the individually scaled output factors vertically. The resulting rank-five update ran in memory. An independent NumPy computation used float64 products to add the two scaled deltas to each original matrix, then loaded those weights in a fresh float32 model.

Across 48 next-token logits per selection the largest absolute difference from the dense reference was `8.34465027e-7`, below the `2e-5` test threshold. Both orders agreed with the reference. The pair changed logits for all three prefixes relative to the base and either single adapter. Omitting the first scale produced a detectable error. Reloading either single adapter, returning to the base and reapplying the pair each reproduced its earlier logits exactly. A repeated rank-two recipient, a changed chat template and an altered weight file were all refused.

These checks establish numerical compatibility for this narrow fixture. They provide no evidence that combining the adapters improved task quality. Other architectures, quantized bases, distinct sets of targets and general multi-adapter use in the application remain unqualified.

## Reproduction

Build the [GraftMlx harness](VALIDATION-20261214-MLX-EXCHANGE.md#reproduction) against the Release output. Follow the [offline preparation](VALIDATION-20261213-GRAFT-MLX-RELOAD.md#reproduction-on-a-mac-with-mlx) twice using fresh profiles. Pass `-Rank 2` and `-Rank 3` respectively to `New-Checkpoint.ps1`. Append `--exchange` to each GraftMlx invocation. Keep downloads disabled. Use the resulting two recipient IDs under `recipient/LearningExchange/library` in the following command.

```sh
pwsh -NoLogo -NoProfile -File tests/GraftMlx/Test-AdapterComposition.ps1 \
    -Python "$p" -First "$firstScratch" -FirstPackage "$firstId" \
    -Second "$secondScratch" -SecondPackage "$secondId"
```

For application integration, review and bind both package identities and their scales to one prompt and exact checkpoint. Hold both packages through worker exit. Recheck each source after admission. Refuse duplicates, incompatible projections and excess combined rank. Exercise cancellation, archive exclusion, removal, rollback and reapplication without changing chat or Council defaults.
