# Paired workbook recovery and GRAFT checks

December 13, 2026 on Apple silicon. The application assemblies matched the Release outputs for [LocalGPT 8.4.6](https://github.com/Michi0403/LocalGPT/commit/f1c28d302d49c5af212c0e89379be32ea822841a) and [PublisherStudio 5.3.2](https://github.com/Michi0403/BlazorPublisher/commit/8c8904f82ac3529340b164ec89b68621107223ce). The [receiver test extension](https://github.com/Michi0403/BlazorPublisher/commit/9e8d2ec74e5d986cc382dec1feabcac7778925ce) adds a Goal mode to the existing native workbook test. The sender consumes the original response and XLSX.

## What the workbook test established

The two applications agreed on a workbook containing text, numbers, booleans, empty cells and a same-sheet SUM. The receiver created a native spreadsheet, saved it and reopened it in a new process. Two concurrent replays returned the same object and bytes with no additional insertion. A conflicting request was rejected. The separate crash test exited with code 97 between native save and receipt completion and recovered one spreadsheet.

The 3,544-byte XLSX from the paired run had SHA-256 `A8DEABC07B65F06AE92858D523AFBAE0518D40360E7D96B771FA8484050E8AE5`. Independent ZIP and XML inspection confirmed one sheet, 14 populated cells, a text identifier with leading zeros, two absent cells and literal formula-like text. The cached B4 result of 20 equaled the sum of B2 and B3.

LocalGPT independently constructed the expected proposal. A changed download left the Goal pending. With the original bytes, the recovered Goal linked the ACORN contract, ZERG attempt, Council run and native destination. Repeating the normal refresh after cold recovery preserved the attribution.

| Fixture memory choice | Proposal observations | Receiver effect | Goal |
| --- | --- | --- | --- |
| Save | One envelope and one typed-cell verdict on the fixture author | One ungraded team-level readback with no model route | Completed |
| Do not save | None | None | Completed |

An initial test used a manually assembled legacy remote checkpoint. Recovery correctly suppressed saving when the original memory preference was unknown. The paired test now uses the production checkpoint factory with both explicit fixture choices. A valid receiver effect records delivery. It supplies no semantic grade or activation permission.

The transport, approval records and Council response are simulated. The receiver, native spreadsheet, sender verification and isolated evidence stores are real. This test covers a canonical JSON proposal with no worksheet override. The same source digest cannot be assumed for fenced, reformatted or operator-renamed workbooks. A signed installed trial, semantic grading and transfer to new task families remain separate requirements.

## Reproduce the paired test

Use the two neighboring checkouts on macOS. Run from LocalGPT after building each application and its harness in Release. This sequence creates fresh profiles and keeps the fixture for inspection.

```sh
set -e
export DOTNET_USE_POLLING_FILE_WATCHER=1 DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false
mkdir -p artifacts/validation
trial=$(mktemp -d "$PWD/artifacts/validation/paired-workbook.XXXXXXXX")
receiver="$trial/receiver"
mkdir -p "$receiver/profile"
(
  cd ../BlazorPublisher
  for phase in create replay; do
    CFFIXED_USER_HOME="$receiver/profile" HOME="$receiver/profile" \
      dotnet tests/NativeDelivery/bin/Release/net10.0/NativeDelivery.dll "--goal-workbook-$phase" "$receiver"
  done
)
for mode in memory no-memory; do
  sender="$trial/$mode"
  mkdir "$sender"
  CFFIXED_USER_HOME="$sender" HOME="$sender" LocalGptDatabase__Path="$sender/qa.db" \
    dotnet tests/OneWireInteraction/bin/Release/net10.0/OneWireInteraction.dll \
      --paired-workbook-goal "$sender" "$receiver" "$mode"
done
```

## GRAFT checks on disposable profiles

The InstructPix2Pix fixture trained for two steps and reloaded on one CPU thread. Synthetic mean squared error fell from 1.143361 to 1.103289. The native base edit also completed.

The CogVideoX fixture used CPython 3.12.10, Torch 2.8.0, Diffusers 0.35.2, Transformers 4.56.2 and PEFT 0.17.1. The image test environment lacked video dependencies. SentencePiece 0.2.1, ImageIO 2.37.2 and imageio-ffmpeg 0.6.0 were added only in scratch storage. Both pipelines trained for four optimizer steps and passed independent reload. The compiled GraftCogVideoX harness then used the 8.4.6 assembly and the same seeded fixtures to test managed training, exact serving, mode separation and revocation.

| Mode | Managed attempt | Adapter digest prefix | Base MP4 prefix | Adapted MP4 prefix |
| --- | --- | --- | --- | --- |
| Text to video | `bd3140e7-adbd-406b-aa87-27349ecfccb5` | `3B5CCC7C627E` | `90F73FD69129` | `7D94F0A12A61` |
| Image to video | `ea302174-d6ed-4216-ac07-896fdce4c91f` | `3D9CC5E26352` | `ADD1668EFD36` | `A881352041DC` |

The complete adapter and MP4 digests matched the [December 10 records](VALIDATION-20261210-GRAFT-COGVIDEOX.md). Independent FFmpeg decoding found nine 16 × 16 RGB frames at four frames per second in each of six served MP4s. Both post-revocation files matched their original baseline bytes. Python emitted the existing semaphore cleanup warning at shutdown. These small fixtures remain unqualified for real media quality.

The PublisherStudio trained-image and transcript fixtures passed native save and replay. Two additional isolated transcript runs used the saved managed Whisper outputs with adapter digests starting `A0C31CA7D37F` and `622756D0DAB8`. Each matched its original deployment, checkpoint revision, adapter digest and held-out audio digest. Both transcripts matched SHA-256 `1F2B177D4A5F20AEFE7D9BF44BB76DBB1D8CE656F8E65BC416651B01577B4EE5`. The receiver reopened each native Story and checked the exact text, provenance and duplicate replay. Both inputs came from earlier trials. This establishes no new recognition improvement or live delivery.
