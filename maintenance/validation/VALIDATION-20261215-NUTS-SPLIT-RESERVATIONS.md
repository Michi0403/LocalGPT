# Training and validation reservations across restarts

Unreleased LocalGPT source after 8.8.2, December 15, 2026.

## Why the change matters

The same task family could enter training through an ordinary Council dataset and validation through a registered guest plan. The earlier checks compared trained policies with one another and guest plans with one another. A guest registration without a verdict left a gap between those checks. Isolated SQLite tests reproduced the conflict in both orders on the preceding build.

Registration now checks prior policy examples. Dataset review and training check prior examples and guest plan reservations. The comparison uses normalized family names and case-insensitive prompt digests. Relabeling the same prompt cannot change its split. A review before registration grants no ability to train after a conflicting registration. Other controls for prior trials, stock movements and guest claims still apply.

## Verification

- The [NUTS neural fixture](../../tests/NutsNeural/Program.cs) reopened the service with the same temporary database and keys. It checked the two registration orders, a stale review, a Unicode-equivalent family, a renamed prompt with lowercase digest, a compatible same-split control and zero extra journal entries from rejected actions.
- The default and planner comparisons passed on the rebuilt Release assembly. Mixed runtime identities prevented qualification of 306 fixture observations. The draft comparison covered 456 synthetic guest receipts, 915 actions, consent, partial work, approval, changed evidence and rollback.
- The Council learning suite passed typed-cell and balance checks, scope and movement isolation, receiver readback, replay and restart. The application build finished with four unrelated nullable warnings and zero errors. Documentation regeneration and provisioning of auxiliary browser and guest runtimes were disabled for that local build.

All training, approval and lifecycle simulations used disposable profiles. The installed EF Core inventory returned ten observations, zero graded, zero committed sources and no policies, guest plans or trials. These checks do not establish any improvement on a live model. Keep the [operator review](../../docs/guide/chat-and-council.md#checking-a-dataset-before-training) and separate training approval for new evidence.
