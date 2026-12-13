# GRAFT audit of the December 5 Qwen MLX adapters

Both archived adapters reduced the mean loss on their original validation examples. **Neither matched a complete reference answer on any of the six examples**, even with the preceding correct tokens supplied at each step. These are small, reused validation sets. They do not establish improvement in ordinary Council work.

## Identity and scope

The two attempts used LocalGPT 8.2.9 at [1006d725](https://github.com/Michi0403/LocalGPT/commit/1006d72586ab30bc049969cab6a2999b085d7256). Both archived trainer digests matched the [trainer at that commit](https://github.com/Michi0403/LocalGPT/blob/1006d72586ab30bc049969cab6a2999b085d7256/src/LocalGPT/Runtime/Python/localgpt_lora_trainer.py). The seven local base files matched the original inventories and local download metadata for Qwen/Qwen2.5-0.5B-Instruct revision `7ae557604adf67be50417f59c2c2f167def9a775`. The base BF16 safetensors SHA-256 was `fdf756fa7fcbe7404d5c60e26bff1a0c8b8aa1f72ced49e7dd0210fe288fb7fe`.

The archived runtime recorded Python 3.14.7, MLX 0.32.5 and MLX-LM 0.32.2. Both recipes used prompt masking, seed 1234, batch size one, accumulation over four iterations, learning rate 0.0002, rank eight, scale two, dropout 0.05 and a 512-token limit. There were 60 iterations and 15 scheduled optimizer updates. Each adapter contained 1,466,368 finite FP32 parameters in 112 tensors across seven projection pairs in each of layers 16 through 23. The final bytes matched the iteration 60 checkpoint. The intermediate bytes were distinct.

| Dataset | Attempt | Training / validation rows | Iteration 30 SHA-256 | Final SHA-256 |
| --- | --- | ---: | --- | --- |
| Identity | `2028a476-a419-43ad-965c-f2a5cbd9f36e` | 14 / 4 | `6681D2634FB3D204B0DD7B30D4729A98E7AA5801AD8E02ADBE0CFB87DCC69F3D` | `080889C97308C33230D0348ED5E24754A2C0FC0EBA7EB07EF28AC3C82B3D69F6` |
| Reviewed knowledge | `5e35efec-b046-42ca-a0f6-b1a03f0761e9` | 5 / 2 | `A6A4142EBBA46F4802BE0A36FCBF1017091C698D6C05CEC1C839222E08AB7D8E` | `B44A4FBEF7E4CAEA9DC72DFC8A858C60DF254763FF8F2746DC47CF85C83DECFB` |

Both training and evaluation datasets matched the recorded hashes and the trainer copies. No normalized training prompt occurred in validation. This does not establish independent task families. The audit pins the original records as observed on December 13. It does not authenticate who created them.

## What the original losses measure

The recorded identity loss went from 5.499 to 2.127 and the reviewed-knowledge loss from 6.031 to 0.743. The matching installed MLX-LM 0.32.2 training loop evaluates **before** its training step. At iteration 60 this was after update 14. It then applies update 15 and saves the final weights. The archived trainer reloaded the adapter and checked finite logits on one sample. It did not recompute the full validation loss after that update. The version-matched code provides evidence about the schedule, without a historical hash of the library itself.

The installed loss mask includes a zero padding target immediately after each untruncated sequence. This matters for short completions. The independent scorer reports both conventions separately. It reconstructs the pinned two-message chat template and a causal, teacher-forced Qwen2 forward pass on CPU. It reads the BF16 base in pieces, applies the FP32 adapter factors and computes in FP32. Numerical agreement with historical MLX is approximate. No model server, training job or activation was involved.

| Dataset | Weights | Mean loss excluding padding | Mean loss including first padding target | Correct next tokens in answer text | Complete text matches |
| --- | --- | ---: | ---: | ---: | ---: |
| Identity | Base | 4.372416 | 5.512623 | 20 / 81 | 0 / 4 |
| Identity | Iteration 30 | 2.936547 | 2.810538 | 32 / 81 | 0 / 4 |
| Identity | Final | 2.362926 | 2.261315 | 43 / 81 | 0 / 4 |
| Reviewed knowledge | Base | 1.819898 | 6.081324 | 3 / 10 | 0 / 2 |
| Reviewed knowledge | Iteration 30 | 0.449611 | 0.394834 | 7 / 10 | 0 / 2 |
| Reviewed knowledge | Final | 0.890184 | 0.778940 | 7 / 10 | 0 / 2 |

Loss includes the end marker and newline. Answer text counts exclude both. For an all-token match, the highest-scoring token must match the reference at every text position given the correct prefix. No free-running text was generated or judged. The final adapters reduced unpadded loss on every row versus base. Reviewed-knowledge loss increased after iteration 30 while text token hits stayed at seven. Selecting the best observed checkpoint here would reuse validation data, so neither adapter was selected or deployed.

## Reproduction

Run from the LocalGPT checkout with the archived Mac profile intact. The verifier checks the fingerprints and trainer source before scoring. The scorer uses NumPy 2.5.5 and tokenizers 0.23.3. It reads the validation records locally and prints only aggregate results and artifact digests.

```sh
profile="$HOME/Library/Application Support/LocalGPT"
python="$profile/LocalAiRuntime/PythonEnv/bin/python"
export VECLIB_MAXIMUM_THREADS=1 OMP_NUM_THREADS=1 OPENBLAS_NUM_THREADS=1 MKL_NUM_THREADS=1 TOKENIZERS_PARALLELISM=false
pwsh -NoProfile -File tests/Test-GraftMlxHistory.ps1 -Python "$python" -Mode Controls
nice -n 15 pwsh -NoProfile -File tests/Test-GraftMlxHistory.ps1 -Python "$python" -Mode Score -ProfileRoot "$profile"
```

All four controls passed in the managed environment, including changed bytes, duplicate inventory, normalized prompt collisions, BF16 slicing and a dense comparison with the streamed softmax. Two fresh scorer processes gave byte-identical aggregate output with SHA-256 `45b3bf35901ed0f7b80a130c13729ab931a0663d0cd13b1e40ea3b743c8e3768`. For a fingerprint check, use `-Mode Verify` with PowerShell, Python 3.11 or later and Git.

For new MLX jobs, distinguish the last in-loop validation from an independent measurement of the actual saved weights. Score all usable completion targets with explicit counts, including short, empty and truncated controls. Keep the original metric history. Fit, deployment, independent task improvement and permission to activate remain separate decisions.

## Free-running follow-up on December 13

The [CPU verifier](../../tests/Test-GraftMlxHistory.ps1) now also generates from the original chat prefixes. **Neither final adapter produced a single exact reference answer.** The final identity adapter stopped normally four times. The base reached the cap on three of those four requests. For reviewed knowledge, the total token edit distance fell to three across two answers. A small edit can change the substance of an answer. These results establish no semantic or transfer gain.

| Dataset | Weights | Normal stops | Exact texts | Generated tokens | Total token edits | Reference tokens |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Identity | Base | 1/4 | 0/4 | 239 | 220 | 81 |
| Identity | Iteration 30 | 3/4 | 0/4 | 115 | 105 | 81 |
| Identity | Final | 4/4 | 0/4 | 72 | 73 | 81 |
| Reviewed knowledge | Base | 2/2 | 0/2 | 54 | 52 | 10 |
| Reviewed knowledge | Iteration 30 | 2/2 | 0/2 | 11 | 5 | 10 |
| Reviewed knowledge | Final | 2/2 | 0/2 | 10 | 3 | 10 |

Each arm used greedy next-token selection, the two end IDs from the pinned generation configuration and a hard limit of 64 steps including the stop. Decoding consumed only the chat prefix followed by its own token choices. The reference stayed outside that loop. Exact text required a stop and equality of decoded content without stripping whitespace or special tokens. Exact token sequences were also zero. Edits sum the minimum token insertions, deletions and substitutions separately per answer, including capped answers. No generated text, prompts or row-level data were printed.

The implementation reuses the audited FP32 forward pass, caches attention keys and values per answer, and checks incremental logits against a full pass after the first generated token. It holds the expanded model in memory, requires at least 6 GiB available at admission and checks for 3 GiB before each example. This test requires the managed NumPy, tokenizers and psutil packages. Use the same single-thread settings and profile as above.

```sh
pwsh -NoProfile -File tests/Test-GraftMlxHistory.ps1 -Mode Generate -Python "$python" -ProfileRoot "$profile"
```

All five audit controls passed. Two fresh processes produced byte-identical aggregate output with SHA-256 `cc97e7c6dcf30efcf957b1e2f3ec27f631e5d14ba4de1277e68401b12cc9b814`. The original teacher-forced scorer still reproduced every line. Its standard output alone hashed to `a0e0cc7a3982b60db8550689d11e8b0a07bc1b0a634090fbc8e6d2b18c4e0fc5`. The prior combined log digest above includes a shell warning that the requested process priority was unavailable. Both evaluations used previously exposed validation rows. Neither adapter was installed or activated.
