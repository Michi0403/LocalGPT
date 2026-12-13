# Signed Whisper Story status on December 13, 2026

Two fresh LocalGPT and PublisherStudio process pairs exchanged encrypted, signed status requests and results for one native Story. The receiver reopened the same object and read its text back from the embedded DOCX. Both new status requests preserved the exact archived Whisper provenance. The source deployment remains revoked.

## Scope of the test

The [driver](../../tests/Test-GraftStoryStatus.ps1) accepted only the workbench test payload at SHA-256 `34bef1acc0c02c14455ff763616646224eb098e0acb03aa3ee660f159939e39a`. It independently checked the text digest. The earlier [Whisper measurement](VALIDATION-20261210-GRAFT-WHISPER-LORA.md) describes the model, training and serving path. The current separate CPU reload still measured five errors over 26 words in both arms. Average loss fell from 0.9005273 to 0.8567245. None of the three hypotheses changed.

The [native creation fixture](https://github.com/Michi0403/BlazorPublisher/blob/2a433a906028f08dc7ad623845fe9c43d676e626/tests/NativeDelivery/TrainedTranscriptDelivery.cs) used a new disposable publication, editor session and document request. Its own test approval followed the pending state and the check that no native Story had yet appeared. Initial creation used the existing synthetic receiver input. The original deployed transcript and its ten source fields stayed fixed. The test did not repeat the operator training or publication action.

The [LocalGPT sender](../../tests/OneWireInteraction/GraftStoryStatus.cs) and [PublisherStudio receiver](https://github.com/Michi0403/BlazorPublisher/blob/2a433a906028f08dc7ad623845fe9c43d676e626/tests/NativeDelivery/TrainedStoryStatus.cs) shared the disposable pairing and protected frame transport used by the [video test](VALIDATION-20261213-GRAFT-VIDEO-HANDOFF.md). LocalGPT made exactly one `WorkStatusRequest` per process pair through the production document delivery store and connection registry. PublisherStudio authenticated the request, read the stored receipt, and protected the reply. A different peer, original request, correlation or editor session, and a request without authentication all returned no receipt. The application profiles had fresh test identities. Both sides revoked test trust after the second read.

LocalGPT authenticated each reply and verified the document request, correlation, editor, publication, page, Story and all ten source fields. Its fresh profile had no approved outgoing dispatch. The delivery store correctly declined to record an unsolicited completion. In a separate process the receiver reopened the original Story, verified the exact text, native bytes and source binding, accepted the duplicate replay and rejected a different adapter. The driver's saved receipt stayed byte-identical across the two reads and final replay.

These tests used the compiled LocalGPT 8.5.9 and PublisherStudio 5.3.3 libraries, test-only transport, temporary keys and isolated storage. The new signed traffic was status-only. Acceptance still requires the live application link, an ordinary approved sender action, a separately approved receiver action and positive reconciliation against the approved dispatch after restart. No live operator approval, installation or policy changed. This check provides no evidence of improved recognition.

## Reproduction on macOS arm64

Build the two products and their Release test projects `tests/OneWireInteraction` and `tests/NativeDelivery`. Use the original local test archive and the [receiver test commit](https://github.com/Michi0403/BlazorPublisher/commit/2a433a906028f08dc7ad623845fe9c43d676e626). From the LocalGPT checkout run the following command.

```sh
pwsh -NoLogo -NoProfile -File tests/Test-GraftStoryStatus.ps1 -Archive artifacts/.acorn-graft-840/evidence/whisper-live-workbench -PublisherRoot ../BlazorPublisher
```

The existing video test passed again on the same pair of builds, with 18 signed reads and replies before restart and another 18 afterwards. The two MP4s and trained identities reopened without duplicate insertion. Neither adapter passed the independent motion measurement.
