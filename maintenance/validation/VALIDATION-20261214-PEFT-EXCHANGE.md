# LocalGPT 8.7.0 PEFT exchange verification

## Why the copy changed

PEFT 0.22.0 wrote the absolute path of a synthetic local checkpoint to `base_model_name_or_path` in `adapter_config.json`. Earlier LocalGPT exports copied that configuration verbatim. Check any older outgoing PEFT folders before sharing them. This experiment used generated content and made no external transfer.

The new export path writes eight inference settings, verifies the rank and target modules against the A/B tensors and rejects custom tensor metadata. A changed configuration produces a child manifest with a new hash. Re-exporting the portable copy keeps its ID. The operator can still archive or restore the private original. The [exchange guide](../../docs/guide/learning-exchange.md#sharing-a-portable-peft-adapter) describes the supported subset. Other configurations can require additional parameters to reproduce their output and are refused for export. The file and module checks cannot establish whether the weights have memorized private content.

## Offline CPU exercise

A one-layer Qwen2 fixture with a 16-token vocabulary underwent one optimizer step on a fixed sequence of numbers. The fixture used PEFT 0.22.0, Torch 2.15.0 and Transformers 5.26.0. The portable suite exercised the application exchange sources in two temporary profiles. The recipient imported the manifest, reduced configuration and byte-identical safetensors weights onto a relocated copy of the base. The profile path was absent from all three files. The original configuration stayed unchanged.

| Check | Result |
| --- | --- |
| Modules | Seven targets and 14 matrices with rank 2 |
| Maximum absolute change in logits from base | 0.03118178 |
| Original adapter reload | Exact match to the in-memory adapter |
| Recipient reload | Exact match to the original |
| Fresh recipient base | Exact match to the original base |
| Recipient reapplication | Exact match to the original adapter |

These checks verify portability for this fixture. They do not measure quality, generalization, hosted text inference or a live model's capabilities. The exercise used no real training or evaluation data.

## Verification correction

The [first 8.7.0 Linux job](https://github.com/Michi0403/LocalGPT/actions/runs/49207396610) passed the portable library checks and then stopped at the repository PowerShell boundary. The standalone Python test had been added after the initial local application build. The corrected test follows the existing MLX convention and uses a PowerShell entry point with the selected offline interpreter. The unchanged repository guard passed locally, followed by the portable suite and the actual PEFT CPU reload. The follow-up MLX selection test also uses the repository's portable process argument helper after a local compatibility check caught direct use of a modern PowerShell API. Both disposable recipients passed again.

## Reproduction

Run these commands from the repository root with a local CPU environment containing Torch, Transformers and PEFT. The second test uses only generated model files in a temporary directory and runs with model downloads disabled.

```sh
dotnet run --project tests/LearningExchange -c Release
pwsh -NoProfile -File tests/LearningExchange/Test-PeftAdapter.ps1 -Python python3
```

The portable suite refused unconfirmed exports, stale settings, changed weights, a replaced outgoing ID and overwrites. It also checked missing or unexpected targets, a missing matrix partner, custom metadata, unsupported variants and mismatched ranks. The original MLX, image, example review and archive tests remained successful.

The project requires single-digit minor and patch segments. After 8.6.9 the next candidate is 8.7.0. The Release build passed with four existing nullable warnings and zero errors. The compiled panel, SQLite consent controls, 40 Council checks and native assessment recovery passed. CPU image comparisons covered the original, one layer, two layers, removal and return to the base. Both synthetic MLX runs repeated the [previous adapter checks](VALIDATION-20261214-TEXT-PACKAGE-TEMPLATES.md) with the same losses, including 11 exchange checks and ten ordinary checks. The extra recipient test is exchange-only.

Typed EF Core review recovery passed across 15 cold hosts. Two protected reads reopened the existing synthetic Story in PublisherStudio 5.3.3 without a new dispatch. The managed SSH and SFTP fixtures used an in-memory remote. Paired NUTS scoring and archive checks passed.
