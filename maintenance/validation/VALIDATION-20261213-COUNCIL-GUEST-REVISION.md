# Council guest revision checks

December 13, 2026 on Apple silicon. This development case asks for the sum of the positive entries in a list. A reviewed Python snippet summed every entry and produced 16. The original host check required 20. The draft filtered the list to positive values. Hyperlight ran both sources in separate guests.

The fixture uses the application service registrations, Council participant pipeline, sandbox host, persisted checks, native runtime and a new process for replay. It substitutes a deterministic streaming provider and simulated operator clicks. It never submits a request to an installed model. The exposed exercise is ineligible for a held-out comparison.

## Result on 8.5.2

The final fixture passed both processes. Council request `6220ded4-023a-4a09-80a9-a45dbec04df4` produced a draft for failed run `93d75fa6-27ef-431f-920f-3cc55bac0bb1`. Run `4b2dbd3d-40dc-16fa-bec8-2f265779c8f6` passed under the original check. A separate SHA-256 calculation over the original and revised bytes and both normalized stdout values matched the persisted receipts. The runtime identities were equal. Neither source nor the task text appeared in the two saved receipts.

| Guest | Source SHA-256 |
| --- | --- |
| Original | `3034A296159313DBFEADE25D4D1E960FF155BDD1C704BAE9049ACD305E326A70` |
| Revision | `FD1ED8807DE5F018045323B3FC98A342942C78349A248BD27C0D8A9FD826E1D3` |

The separate compiled workbench test passed both the project and exhaustion gates. Its concurrent requests reserved only one revision. After a simulated interruption during reservation, recovery kept the revision spent. The initial isolated startup under the macOS temporary alias failed the profile path check. Using the physical checkout path for the disposable home passed without relaxing isolation. Building the two harnesses sequentially resolved contention on the SDK static web asset cache.

## What to check

The model receives the operator's task, original source, runtime and general feedback. The provider fixture checks for one user message, no automatic tools, no project delivery and no observed or expected stdout values or digests. A different project, a changed source, cancellation or a stale model revision must stop before streaming.

Plain prose, unchanged code, two fenced blocks and the wrong language must leave the editor review pending. A usable proposal must leave only one guest receipt until execution is explicitly submitted. A missing confirmation, modified attributed source or change to the original check must leave the repair available. An operator edit has no Council attribution.

The second guest must match the saved check with the same runtime files. Reopening the disposable profile must recover exactly two runs with the Council request, task, route, model revision and revised source linked by their identifiers or digests. The original failure stays in the journal. Both guest attempts are spent. The UI test independently checks the compiled workbench's project scope and the absence of a third attempt.

## Reproduce both processes

Build the application and OneWireInteraction in Release on a host with a provisioned Hyperlight Python guest. Run from LocalGPT with a fresh test directory. On macOS, use a physical path so Foundation resolves the disposable home consistently.

```sh
set -e
mkdir -p artifacts/validation
trial=$(mktemp -d "$PWD/artifacts/validation/council-guest.XXXXXXXX")
app=src/LocalGPT/bin/Release/net10.0
testbin=tests/OneWireInteraction/bin/Release/net10.0
cmp "$testbin/LocalGPT.dll" "$app/LocalGPT.dll"
cp -R "$testbin" "$trial/suite"
cp -R "$app/hyperlight" "$trial/suite/hyperlight"
for phase in guest-revision guest-revision-replay; do
  CFFIXED_USER_HOME="$trial" HOME="$trial" LocalGptDatabase__Path="$trial/qa.db" \
    dotnet "$trial/suite/OneWireInteraction.dll" "--$phase" "$trial"
done
```

Independent model generation, an actual human review through Chat and learning transfer to a fresh task remain separate acceptance steps.
