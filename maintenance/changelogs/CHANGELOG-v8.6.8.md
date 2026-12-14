# LocalGPT 8.6.8

- Keep local MLX training paths, logging destinations and unrelated job settings out of exported LoRA configurations.
- Show the outgoing configuration digest and package identity before confirmation. Retain the original package and identify it as the parent if conversion changes the configuration.
- Check the paired LoRA matrices and rank. Refuse custom weight metadata and unsupported layer settings during export. Existing private packages remain available to archive and restore.

[Sharing a portable MLX adapter](../../docs/guide/learning-exchange.md#sharing-a-portable-mlx-adapter)
