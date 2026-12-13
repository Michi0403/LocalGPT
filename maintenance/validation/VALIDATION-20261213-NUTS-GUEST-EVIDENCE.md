# Protected guest evidence for NUTS

[LocalGPT 8.5.3](https://github.com/Michi0403/LocalGPT/commit/aad55e26796765320abc4b07840d9a03d01c1432) rechecks the Council selection, committed source and first guest receipt when a comparison is assessed, a policy is activated and a new Council requests that policy. It also checks the receipt behind each registered guest training label. The [operator guide](../../docs/guide/chat-and-council.md#checking-a-guest-trial) describes the read-only trial view and rollback.

## Evidence boundary

The existing Human Collaboration path approves an exact trial or training plan. Its protected result pins the serialized contract. The original issuer binds the Council and selected model revision to the exact source receipt, author input digest, output project and revision, optional terminal draft, predeclared check and guest launch. A checked Hyperlight launch must also match the host's ACORN contract and ZERG attempt. Each Council has one original claim. An approved revision retains its own attempt history.

The journal protects digests under the ASP.NET Core Data Protection purpose `LocalGPT.Nuts.GuestJournal.v1`. Each proof binds the exact key, scope, kind and payload. The same transaction records the proof and protected entry in existing storage. The checks depend on the trusted application and its key ring. They cannot certify evidence to an unrelated machine, protect against an issuer with compromised keys, or detect deletion of an entire profile. Historical approvals and observations remain in their original journal format. Missing proofs do not grant eligibility. No retroactive proofs are issued.

A measured result needs an identified launcher and image, ordered launch and finish times, zero exit, complete output and agreement between the typed outcome, stored grade and recomputed digest comparison. An incomplete result stays unmeasured. Mixing runtime identities prevents qualification. The existing author or planner input comparison still applies after the source and guest checks. An activation pins the exact completed set. Loss of that evidence returns new Councils to configured routing. Explicit rollback is available independently.

## Tests on December 13

| Check | Observed outcome |
| --- | --- |
| Native guest join | Six Hyperlight Python executions with fixture Council inputs. The first miss stayed a miss after a successful separately submitted revision and host restart. The other original passed. Only two of 306 planned slots were measured. The incomplete trial did not activate and was rolled back. |
| Guest development training | Three further executions supplied two training labels and one validation label under a distinct registration. The disposable candidate reloaded with current provenance. These were scripted role and source fixtures. No live model was trained or switched. |
| Author and planner comparisons | Both 306-slot synthetic trials passed the positive control. Changed source, claim, choice, evaluator, grade, timing, runtime, proof, threshold and unallocated results blocked activation. Replacement bytes, malformed receipts and unrelated keys returned new runs to configured routing. Restoring evidence restored the original approval. Rollback survived reopening. |
| Genuine mixed runtime control | The fixture issuer recorded two different image identities across 306 otherwise valid measurements. The audit discarded the mixed set and denied activation. |
| Native guest regressions | Eight terminal outcomes and two restart controls passed. Separate revision, concurrent submission, exhaustion, workbench and cold Council draft checks passed. The Council draft test used a fixture transport. |
| Other NUTS checks | 25 paired and 33 three-strategy synthetic controls passed. Prospective prompt validation covered 51 distinct families and 306 planned executions. All 23 evidence scoring checks passed. The accounting, provider fault, large function catalog and Council learning harnesses passed. |
| Native workbook | PublisherStudio 5.3.3 created and reopened the native workbook. All four sender variants passed with learning opted in and out. Recovery checked both dispatch orders, unreadable proof and wrong operation or peer. |
| GRAFT | Isolated MLX base and adapter losses of 3.0777806 and 2.7133021 matched independent CPU scores within 0.000001. Ten altered receipts and ten scoring tests passed. The [Whisper result](VALIDATION-20261213-GRAFT-WHISPER-RELOAD.md) reproduced with 14 ASR tests passing. The separate [video measurement](VALIDATION-20261213-GRAFT-MOTION.md) found no task success. |

## Running the focused tests

Use a disposable home and a local Release build. The native option additionally needs the matching packaged Hyperlight directory adjacent to the test assembly and a host capable of running it. Run the tests sequentially. The native test launches six small guests. It uses no installed Council endpoints.

```sh
dotnet build tests/NutsNeural/NutsNeural.csproj -c Release -m:1 -p:BuildLocalGptDocumentation=false
fixture=$(mktemp -d)
cp -R tests/NutsNeural/bin/Release/net10.0 "$fixture/suite"
cp -R src/LocalGPT/bin/Release/net10.0/hyperlight "$fixture/suite/hyperlight"
(
    export HOME="$fixture" CFFIXED_USER_HOME="$fixture"
    set -e
    dotnet "$fixture/suite/NutsNeural.dll"
    dotnet "$fixture/suite/NutsNeural.dll" --planner-comparison
    dotnet "$fixture/suite/NutsNeural.dll" --mixed-runtime
    dotnet "$fixture/suite/NutsNeural.dll" --native-guest-proof
)
```

## Remaining comparison

The protected join applies to the application's two-arm trial. It establishes eligibility for each first attempt. It cannot supply the missing fixed-effort third arm, independent action counts or complete time budgets in the [three-strategy protocol](VALIDATION-20261213-NUTS-STRATEGIES.md). Add a separately approved three-arm plan, freeze the allocation and available resources before dispatch, and record actual actions and elapsed time through all terminal paths. Preserve the first grade separately from the final task outcome. Use new independent families and measured ordinary model calls. The installed direct benchmark remains calibration data.
