# PEFT adapter composition and rollback on a synthetic checkpoint

December 14, 2026 on Apple silicon, using CPU Torch 2.15.0, Transformers 5.26.0 and PEFT 0.22.0. This test exercises the existing .NET learning exchange and a separate numerical reference. The LocalGPT comparison panel still uses MLX only.

## Reproduction

Use an offline Python environment with the libraries above and safetensors. From the LocalGPT checkout run the following in PowerShell, setting `$Python` to the interpreter path.

```powershell
dotnet run --project tests/LearningExchange -c Release
pwsh -NoProfile -File tests/LearningExchange/Test-PeftAdapter.ps1 -Python $Python
pwsh -NoProfile -File tests/GraftPeft/Test-AdapterComposition.ps1 -Python $Python
```

The [composition test](../../tests/GraftPeft/Test-AdapterComposition.ps1) creates a tiny seeded Qwen2 checkpoint and trains two separate all-linear LoRAs. The first uses rank two and alpha four. The second uses rank three and alpha three. Both use 12 CPU optimizer steps. They train on generated token IDs only. Each travels through its own [recipient fixture](../../tests/LearningExchange/SyntheticPeftExchange.cs) with model relocation, path removal, independent re-import and re-export. Both recipients must have the same model inventory, model identifier and revision. The script verifies manifest hashes, all pinned payloads and seven projections. No user training data, adapter or profile enters this test.

## Numerical checks

For each of the two individual selections and both orders of the pair, a separate model adds the sum of the low-rank updates directly to the base weights. Each update uses `(alpha / rank) × B × A` in float64. The reference does not use a PEFT model loader or adapter merger. The live comparison uses PEFT's named adapters with inference mode enabled and checks the active names, unmerged state and absence of trainable parameters.

The maximum absolute difference across four sets of 96 final-position logits was 0.0000000447034836, below the fixed 0.000001 limit. Both individual adapters reproduced the trained source outputs exactly. Disabling both restored the base. Re-enabling restored the pair. Removing the second preserved the first. Unloading restored the base. Reloading both into a fresh model reproduced the original pair exactly. Checkpoint and recipient file inventories remained unchanged. Two new processes reproduced the same report. The pre-existing single-adapter round trip also passed with a maximum change from base of 0.03118178.

## What the outputs show

Each task always has one target token. The training sequences use six nuisance tokens and the probes use three other tokens. The probes vary the input within the same two known tasks. They are development checks and cannot establish generalization to new families.

| Active adapters | Task A correct out of 3 | Task B correct out of 3 |
| --- | ---: | ---: |
| None | 0 | 0 |
| First | 3 | 0 |
| Second | 0 | 3 |
| First and second | 2 | 3 |
| Second and first | 2 | 3 |

The pair lost one correct answer on task A relative to the first adapter alone. Mathematical compatibility does not guarantee that each task retains its previous performance. Preserve single selections and compare each task separately before any decision to combine adapters.

## Next implementation

Connect a bounded PEFT comparison to the supervised offline worker and the existing per-model review panel. Bind the real tokenizer and prompt, base inventory, target dimensions, scaling, both package identities and approval to one comparison. Prevent package maintenance while a reader is active. Reject unsupported variants and stale inputs before generation. Repeat cancellation, removal and cold reapplication tests against that packaged worker. The synthetic token-ID comparison does not exercise a tokenizer, the scheduler, a live model route or an installed application.
