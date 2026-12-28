# Steam Deck CPU LoRA • 28 December 2026

Testing Codex with user permission ran the repository trainer on one Steam Deck (Valve Jupiter, AMD Custom APU 0405, SteamOS 3.9.10, x86-64, 14.5 GiB system memory). The model and Python environment came from LocalGPT Setup. Training used the command-line trainer directly. This was a CPU run. The GPU, NUTS routing, a remote Council and the Training Studio queue were outside the measurement.

## Held-out results

| Check | Base | Reloaded adapter |
| --- | ---: | ---: |
| Trainer evaluation loss¹ | 5.50283 | 5.20250 |
| Next token correct with reference prefix | 21 / 89 | 24 / 89 |
| Greedy whole answer exact | 0 / 4 | 0 / 4 |

¹ The trainer measured loss before and after the optimization steps. It then verified adapter reload. The two answer checks loaded the saved adapter independently. The three extra correct tokens and lower loss describe this split only. Neither model generated a complete exact match. A larger independent test with semantic review is needed before recommending it.

## Repeat the measurement

1. Use [taco-help 1.0.0](../../src/LocalGPT.Public/Training/taco-help/1.0.0/examples.jsonl) under Apache-2.0. Check the SHA-256 digest `502736c0205de9ce94bb590a2b2168d53c6c80a6f5cbcae81e5c8680c6f4dc32`. Hold out rows 13 through 16 inclusive, counting from 1, before training. Preserve the order of the other 20 reviewed examples. Keep both JSONL files separate in a new private training job.
2. Select Qwen/Qwen2.5-0.5B-Instruct at revision `7ae557604adf67be50417f59c2c2f167def9a775` with remote code disabled. The model weights had SHA-256 `fdf756fa7fcbe7404d5c60e26bff1a0c8b8aa1f72ced49e7dd0210fe288fb7fe`. Use Python 3.12.16 with torch 2.11.0+cpu, transformers 5.27.1, PEFT 0.22.0, Accelerate 1.16.0 and TRL 1.20.0.
3. Run [localgpt_lora_trainer.py](../../src/LocalGPT/Runtime/Python/localgpt_lora_trainer.py) from revision `378604ddc2168a1d81f2911e5760b456cf625f6d` with `train <job-config> --check-only`, then `train <job-config>`. Set base_model, train_dataset, eval_dataset and output_dir to the absolute local paths. Use CPU opt-in for this job only, FP32, no quantization, 4 OpenMP and MKL threads, synchronous weight loading, seed 1234, one epoch, 20 steps, learning rate 0.0002, q_proj and v_proj, rank 8, alpha 16, dropout 0.05, sequence limit 192, batch 1, accumulation 1, gradient checkpointing, save every 20 steps and log every 5.
4. Separately evaluate the base in inference mode, then attach the saved adapter with PEFT and repeat. Tokenize the raw prompt and completion separately, disabling added special tokens for the completion. For each answer token, compare the previous position’s highest logit against the reference given all preceding reference tokens. For free generation use only the prompt, no sampling, at most 64 new tokens, omit special tokens and strip outer whitespace before comparing the full answer.

Training took 87.94 seconds end to end including a 50.88-second training loop. Peak process RSS was 3,487,980 KiB. The saved adapter weighed 2,175,168 bytes with SHA-256 `58a836189b417b03e80b0439a313edfade996b9e413b6eac401c8608ae7fe70a`. Weights and job files remain local. No download is offered.
