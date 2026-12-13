# Signed GRAFT video handoff and recovery on December 13

Two archived adapted MP4s survived a signed round trip from the [LocalGPT 8.5.4 sender](../../tests/OneWireInteraction/GraftVideoSender.cs) to the [PublisherStudio 5.3.3 receiver](https://github.com/Michi0403/BlazorPublisher/blob/ae3c3bd260cbd0dc456d91c8c40c1f3d88c5a3c4/tests/NativeDelivery/TrainedVideoDelivery.cs). The two original video elements, exact file bytes and both trained identities survived process restart. **Neither adapter passed the independent motion test.** Both remain revoked.

| Archived attempt | Source MP4 SHA-256 |
| --- | --- |
| Text to video `bd3140e7-adbd-406b-aa87-27349ecfccb5` | `7d94f0a12a61f97e8a41fbc450f1b431668d755194029ce70a8bb4ff76d8bf93` |
| Image to video `ea302174-d6ed-4216-ac07-896fdce4c91f` | `a881352041dca01b52002868a15bda908145f0d81833f5262b485533a050a225` |

## What ran

- The [archive check](VALIDATION-20261213-GRAFT-MOTION.md) verified the models, training attempts, adapters, render history and rollback files again. The reference passed. Both baselines and both adaptations still had zero matching frames of nine and zero required movements of eight.
- The [driver](../../tests/Test-GraftVideoDelivery.ps1) checked the original MP4 and deployment digests before staging the files. Each test process had an isolated application profile. The two security services created independent test identities and exchanged public tickets using the existing fixture enrollment routines.
- The sender reconstructed **synthetic** Council registrations and generation completions with the historical deployment, checkpoint and adapter hashes. It published the bytes to the isolated managed store and checked the read-only capability descriptor. A partial adapter identity left a request waiting. An unrelated peer and an incorrect continuation artifact ID were refused.
- The receiver requested 256-byte chunks through the product media downloader. Both applications signed and encrypted the actual envelopes using their own codecs and verified them at the other end. The first transfer used 18 requests and 18 replies across the two clips. The sender checked the peer, message identity, capability, Council correlation, offset and count. The receiver checked the reply binding and native file checksums.
- PublisherStudio inserted two native video objects and saved one publication. A separate Python reader checked the object and page identities, delivery IDs, MIME type, length, 2.25-second duration, verified checksum, exact decoded file representation and all three provenance fields against the archive. Duration was supplied from the earlier nine-frame, four-frame-per-second decode.
- Two new processes reopened the sender's protected receipts, both trust stores and the publication. They completed another 18 signed exchanges without registering the artifacts again. Both original objects were found with no duplicates, the saved publication remained byte-identical and both test trust bindings were revoked.
- A modified reply ID failed cryptographic verification. Separate receiver controls rejected an unsigned continuation, changed adapter identity and corrupted payload. Reopening rejected changed deployment, checkpoint, adapter, removed provenance, missing peer verification and altered native bytes for each video.

The transport used files in the private fixture directory and a test connection. The sender called the media handler directly. No installed link, live Council, network dispatch, frontend approval, model serving, browser playback or live publication was involved. Ordinary UI acceptance still requires the intended binaries, explicit approvals and a qualified model. No application link was created or approved on either installed profile.

## Reproduction

The retained archive and both built Release harnesses are needed. The test ran on Apple silicon with .NET 10, Python 3 and PowerShell. Use separate checkouts at the indicated versions with their normal prerequisites. Run from LocalGPT.

```powershell
dotnet build tests/OneWireInteraction/OneWireInteraction.csproj -c Release -m:1 -p:BuildLocalGptDocumentation=false
dotnet build ../BlazorPublisher/tests/NativeDelivery/NativeDelivery.csproj -c Release -m:1
& ./tests/Test-GraftVideoDelivery.ps1 -Archive artifacts/validation/acorn-846-native.oJzIsM53 -PublisherRoot ../BlazorPublisher
```

Both harness builds passed locally with zero warnings against the already compiled Release application assemblies. Binary comparisons matched each harness copy to its application. The trained image and transcript, typed and Goal workbook, saved trust renewal and LocalGPT 1-Wire regressions also passed. PublisherStudio's [test-only commit](https://github.com/Michi0403/BlazorPublisher/commit/ae3c3bd260cbd0dc456d91c8c40c1f3d88c5a3c4) reached main by fast-forward. Its only push workflow watches the shipped documentation archive and did not run for these tests.
