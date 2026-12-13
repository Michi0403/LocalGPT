# Council review recovery on December 13, 2026

[8.5.8](https://github.com/Michi0403/LocalGPT/commit/c4d70f294a0e9053621130af2b3e8eeaacea37f0) closes a refused action and preserves the existing queue entry. [8.5.9](https://github.com/Michi0403/LocalGPT/commit/01c8906cb443fbb0f92e878626c8b2c1a70ee47b) also recovers a card whose queue insert never committed. Use 8.5.9 for new comparisons. Both changes reached main by fast-forward. Neither changes the installed app, historical decisions or the evaluation format.

## Failure and repair

On 8.5.7 the [isolated draft trial](VALIDATION-20261213-NUTS-DRAFT-EXHAUSTION.md) stopped after an independent inspection of a comment-only file. One exact execution request remained pending. A repeated submission in the same conversation kept that request. Declining through the compiled review card left the unstarted work pending without a heartbeat. The first repeat after that consumed the refusal. The next repeat opened another card. The same source then had two deferred rows, with neither attempted. A submission in another conversation has its own fingerprint and was excluded from this reproduction.

The [8.5.8 regression](../../tests/OneWireInteraction/CouncilDraftDecline.cs) checked that the refusal, decision version and completion of the deferred row commit together. The original identifiers, decision time and completion time survived a process restart, duplicate submission and a stale card. No attempt, approval consumption, terminal score or guest claim appeared. Both dispatch paths returned zero actions. Changing the Council, project, revision, conversation, review hash or parameter bytes failed exact lookup.

A second control declined a card before two producers enqueued the same unregistered placeholder. One closed row survived. The editor refused stale and pending-only overrides. Only an explicit edit using the current decision version returned the placeholder to pending. A second refusal closed the same row at version three. The placeholder has no handler. No one approved the source review.

## Loss between commits

The [interruption test](../../tests/OneWireInteraction/CouncilApprovalHandoff.cs) uses a new private SQLite profile for each path. The first process injected a failed approval insert after the source review was saved. The second submitted the same draft and injected a failed deferred insert after the card was saved. The third reopened that state. These are database write failures followed by cold starts, without terminating any running application.

On 8.5.8, resubmitting while unanswered restored the card. Declining before resubmission instead produced two cards, one consumed and one queued, with zero attempts. The 8.5.9 gate searches for the exact saved card under the same lock used for new decisions. It checks the Council, operation, kind, review correlation and canonical invocation fingerprint. Only the internal review creator marks this recovery path. It cannot grant authorization or run the handler. An existing queue entry retains its original identity.

| Card before two resubmissions | Observed on 8.5.9 |
| --- | --- |
| Unanswered, followed by 65 unrelated cards | Original pending card, decision version zero, one unstarted action |
| Declined, followed by 65 unrelated cards | Original declined card, decision version one, unconsumed, one closed action |
| Previously consumed refusal | One unchanged historical record, no action scheduled |
| Two conflicting cards | Both unanswered records unchanged, no action scheduled |

The [driver](../../tests/Test-CouncilReviewRecovery.ps1) ran fifteen application processes. The [parent process](../../tests/OneWireInteraction/CouncilReviewRecovery.cs) reopened the database with a fresh read-only EF Core context after each step. It compared review, card, project, revision and deferred action identities and checked that no learning record was created. It uses the same entity mappings as the product. The initial SQLite trigger reproduction was replaced by scoped [EF Core save events](../../tests/OneWireInteraction/HandoffSaveFailure.cs). The harness now matches changed entities, operation and run in the test database, counts the injected faults and makes no schema changes.

On the unanswered branch, one cold process injected a failure before EF saved the deferred status change. Another interrupted the transaction after EF had written the feedback and other changes to SQLite but before commit. The compiled card reported that saving had failed. In both cases the action and card stayed pending, no feedback survived and the decision version stayed at zero. A third process retried the refusal and the stale card. The same action closed once, decision version one persisted and exactly one feedback record survived. The operation never started.

## Strategy evidence

Each candidate passed the draft coordinator, separate native Hyperlight and synthetic comparisons below. The draft and native blocks each covered only 3 of 459 slots. The independent replays correctly withheld gain estimates. The draft test measured three exhausted drafts, each with one planning attempt, three author sends, two assignments and one action. A fourth selected case reached a pending review and then refusal outside the three scored slots. The reviewer and author were scripted. Time in ordinary, fixed and learned order was 846, 1,280 and 858 ms on 8.5.8, then 1,183, 864 and 871 ms on 8.5.9.

The native blocks each used five actual executions on fixture sources, two reviewed revisions, and two, four and four actions. The learned revision alone passed in that block. Six separate native runs tested original grades, a separate repair, three development grades, disposable training and reload. The complete synthetic controls deliberately changed 150 decisions and yielded a gain of 149/150. None of these are evidence of ordinary model improvement. Never pool these plans.

| Build and trial | Plan SHA-256 | Evidence SHA-256 |
| --- | --- | --- |
| 8.5.8 draft | `c1d6a9df9cad871f8981b5fd1d1428bb28ea5fce70daa189e244fc7af29febc6` | `8ea63343946cb90e0177724adb50326363e7ba060031ae196dcaab66f2426c0f` |
| 8.5.8 native | `5116fe207a4f16c42c9ffe007ca8e36fe25db6226ef1e4942e2112fe93ea3052` | `7d8a91c69df2a41267e3b6e9a0f71c1dbdb927cd66f45e3dcce78e6df6832dad` |
| 8.5.8 synthetic | `0a37ff27b04aad6b08962b1f92bb9ff12fb267209cf34365526a3ae6d9571e7b` | `d0e46feccdb77fbcce54873e33333890b3f618f91581bddc7db7091c4af8354f` |
| 8.5.9 draft | `824643652c51af251a4bd688cc01b17ccba06e22d38908bd54100e6fb9ac2723` | `adefd65593d6a5ca855dc8af9ab60debf0fca209df46960d2ff1a6bca808c26b` |
| 8.5.9 native | `305905bc82deb00b694491ba1a49655cd38d545930e8be6b0aff49cdb15564ea` | `9cabcd9c55c1628c48c216e57c73a14f44d7b3d1a343c962b061fd13ef5c405b` |
| 8.5.9 synthetic | `d6ac45111d9a71fd37a20463297b5dae8a876c680ac8a07a450654806efd4170` | `5f881a022e290e5d2108db32809c7d43ac56e6f64b3362ac9f871a73cf490765` |

## Reproduction and follow-up

Build LocalGPT and OneWireInteraction in Release on macOS arm64. Run `pwsh -NoLogo -NoProfile -File tests/Test-CouncilReviewRecovery.ps1` from the repository root. The [draft reproduction](VALIDATION-20261213-NUTS-DRAFT-EXHAUSTION.md#reproducing-the-block) uses the same isolated home and database for each phase of that separate trial. After its pending replay, run the same harness with `--draft-trial-decline` and then `--draft-trial-declined` on that same profile. The second command reopens the existing refusal. Use fresh directories for each new plan.

The [EF Core test commit](https://github.com/Michi0403/LocalGPT/commit/7da6124c53ac9605854b7a89f954900e77ca116d) also provides aggregate learning counts on a read-only connection. The test profile had 30 observations, 28 graded, 43 neural records and zero learning decisions. The installed profile had ten observations, none graded, zero neural records and zero learning decisions. This command starts no application host and applies no migrations.

```sh
dotnet tests/OneWireInteraction/bin/Release/net10.0/OneWireInteraction.dll --learning-counts "$HOME/Library/Application Support/LocalGPT/localgpt-memory.db"
```

Next, check what the operator sees when an interrupted review has no matching queue entry, including previously consumed and conflicting cards. Keep the approved path separate. Exercise exact execution, independent verification and consumer receipt readback only under the normal authorizations. Preserve the approval and action boundaries through restart, repair and rollback.
