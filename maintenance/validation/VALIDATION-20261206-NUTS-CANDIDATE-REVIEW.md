# Ordinary Council candidate review and reminder

On December 6, 2026, Codex testing reviewed one native parameter-validation candidate through **Chat → Chat configuration → AI Council → Council learning candidates**. The app ran from the same Release assembly that recorded the original calls. Its database came from a verified copy of the archived synthetic project. No additional inference was needed.

## Evidence available to the operator

The candidate grouped two rejected parameter sets in ordinary Council run `ac59e3f3-1b70-4e3d-9f0e-9ad65d471c97` with five successful read-only lookups in the operator-assisted follow-up `ba18e045-1120-4996-a7ef-33b33ed7126a`. The local `qwen2.5-coder:1.5b` route used the `Pattern reader` role in team `qa-pattern-reader` for both runs. Both final answers failed their frozen exact-match test. [Original Council runs and registry outcomes](VALIDATION-20261206-NUTS-NATIVE-DX.md)

The browser showed five receipt IDs, matching the saved summary limit. Expanding the row exposed all seven with their phases, verdicts and Council run links. Searching for the exact evaluator `dx.native.parameters/localgpt.regex.get` returned the candidate. A nonmatching search produced an empty result. The copied journal contained nine observations in total, including the two run-consent records. All seven candidate receipts could be joined to the original registry operations by hashing each operation UUID.

## Reminder and restart

Codex testing selected **Remind me later** in the isolated browser. The candidate appeared in the Snoozed view. The database recorded one decision on the displayed failure set at `2026-12-06 17:02:36.3021377 UTC`. Its reminder was due exactly 24 hours later, consistent with `CouncilLearningReminderHours`.

The test stopped Kestrel process `11680` and launched process `9772` on the same origin with the same assembly and database. Read-only SQLite verification found the identical decision, evidence version and seven operation receipts after restart. In a fresh browser tab, the default Open view was empty. Selecting Snoozed restored the same role, route and evaluator. The journal contained zero neural policy records throughout.

## Scope

This run covers ordinary Council ingestion, configurable summary display and persisted triage in a source-built app. Both native registry failures came from a real model and the subsequent successful reads used operator-supplied parameter guidance. No training, activation, improvement or new reminder-expiry event was measured. The reviewed build labelled the operation UUID digest **Response SHA-256**. For native parameter evidence the field stores SHA-256 of the operation UUID. The separate schema digest binds the registered parameter schema. [Run and operation receipts, configuration, process identities and journal checks](VALIDATION-20261206-NUTS-CANDIDATE-REVIEW.receipts.json)

## Corrected receipt labels

The source correction in `6ea614c3` labels native evidence **Operation ID SHA-256** and **Parameter schema SHA-256**. The Release build completed with four existing nullable warnings and zero errors. The CouncilLearning regression rendered the compiled component with native and structured-response receipts and checked the labels and values in both the primary and related history views. The corrected assembly (SHA-256 `E5643DFAF50C5C26A9A3F6A6DB48DC9BF68DEE39D1707DE1A46C46393CF9880E`) reopened the same profile. A read-only check at `2026-12-06 17:18:28 UTC` reproduced the seven-receipt projection digest and the stored snooze decision.
