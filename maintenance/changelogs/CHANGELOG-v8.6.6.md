# LocalGPT 8.6.6

- Recheck each training and held-out row against its reviewed family and source, including interleaved selections. Refuse mismatches even when the file digests have been recomputed.
- Compare Knowledge answers against current approved revisions. Check DX function names, schema revisions and typed arguments against the held-out key without calling the functions.
- Use the same typed prompt and completion fields for text dataset preparation, replay and the offline exchange. Preserve separate consent for imported examples.

[Before training on reviewed sources](../../docs/guide/learning-exchange.md#before-training-on-reviewed-sources)
