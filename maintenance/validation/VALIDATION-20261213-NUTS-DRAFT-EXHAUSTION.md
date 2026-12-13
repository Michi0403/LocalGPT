# NUTS single-file draft exhaustion in LocalGPT 8.5.7

On December 13, 2026 the [8.5.7 candidate](https://github.com/Michi0403/LocalGPT/commit/3d802f47bc3f4699fbc04f6537d64c0fce205e1e) passed the draft coordinator, journal and independent replay checks below on macOS arm64. The version 3 comparison is evaluation only. The test host uses its own SQLite database, signing material, synthetic development labels, approval inputs and model replies. No installed model, held-out user case or approved user policy was used.

## What qualifies

The [operator guide](../../docs/guide/chat-and-council.md#when-a-new-draft-exhausts-its-author-assignments) describes the version 3 assignment limit. The comparison pins this limit before selection. The limit includes the original per-file allowance and all configured additional recovery assignments. A mismatch prevents the planning input from qualifying. Version 2 retains its [pre-draft outcomes](VALIDATION-20261213-NUTS-PLANNING-FAILURES.md). No earlier comparison is reinterpreted.

A new single-file draft must start through a successful, newly inserted, typed gateway response with matching database readback. The selected role must plan and author the file. The [attempt collector](../../src/LocalGPT/Services/SourceDraftAttempts.cs) requires each parser rejection to belong to the successful writer of the corresponding assignment. Each response needs its own route and input digest. The [terminal check](../../src/LocalGPT/Services/NutsNeuralPolicyService.DraftExhaustion.cs) binds the persisted review and its project to the protected journal. It rechecks the draft at assessment. Another owner, amended draft, unaccounted assignment, pending approval, missing proof, later commit or cancellation cannot supply the outcome.

An exhausted draft counts as one Council action and zero verified deliveries. The author and planner attempts remain separately inspectable. Normal schema checks can still grade individual responses. The delivery failure supplies no guest stdout training label. The draft stays recoverable.

## Integrated three-arm block

The [application-host fixture](../../tests/OneWireInteraction/CouncilDraftTrial.cs) used the compiler team with one configured neural role shared by planner and author. It ran the ordinary role resolver, source coordinator, automatic coordination-only draft gateway, SQLite assignment and parser services, recovery decision, Council terminal recorder and policy assessment. It passed the role and text of each actual Council message to an in-process HTTP handler. No request reached a provider. The test drove these stages directly, outside the UI. It checked the refusal branch for each policy operation before exercising the test confirmation branch in a fresh test profile.

The test trained a disposable ranker on 12 development examples, reserved 51 separate synthetic families and ran one three-member block. Both available routes were selected across the block. The three stored planner inputs shared one digest. Each member created a fresh project draft and had one initial author assignment and a second assignment through the normal recovery pass. A scripted HTTP 503 on the first author send caused one retry. Both delivered author responses failed parsing. Automatic tools remained off. Repeating the terminal transition created no duplicate.

| Strategy | Planner calls | Author calls | Rejected assignments | Elapsed ms | Delivery |
| --- | ---: | ---: | ---: | ---: | --- |
| Ordinary | 1 | 3 | 2 | 846 | Exhausted |
| Fixed | 1 | 3 | 2 | 1,152 | Exhausted |
| Learned | 1 | 3 | 2 | 839 | Exhausted |

These three members left three recoverable drafts, three terminal receipts and six failed file-schema checks. No guest ran.

A fourth selection covered a different family. The author committed a comment-only file. A distinct route inspected the same bytes and attributed its decision to the exact author and project revision. The test cancelled the Council wait when the gateway paused for execution approval. Exactly one deferred `codegen.review.execute` request remained pending in this disposable database. It had no consumed approval, guest claim, terminal failure or grade. Three cold inspections after policy rollback verified zero execution attempts and the same approval, review, operation and parameter identities. All three read identical exports for both pages. No user approval request was created outside the test profile.

The [standalone comparison](../../tests/NutsTransfer/StrategyComparison.cs) and [independent Python replay](../../tests/Test-NutsStrategyReplay.ps1) agreed on three observations out of 459. Both withheld gain estimates.

The [separate coordinator control](../../tests/OneWireInteraction/CouncilPlanningOutcome.cs) persisted two rejected assignments, then resumed the draft without repeating them or issuing another stop. Two author HTTP failures without recovery also left a recoverable draft. That case had no parser verdict and received no delivery score.

## Other trials on the same binary

| Trial | Observations | Interpretation |
| --- | ---: | --- |
| Integrated coordinator above | 3 / 459 | Three new reviewed drafts. No guest grade. |
| Native Hyperlight block | 3 / 459 | Five actual guest runs using scripted sources and two separate reviewed revisions. Two, four and four actions. The learned revision alone passed. No gain estimate. |
| Complete synthetic control | 459 / 459 | 456 guest fixtures and three draft closures. 305 actions per arm and 150 changed decisions. Deliberately constructed gain of 149/150. |

These are separate plans. Never combine their receipts. The last row is a scorer control. It provides no evidence of improvement by an ordinary model. The [draft controls](../../tests/NutsNeural/DraftStopFixture.cs) exercised partial budgets, edits, missing consent, changed seals, late commits and rollback. Version 1 and 2, the paired planner and author comparisons, the elapsed limit and mixed-runtime controls passed.

| Trial | Plan SHA-256 | Evidence SHA-256 |
| --- | --- | --- |
| Integrated | `a0460b2a0eab660d1e1f1502c4716b88a567e8723c3756539f4ae7334c73b9ab` | `9a823ec5c3af9792f3111c0f3b75bb3ec157e6ef678e635440336107fef70733` |
| Native Hyperlight | `0c77ffc379d81653ac58d2e6f1679bcbfda98172b74ac2960ad1a6d1073d61d2` | `9e59075d68d560830c3bb2bf22ba5bd7b50de906b715e8a262e7afa6dfbc5729` |
| Synthetic | `9511fb2cd328a9323cf0985283124bb05dbaecba0ccf04f19347e70619ef7ca2` | `8e455082c3fbfece6a9eb67fe761eb28af32f7f852e3b9564fee0deb8313ad3c` |

## Reproducing the block

Build the Release versions of LocalGPT, OneWireInteraction and NutsTransfer. From the repository root on macOS run the following in a subshell. Use a fresh private directory for each test. The pins change with the new trial identity and timing.

```sh
(
  set -e
  mkdir -p artifacts/validation
  base=$(mktemp -d "$PWD/artifacts/validation/nuts-draft-test-XXXXXXXX")
  export HOME="$base" CFFIXED_USER_HOME="$base" LocalGptDatabase__Path="$base/qa.db"
  export DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false DOTNET_USE_POLLING_FILE_WATCHER=1
  testhost=tests/OneWireInteraction/bin/Release/net10.0/OneWireInteraction.dll
  dotnet "$testhost" --draft-trial "$base" > "$base/result.log"
  dotnet "$testhost" --draft-trial-replay "$base"
  plan=$(awk '/^Fixture plan/{print $3}' "$base/result.log")
  evidence=$(awk '/^Fixture evidence/{print $3}' "$base/result.log")
  code=0
  dotnet tests/NutsTransfer/bin/Release/net10.0/NutsTransfer.dll --strategy-pages "$base/pages" "$plan" "$evidence" > "$base/report.json" || code=$?
  test "$code" = 1
  pwsh -NoProfile -File tests/Test-NutsStrategyReplay.ps1 -Directory "$base/pages" -PlanSha256 "$plan" -EvidenceSha256 "$evidence" -Report "$base/report.json"
)
```

For the other two comparisons use the [isolated native setup](VALIDATION-20261213-NUTS-GUEST-EVIDENCE.md#running-the-focused-tests) with `--native-guest-strategies-v3` and `--strategy-drafts` and separate new export directories. Expect standalone exit 1 for the incomplete native block and 0 for the deliberately successful synthetic control.

## Next verification

Test an explicit decline, repeat submission and lost acknowledgement for the same deferred review using the isolated interaction harness. Verify that no execution leaks through. On the approved path link the selected author, immutable review, exact approval, checked guest and independent receiver receipt. Exercise repair, restart and rollback. Keep the existing approval gateway in charge of user actions. Reserve fresh independent families and exact model revisions for an ordinary trial only after development evidence and approvals are available.
