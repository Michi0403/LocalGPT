# LocalGPT 8.7.5 reviewed PEFT comparison

December 14, 2026 on Apple silicon. The [operator guide](../../docs/guide/learning-exchange.md#compare-peft-adapters-on-cpu) describes the local CPU comparison. The starting point was the [independent PEFT reference](VALIDATION-20261214-PEFT-PAIR.md).

## Boundaries

The registered text comparison service selects the packaged MLX or PEFT worker. It acquires each package for reading and resolves the installed model, checkpoint inventory, portable inference settings and weights after admission to the exclusive Python queue. The worker checks package and file identities again. Its prompt receipt covers the selected order, installation, settings, checkpoint, rendered tokens, stop tokens and runtime versions. LocalGPT also checks the prompt's exact UTF-8 digest. Each panel comparison requires a new review and explicit confirmation.

The PEFT path uses Qwen2 on CPU, a single local safetensors model, standard causal LoRA projections, up to 512 prompt tokens and at most 32 greedy output tokens per answer. A meta model supplies the expected tensor shapes during review. The worker checks header dimensions before loading weights and applies only the reduced settings and reviewed tensor pairs. The two answers start with independent caches. Exiting the supervised process unloads all selections. Cancellation waits for worker exit before releasing the package leases. No permanent route, Council setting or default model changes.

## Reproducing the fixture

Run the following from the LocalGPT checkout after building the application in Release. Use a managed Python environment with CPU Torch, PEFT, Transformers, Tokenizers, Jinja2 and Safetensors. Set `$Python` to that interpreter.

```powershell
dotnet run --project tests/LearningExchange -c Release
$app = (Resolve-Path src/LocalGPT/bin/Release/net10.0).Path
dotnet build tests/GraftMlx -c Release "-p:LocalGptBin=$app"
pwsh -NoProfile -File tests/GraftPeft/Test-AdapterComposition.ps1 -Python $Python -CheckPanel
```

The [fixture](../../tests/GraftPeft/Test-AdapterComposition.ps1) trains two small adapters independently on synthetic token IDs, passes both through the portable repository and imports the second recipient into the first one's local library. The [panel test](../../tests/GraftMlx/Program.cs) uses the compiled component and actual job supervisor. Model registration, test prompts, operator choices and filesystem roots belong to the fixture. The test uses an injected non-Apple platform descriptor to ensure that PEFT remains available independently of MLX. The physical test host was macOS.

## Results

The controlled test used Torch 2.15.0, Transformers 5.26.0 and PEFT 0.22.0. The portable single-adapter test reproduced the original and recipient logits exactly. With ranks two and three, the separate dense calculation differed from the PEFT loader by at most 0.0000000447034836 across 384 logits. The packaged implementation also matched both individual selections and both orders of the pair within the 0.000001 absolute limit. A separate full-prefix generator reproduced the exact answer digests for the base, first selection and combined selection on the fixed panel prompt. It used the PEFT loader and recomputed the entire token sequence on each step. The application used a fresh incremental cache per answer.

The worker rejected quantized or incompatible base configurations, alternate tokenizer locations, custom tokenizer mapping, duplicate weights, wrong rank, invalid scale and conflicting targets. The portable .NET suite also rejected mixed formats and archived packages. The compiled service and panel checked refusal without consent, changed prompts and token signatures, an altered template, mutated weights or configuration, changed scale, reordered selections, archive during queueing, cancellation with two active leases, rollback to one selection and reapplication. Model changes cleared the local prompt and selections. Both recipients and base file inventories remained unchanged.

| Synthetic token task | Base | First | Second | Pair | Reversed pair |
| --- | ---: | ---: | ---: | ---: | ---: |
| Constant target A | 0/3 | 3/3 | 0/3 | 2/3 | 2/3 |
| Constant target B | 0/3 | 0/3 | 3/3 | 3/3 | 3/3 |

These are development probes from two known families. The pair lost one correct response on the first task. On the separate ascending-digit prompts, the base, first adapter and pair all scored zero of three exact answers, despite the adapted answers changing each time. This does not establish improved task performance.

The registered local Qwen2 checkpoint also passed a read-only configuration, tokenizer and safetensors header check with 24 layers and 168 projections. No tensors from that installation were used for training or generation. No installed model, chat, user adapter, approval or benchmark was changed.

## Regression checks

The Release build passed the platform and application guards with four existing nullable warnings. A fresh synthetic MLX training and comparison passed the panel checks, two-package cancellation, restored selection and reversal, ten altered-receipt controls and 11 saved-adapter tests. Its independent dense reference was within 0.000000835. The 45 strategy checks, portable learning exchange, consent, Council context, workbook recovery and four MVC profiles, continuation after host loss, SSH and SFTP, Story replay and seeded CPU image adapter comparisons passed.

Next test independently graded tasks from fresh families with fixed input and evaluator identities. Keep any real training, learned policy activation, installation and publication behind their respective approval paths.
