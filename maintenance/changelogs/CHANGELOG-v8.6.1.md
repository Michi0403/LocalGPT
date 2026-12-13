# LocalGPT 8.6.1

- Added preview and explicit execution of missing direct NUTS cases for one original installed Ollama route at a time.
- Added a separate reviewed retry for recorded cancellations, timeouts and provider failures. Previously graded cases and uncertain in-flight calls stay untouched.
- Saved parent plan digests, original profile and task positions, revision identities and independent child reports. Changed or unavailable routes cannot silently substitute another model.
- Added a cross-process writer lease and persisted the started attempt before the first provider call. An older run without lease support needs a terminal report before continuation.

[Operator guide](../../docs/guide/chat-and-council.md#continue-postponed-direct-nuts-cases)
