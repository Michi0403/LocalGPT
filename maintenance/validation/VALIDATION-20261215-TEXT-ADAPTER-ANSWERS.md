# Comparing two local text adapters

December 15, after LocalGPT 8.8.2. The [Learning exchange panel](../../docs/guide/learning-exchange.md#compare-peft-adapters-on-cpu) previously showed only the base and the combined answer for a pair. That made it easy to miss a regression in one adapter's task.

## What changed

For a compatible pair, the review asks for four answers to one prompt. It shows the base model, each adapter on its own with the matching package ID, and the pair. A single selection still generates two answers. A review alone generates none. The signatures for both backends changed, so an earlier review cannot authorize the expanded comparison.

The worker loads one checkpoint. MLX restores the original projections before applying the next selection. PEFT switches the active adapters and checks their state without merging. Every answer starts with an empty generation cache. Both packages remain protected until the worker exits. The service rejects a pair missing either individual answer. Selections, prompts and answers stay local. An empty answer is displayed explicitly.

## Verification on Apple silicon

Use the [MLX reproduction steps](VALIDATION-20261214-MLX-PAIR.md#reproduction) and [PEFT panel commands](VALIDATION-20261214-PEFT-REVIEW.md#reproducing-the-fixture) with a fresh disposable profile for each set. Both fixtures used synthetic Qwen2 checkpoints and rank-two and rank-three adapters. They ran offline with CPU inference.

- The Release build completed with four existing nullable warnings and zero errors. Local documentation regeneration and auxiliary runtime provisioning were disabled. The compiled panel harness had zero warnings or errors. The portable repository suite passed, including archive, restart, restoration, incompatible pairs and consent checks.
- For both backends, three separate prompts reproduced the individual answers exactly in fresh single-adapter processes. Reversing the selection reversed the individual results and kept the combined answer on the fixed prompt. Changing the selection cleared approval. Cancellation, queued archive, both reader locks, single rollback and pair reapplication passed.
- [MLX](../../tests/GraftMlx/Test-AdapterComposition.ps1) reproduced all four answers on the fixed prompt by recomputing the full prefix with independently constructed dense weights. Maximum absolute logit difference across the numerical checks was below 0.00000084. Both saved adapters independently passed the six-target reload check.
- [PEFT](../../tests/GraftPeft/Test-AdapterComposition.ps1) reproduced all four answer digests with full-prefix generation using its standard loader. The separate dense reference agreed within 0.000000045 across 384 logits.

## Interpreting the results

The PEFT next-token fixture has two synthetic tasks with different expected labels. On the first task the first adapter alone got three of three, while the pair got two of three. On the second task the second adapter alone and the pair both got three of three. Keeping the separate results exposes the lost correct prediction.

The separate chat completion probes used three previously seen digit sequences. Each backend changed all three answers when both adapters were selected. The base, each individual selection and the pair all scored zero of three. These are regression checks. They do not demonstrate improved task accuracy. The next comparison needs independently specified, unseen examples in the actual target task, with the same evaluator and resource limits for every selection. Keep the existing approval gates for training and activation.
