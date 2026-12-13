# LocalGPT 8.4.9 MLX saved adapter check

The [December 5 audit](VALIDATION-20261213-GRAFT-QWEN-MLX.md) showed why the last progress value cannot stand in for validation of saved weights. New MLX text attempts measure the base and saved adapter separately on identical, unpadded validation rows. The evaluator masks the prompt, counts every target after the generation prefix, and divides the total negative log likelihood by the number of targets. The token digest covers the ordered sequences and their completion offsets.

## Disposable service attempt

On Apple Silicon, the Release build ran a synthetic Qwen2 checkpoint with one layer, width 16 and a 16-token vocabulary. The isolated scheduler and ModelTrainingService processed four training rows and two validation rows. Four iterations at batch size one with accumulation two scheduled two updates. The split was a test fixture with no reviewed task families. The DX handler refused a separate unconfirmed request before creating any attempt.

The managed runtime reported Python 3.14.7, MLX 0.32.5 and MLX-LM 0.32.2. Attempt `3267a50f-1b7f-45d1-bfe9-51a628cf7d68` wrote adapter SHA-256 `19A7B625F400F02AB7968A49D3F97AED78691F7C46A47AB6B84F2F4A9B77D7A8`. The two examples had two and four targets. A second calculation on CPU used explicit token IDs and one forward pass per prefix, then computed the loss with Python arithmetic.

| Measurement | Base | Adapter |
| --- | ---: | ---: |
| In-loop progress at iterations 1 and 4 | 3.318 | 3.050 |
| Reopened checkpoints, six targets | 3.0777806 | 2.7133021 |
| CPU, one prefix at a time | 3.0777807 | 2.7133022 |

Training-loop progress uses a different mask and runs before the last update. Only the two reopened measurements are comparable to the independent CPU arithmetic. The CPU check uses the same MLX model implementation. No task improvement, independent generalization, serving compatibility or permission to activate follows from this fixture.

The managed harness also rejected ten individually modified receipt fields. The ten Python checks cover score reproduction, truncation on the second row, empty answer content despite template markers, wrong validation inputs, cancellation, broken adapter, nonfinite output, changed weights, different tokenization and paired DX generation. DX generation here checks output structure only. It dispatches no functions.

A separate packaged CLI run used one iteration with an accumulation interval of one. Its single in-loop observation was 3.318. The measured base and final losses were 3.0777806 and 2.8955948. The same one-iteration recipe with an interval of two failed preflight before writing output because it could not update the model.

The read-only tokenizer check compared the trainer's actual MLX chat rendering with the earlier explicit encoding. All token IDs and prompt boundaries matched on four archived identity examples (89 targets) and two reviewed-knowledge examples (14 targets). This check loaded the tokenizer alone. No archived model ran or changed. With the archived profile available, use `pwsh -NoProfile -File tests/Test-GraftMlxHistory.ps1 -Mode Tokenization -Python "$p" -ProfileRoot "$HOME/Library/Application Support/LocalGPT"` from the checkout.

The first candidate build caught three standalone historical Python checks added after the 8.4.8 product commit. Consolidating them into the optional PowerShell entry point restored the repository build guard. Its four controls passed and a new historical score report matched the earlier output byte for byte. The Release build then passed with the four known nullable warnings. No build rule was changed.

## Reproduction on a Mac with MLX

Build LocalGPT in Release first. From the repository root, use a fresh scratch directory with the managed Python interpreter. All model files and training outputs below are disposable.

```sh
set -e
app="$PWD/src/LocalGPT/bin/Release/net10.0"
p="$HOME/Library/Application Support/LocalGPT/LocalAiRuntime/PythonEnv/bin/python"
dotnet build tests/GraftMlx/GraftMlx.csproj -c Release -p:LocalGptBin="$app"
cmp "$app/LocalGPT.dll" tests/GraftMlx/bin/Release/net10.0/LocalGPT.dll
scratch=$(mktemp -d)
(
    export HOME="$scratch" CFFIXED_USER_HOME="$scratch" HF_HOME="$scratch/huggingface"
    export HF_HUB_OFFLINE=1 HF_HUB_DISABLE_TELEMETRY=1 TRANSFORMERS_OFFLINE=1 PYTHONDONTWRITEBYTECODE=1 PYTHONNOUSERSITE=1
    pwsh -NoProfile -File tests/GraftMlx/New-Checkpoint.ps1 -Python "$p" -Scratch "$scratch"
    dotnet tests/GraftMlx/bin/Release/net10.0/GraftMlx.dll "$scratch" "$p" "$app"
    pwsh -NoProfile -File tests/GraftMlx/Test-SavedAdapter.ps1 -Python "$p" -Scratch "$scratch" -Trainer "$app/Runtime/Python/localgpt_lora_trainer.py"
)
```
