# LocalGPT 8.6.8 portable MLX LoRA verification

## Why the export changes

An offline MLX-LM run with the managed Python interpreter wrote the absolute paths of the checkpoint, training data, configuration and adapter directory into `adapter_config.json`. Its safetensors header contained a null `__metadata__`. The previous inspection rejected that header, while a different valid header could allow a configuration with local paths to be copied verbatim. These observations came from generated test material. No external transfer was made.

The library accepts that null value specifically for MLX. The export path builds a configuration from the LoRA layer count, tuning type, rank, scale, dropout and optional layer keys. It checks matching pairs, rank and weight metadata before and after staging. A changed configuration produces a child manifest with a new identity and the original as its parent. The preview shows the outgoing identity and configuration hash. Re-exporting the canonical child keeps its identity. Unknown nested LoRA options and extra tensor metadata block the copy. Existing packages and prior outgoing copies remain unchanged.

This is a narrow protection for MLX training configuration. The user must still check the manifest, module names, licenses and weight provenance. Treat the parameters themselves as potentially sensitive.

## Results

The Release build completed with four existing nullable warnings and no errors. The portable tests passed cancellation, refusal without confirmation, source and child identity changes, rank and pair checks, rejection of private metadata and unsupported options, re-import and refusal to overwrite an existing export.

Both the ordinary and exchange fixtures used an isolated 16-token Qwen2 checkpoint with width 16 and one layer. Each used four training examples and two evaluation examples with six completion targets. The private exchange review recorded four development and two evaluation family labels and one shared answer. The refusal checks covered missing copy consent, archiving before reuse, and calling the DX training function without approval. Restoring the package reused the same job. Only the test scheduler exercised training. No installed model, approved production job or serving selection changed.

| Test | Result |
| --- | --- |
| Exchange attempt | `6c0f76584df64f5698cd048525a43ba8` |
| Ordinary attempt | `f5b8540c0a144fffa8f90f560c768f3b` |
| Adapter SHA-256 for both attempts | `19A7B625F400F02AB7968A49D3F97AED78691F7C46A47AB6B84F2F4A9B77D7A8` |
| Base loss, MLX receipt and independent CPU arithmetic | 3.0777806 and 3.0777807 |
| Adapter loss, MLX receipt and independent CPU arithmetic | 2.7133021 and 2.7133022 |
| Modified receipt fields rejected | 10 per attempt |
| Python checks | 11 passed for exchange, 10 passed for ordinary with the exchange-only check skipped |

The second local profile imported only a manifest, 91-byte configuration and identical weights. Its three files matched the outgoing bytes and contained no fixture directory path. Opening the recipient's adapter, a fresh base, then the adapter again reproduced the corresponding aggregate losses to within 0.00001 on CPU. The evaluation uses separate prefix scoring with the same model implementation. It does not establish a general capability gain or runtime serving support. Both receipts still require independent benchmarking.

The initial image check used an interpreter without Diffusers. The existing separate CPU environment then passed the original, single, paired and removed-layer pixel checks.

## Paired checks

The 8.6.8 regression run with PublisherStudio 5.3.3 completed successfully. It covered the managed SSH and SFTP fixtures, signed workbook readback, ACORN decision and ZERG attempt continuity, guest recovery and two protected Story reads. Typed EF Core readback passed across 15 cold hosts. Independent replay of the three native draft receipts remained incomplete. Separate synthetic comparisons exercise the scoring rules without demonstrating a learned gain.

## Reproduction

Run the [ordinary MLX test](VALIDATION-20261213-GRAFT-MLX-RELOAD.md#reproduction-on-a-mac-with-mlx) on Apple Silicon. Repeat its commands with another new scratch directory, appending `--exchange` to the GraftMlx invocation. The same saved-adapter test recognizes the isolated exchange job. Keep network access disabled for both fixtures.

```sh
dotnet run --project tests/LearningExchange -c Release
dotnet build tests/GraftMlx/GraftMlx.csproj -c Release -p:LocalGptBin="$PWD/src/LocalGPT/bin/Release/net10.0"
```

[Learning exchange guide](../../docs/guide/learning-exchange.md#sharing-a-portable-mlx-adapter)
