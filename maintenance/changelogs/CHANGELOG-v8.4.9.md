# LocalGPT 8.4.9 candidate

This update follows [8.4.8](CHANGELOG-v8.4.8.md) and pairs with PublisherStudio 5.3.2.

## GRAFT text adapter verification

The MLX training loop can report validation before the final optimizer update. LocalGPT now reloads the base and the saved adapter in separate passes. It measures the mean loss per assistant target across every complete validation example. It excludes prompt tokens and padding. It retains the training loop readings under the observed schedule.

A new attempt fails verification if the split changes, the two passes use different tokens, an example would require truncation, or the scores cannot be matched to the saved files. A schedule needs enough iterations for at least one optimizer update. These checks do not rewrite older attempts.

The [operator guide](../../docs/guide/chat-and-council.md#reading-mlx-adapter-results) explains the result. [Historical Qwen checks](../validation/VALIDATION-20261213-GRAFT-QWEN-MLX.md) are available through a PowerShell test entry point.
