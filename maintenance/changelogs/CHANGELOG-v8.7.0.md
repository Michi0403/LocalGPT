# LocalGPT 8.7.0

- Keep local base model paths out of new PEFT text LoRA exports. Check older outgoing copies before sharing them.
- Preview the outgoing configuration hash and package ID. When the configuration changes, the original stays private and the copy records its parent.
- Check the target modules, matrix pairs, rank and metadata before copying. Unsupported variants can stay in the local library.

[Sharing a portable PEFT adapter](../../docs/guide/learning-exchange.md#sharing-a-portable-peft-adapter)
