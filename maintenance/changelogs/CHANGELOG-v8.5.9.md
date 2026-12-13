# LocalGPT 8.5.9 candidate

This update follows [8.5.8](CHANGELOG-v8.5.8.md).

A Council draft may have a saved review card even when a write failure prevented its deferred action from being recorded. Resubmitting that draft in the same conversation now checks for the exact card across the full history of the run. This preserves a one-time refusal and avoids a second approval prompt. An unanswered card remains pending.

Recovery leaves conflicting, expired or consumed decisions untouched. Only the normal dispatcher can execute a restored action after approval.

See [Recovering a Council draft review](../../docs/guide/chat-and-council.md#recovering-a-council-draft-review).
