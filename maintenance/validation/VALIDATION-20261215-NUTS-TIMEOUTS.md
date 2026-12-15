# NUTS host interruptions and continuation timeouts

December 15, 2026. Unreleased change after LocalGPT 8.8.2. The installed 8.4.0 parent and both published releases were left intact.

## Regression and remedy

In the original controlled test the gateway answered HTTP 502, the model was unavailable, and all three planned cases were sent. The direct scheduler now checks the pinned route after a broken HTTP stream or an HTTP 408, 502, 503 or 504 response. It retains the original error category and receipt. The host must pass its existing model, revision and capability checks before the next unstarted case can run. HTTP 400 still follows the ordinary request error path.

In a separate continuation the original implementation dispatched work after a timeout on the second call. The continuation now uses the same operational failure classification during receipt reconciliation, after each task and between profiles. A fresh preview can pick up the untouched cases. The timed-out case requires a separately approved operational retry.

## Local checks

- The Release build completed with four existing nullable warnings and zero errors. Documentation regeneration and provisioning of auxiliary browser and guest runtimes were disabled for this isolated service build.
- [Host recovery](../../tests/NutsCaseAccounting/HostRecoveryQualification.cs) checked request errors, unavailable gateways and a truncated stream alongside the existing rotation, identity, cancellation and reconnection scenarios. The unavailable route produced one receipt for one attempt.
- A controlled loopback HTTP server returned 503. With the original revision available again, the next two cases ran once each. With a different revision, the same response left both unstarted.
- [Continuation](../../tests/NutsCaseAccounting/ContinuationQualification.cs) used two profiles with four cases each. Timeouts on calls two and four left six and four unstarted cases respectively. A new preview completed exactly those cases and retained one operational failure. Stale previews were rejected.
- The complete `NutsCaseAccounting` suite passed against the rebuilt assembly. All 17 groups in `tests/Test-NutsEvidenceScoring.ps1` passed, including SQLite evidence queries and interrupted report recovery.

## Installed assessment

The rebuilt accounting tool verified a private snapshot through 01:34:08 UTC, with 29,330 of 56,800 finals and 16,617 correct. Of 27,470 outstanding, 5,815 belonged to the Mac and 21,655 to the RTX 3060. The continuation digest was unchanged at `4dad8f2c74693aab6eeb44bb73b192d8d93f96f0b6cf231f7fe6acc4cf19dcfe`. The current run predates writer leases, so it still needs a terminal report before any continuation. No physical host was disconnected, no original file was changed and no benchmark model received a request from these checks.
