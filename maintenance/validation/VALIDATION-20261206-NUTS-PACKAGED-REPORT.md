# Packaged native Council report · 6 December 2026

Codex testing opened LocalGPT 8.3.8 in a fresh normal-user Windows x64 profile. The running package was from source revision `c7d86408`, app ZIP SHA-256 `2440470c82f82ee8fbc4ac20f4587e83dda5766e1a3bc5a70e8434cf834af87c`. This was the earlier Windows candidate. The owner review names the later merged build.

## Legacy report download

From Chat, open the Council settings and expand the native assessment controls. Open stored assessment `e39c3297-518c-4e21-aafd-5990a08f65f9` and select **Export native assessment JSON**. Edge downloaded the 3,452-byte file with SHA-256 `7b2eb333d0b1abfbd7dcbcf5ca83f1686033289af8874e45277993d933ff1060`.

The export matched the frozen manifest's identity, route selections, reviewer threshold and denominator. Its case object matched the retained evaluation, including run `5e70b063-bce3-4563-9607-7399576c2c2c`, one measured subject out of one planned, the Correct outcome and two successful turns out of six recorded provider turns. The original manifest uses schema 1 and predates route revision binding and independent reviewer qualification. [Download verification receipt](native-browser-legacy-receipt-20261206.json)

## Calibrated assessment and cancellation

Codex testing imported the synthetic ordering scenario from a ZIP and ran it through the native Council with four exact Ollama subjects, the same four approved reviewer routes, a maximum of two review calls per subject and two required decisions. Calibration `6cda97bb-5671-4c35-8596-f7d648893966` qualified three of four reviewers on two distinct families. The assessment recorded the pinned route revisions and the hash of its scenario in its schema 2 manifest.

| Assessment | Observed subjects | Case and reviewer results | Browser SHA-256 |
| --- | --- | --- | --- |
| `48996dc8-266d-4795-9831-acd5e64bc4aa` | 3/4 | One completed case. Ten Council turns, nine successful. One subject was incorrect, two returned invalid format, and one was unmeasured. Two distinct qualified reviewers rejected the incorrect answer. Its own route was excluded. One invalid-format answer received a single valid review and stayed below the threshold. | `0e4aca408d9a3d561fbb4573a900c350e369932fd347b9a4e07724db216ee800` |
| `22823159-c41c-4e32-954c-572fe697d820` | 0/8 | Cancelled in the app after case dispatch. The first case retained the linked Council's Failed state and all four unmeasured subjects. The second stayed Planned with no dispatch or evaluation file. | `2da994a8c38a4b477de302d06711ae26bcac02f295ea4443c4596d7fcb9f5c51` |

Both Edge downloads agreed with the durable files. The check covered the full planned subject denominator, route revisions and reviewer qualification ID, subject exclusions, boolean decision counts and the distinction between an evaluated failure and a case that had never dispatched. This exercise verifies reviewer and reporting behavior. All subject answers in the calibrated cohort were incorrect, invalid or unmeasured. [Calibrated download receipt](native-browser-calibrated-receipt-20261206.json) · [Cancellation download receipt](native-browser-cancelled-receipt-20261206.json)

## Restart and readback

Codex testing stopped process 15192 with a Windows Ctrl+C event and started process 18224 against the same disposable profile. The installed application DLL had SHA-256 `17a63a24d5863d1ec42f340adbcdf4dfc3a7d1627f9a70e4d66fd87f42744b4d`. Edge reopened both assessments by ID. The second downloads reproduced the original 7,918-byte calibrated JSON and 2,485-byte cancellation JSON, including both SHA-256 values above. Checksums of the manifests, dispatches, evaluations and transcripts also matched across the restart. The case that never dispatched still had no dispatch, evaluation or transcript file.

The original process exited with CLR code `0xe0434352`. When the host's shutdown token was cancelled, the startup-only toolchain initialization service threw an unhandled `OperationCanceledException` from its stop handler. The evidence survived this exit. LocalGPT `1ffce0b3` removes the exception from the no-work stop handler. The maintained OneWire suite exited 0 with a regression that passes an already-cancelled host token to that handler. This source test skipped browser compiler provisioning and handbook generation. Those assets are verified by the release build.

The QA profile uses synthetic fixtures. For reproduction, retain the assessment's manifest, dispatch and evaluation files under `BenchmarkEvidence/native-council/<assessment-id-without-hyphens>`. Compare the exported plan and case order against the manifest and verify the exported case objects against their corresponding durable evaluations. Compare the downloaded digest across browser sessions to detect changes after restart.

## Readback from the corrected installer

The offline x64 installer for `1ffce0b3` installed the application in a new disposable profile. The app ZIP SHA-256 was `254121985010be6dd3b3c7d1e08827e058dcff2a9cddb262f71a3726946f94d7`, the Setup ZIP digest was `c5fe9ba0242edc6a1a87fde9fa30666e7843467add14c3b849426c9e0e041ad0`, and the installed DLL digest was `d93e4ce605b857c0863678e1194847c19108fe35a10309837215285ecabe22ca`. The installed app returned exit code 0 after Ctrl+C on first boot, after restarting with the same profile, and after the Edge exercise. On the third shutdown the database logger caught a final-flush failure involving a disposed `IServiceProvider`. Earlier browser downloads and their verification receipts were already complete.

Codex directly observed the Edge host's exit code. Windows later reused its process ID during the x86 exercise, and the test helper overwrote the earlier exit receipt at its PID-based filename. The first two x64 exit receipts, the Edge host log and both browser downloads remain available.

Codex testing copied the two earlier synthetic evidence families into the disposable profile and opened both in the installed app in Edge. The calibrated report still displayed two independent rejecting reviews for the incorrect answer. The cancelled report displayed one failed case with four unmeasured subjects and a second case that remained Planned. Its evidence directory still lacked any dispatch, evaluation or transcript for that planned case. Both downloads reproduced the original lengths and SHA-256 digests above. Rechecking the downloaded case objects against their stored evaluations also reproduced the original browser verification receipts byte for byte. This verifies readback and export compatibility with the earlier evidence files.
