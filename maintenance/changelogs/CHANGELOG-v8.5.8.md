# LocalGPT 8.5.8 candidate

This update follows [8.5.7](CHANGELOG-v8.5.7.md).

Declining a pending request now closes its unstarted deferred action with the decision. If the request arrives at the queue after the refusal, it starts in the declined state with zero attempts. An explicit, version-checked edit of the saved decision can return never-started work to the ordinary approval dispatcher.

When a Council resubmits a reviewed draft, LocalGPT checks for the exact prior execution request in that run, project, revision and conversation. An existing request keeps its original operation and decision. A missing request follows the approval gate. A repeated submission cannot itself authorize a build.

See [Recovering a Council draft review](../../docs/guide/chat-and-council.md#recovering-a-council-draft-review).
