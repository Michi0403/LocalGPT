# LocalGPT 8.5.6 test candidate

Council participants now keep the original tool permissions and response limits when retrying after a transport failure. A source planner with tools disabled keeps them disabled throughout recovery.

New planning evidence in a version 2 guest comparison includes the initial failed request and the bounded retry. The comparison uses the original planning input. A missing or mismatched first attempt leaves the outcome unmeasured. Earlier receipts are unchanged.

[Changes](maintenance/changelogs/CHANGELOG-v8.5.6.md) · [Qualification](maintenance/validation/ACORN-ZERG-CHECKPOINT.md) · [Comparing three strategies](docs/guide/chat-and-council.md#comparing-three-guest-strategies)
