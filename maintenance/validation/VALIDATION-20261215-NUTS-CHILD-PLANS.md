# Reopening postponed NUTS cases after a partial restore

December 15, after LocalGPT 8.8.2. The [operator guide](../../docs/guide/chat-and-council.md#continue-postponed-direct-nuts-cases) describes preview and confirmation.

## Two reproduced failures

In the [continuation fixture](../../tests/NutsCaseAccounting/ContinuationQualification.cs) the first child stopped after a connection failure. A second child finished the three remaining cases. Removing only its last link left a contiguous list with one entry. The old preview offered the three completed cases again. In another test changing a successful receipt's failure field to a timeout exposed a completed case for an operational retry.

## Recovery

Each new child now records its position in the continuation log inside its frozen plan before dispatch. The service reads the parent bindings of unlisted plans under the private evidence root. It reconstructs the missing links in memory, checks their order and compares the saved profile, task positions, revision and retry mode with the associated child evidence. Preview reports the number of links recovered for the selected route. It does not repair or replace any evidence.

A retry requires agreement between the failure, the last completed attempt and the matching terminal entry when a terminal report exists. Unfinished attempts remain uncertain. Operational failures still need separate confirmation. The service refuses conflicting evidence, duplicate positions and gaps. An unreadable plan can prevent safe reconstruction. A legacy child with recorded work and no sequence requires its original link. A backup that omits both a whole child and its link cannot establish that the child ran.

## Local verification

- The Release build completed with four existing nullable warnings and zero errors. Local documentation regeneration and auxiliary runtime provisioning were disabled. The accounting fixture used a byte-identical copy of that assembly.
- New service instances recovered a missing final link and all three links together, including an explicit retry. The tests covered missing receipts, duplicate and skipped sequence numbers, a conflicting child report, both forms of a changed failure receipt, stale previews and an intact older link.
- Under controlled timeouts at calls two and four of eight, the first link was removed. The next preview offered six and four untouched cases respectively. Completing those cases produced exactly eight original sends and one outstanding operational retry in each trial. The replacement child used the next sequence number. The missing link stayed absent.
- The accounting suite and all 17 [evidence checks](../../tests/Test-NutsEvidenceScoring.ps1) passed. This used synthetic providers, isolated profiles and a controlled local HTTP fixture.
- A separate read-only replay of the archived 04:28 UTC snapshot reproduced the [prior continuation](VALIDATION-20261215-NUTS-TIMEOUTS.md) format and the original snapshot digest `3744c2e26785ef6c30988d4d6efee1f70f64a1cf9395a727eed7880217eb96a6`. The 29,827 final receipts left 5,318 local cases and 21,655 network cases outstanding. No live continuation was prepared or sent.

Continue tracking the installed parent through its terminal report. Verify the complete evidence tree before authorizing any continuation. Keep calibration apart from independent task evaluation and training.
