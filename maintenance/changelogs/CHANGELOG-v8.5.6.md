# LocalGPT 8.5.6 candidate

This update follows [8.5.5](CHANGELOG-v8.5.5.md).

Council recovery now carries the original participant's tool setting and allow list, output ceiling, role and final answer recovery limits, and any pinned author into the bounded retry. This fixes a planner retry that could request a client with automatic tools enabled when the original assignment disabled them.

Version 2 guest comparisons count the initial planning transport failure and its retry separately within one Council action. They check the first input across strategies and require a matching model revision. A host that declines a retry leaves one failed attempt. An uncertain recovery cannot supply a planning failure score.

Use the [inspection guide](../../docs/guide/chat-and-council.md#when-planning-ends-before-a-guest-runs) for new trials. Existing assessments retain the evidence they recorded.
