# LocalGPT 8.7.3

- Select a second MLX adapter for a local Qwen2 comparison on Apple silicon. Review the rank, scale, provenance and weight digest of each selection.
- Check both packages against the same unquantized checkpoint, tokenizer, template and projection dimensions. The two ranks may differ.
- Stop a queued or active comparison. Clear the second selection to run with one adapter again. Changing either selection requires a new review.
- Keep both packages available during the worker run. The comparison unloads the model on exit and leaves the original files unchanged.

[Compare MLX adapters locally](../../docs/guide/learning-exchange.md#compare-an-mlx-adapter-on-apple-silicon)
