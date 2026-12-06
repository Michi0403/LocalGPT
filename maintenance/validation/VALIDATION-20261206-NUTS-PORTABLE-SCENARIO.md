# F00 portable scenario and attachment evidence

## Original reproduction

On December 6, 2026, Codex testing exported a versioned inline scenario from LocalGPT's scenario form, reopened it in a fresh form instance and froze its executable definition. The scenario ID was `1b50985d-1c76-4972-aba4-1e2969f8bb67`, revision 1. Both forms produced SHA-256 `8E65EB29D3F7B81F90119CE1289523B88FA1E8E3AF67B52D860ABE3CFEB1634F`. Editing the executable prompt produced a different digest.

The test then uploaded two deterministic ZIPs through the Chat upload service. Each contained the same exercise and an order JSON attachment. The exercise declared the relative attachment path and its SHA-256. Changing the order from 12 to 13 units changed both the attachment digest and the ZIP digest. LocalGPT's workspace service reopened each order and verified its bytes.

| Input | ZIP SHA-256 | Order SHA-256 |
| --- | --- | --- |
| 12 units | `2228E8D41FBFC8AE52FD1EAED3C970C298DCBF891803CE82C8415895AD487B57` | `04B4E2F5302D9200A2C50F279B136A7A49FE51C5729BDA2C5689EB5F4A469977` |
| 13 units | `1C189831CEF5FFA153593002F32C04D83F30FC78738E3E60DE12604535AC1668` | `52575A1E2AEA363ABCCE0C1AB948735082267FED0F99BFBB2634068717CC7839` |

Before the fix, the form discarded the top-level `attachments` field on both imports. Both reopened exercises produced the original executable digest. The reproduction is committed at `2eb46e29`.

PublisherStudio's compiled Council form applied the scenario and attachment digest references as external project context. Its envelope factory and encoder serialized the request. LocalGPT's decoder reopened the saved envelope, validated its integrity and recovered the original reference string, team and prompt. The envelope SHA-256 was `CE86DFBCEF12FE131AA503D32B8504EA1035DA9BED02756A335DD03763D5006F`. This was a file-based interoperability check. Launching the assessment from both installed applications, resolving the attached bytes and observing an actual Council outcome still require verification.

The tested LocalGPT assembly SHA-256 was `A410B6CED724A36541B106EC0DD77CE362659F742E14F49DB89BDFD6D290B56B`. The PublisherStudio assembly SHA-256 was `7507E53183363CD16ED3330A9CB6EA8F692813E0473D94B00B530DE1B1E73040`. Run `dotnet run --project tests/NutsWorkspace -- <evidence-directory> --portable-scenario <PublisherStudio.Web.dll>` to retain the ZIPs, envelope and machine-readable receipt. [Reproduction](../../tests/NutsWorkspace/PortableScenario.cs)

## LocalGPT attachment binding

The scenario editor now accepts a ZIP containing a root `scenario.json` and UTF-8 files declared by relative path and SHA-256. It verifies the original bytes and exports the text inline with the declaration. Direct benchmark tasks, native Council subjects and independent reviewers receive the same reference data. The answer key stays in the scorer. Native restart rechecks the digest before provider dispatch. [Attachment reader](../../src/LocalGPT/Services/NutsBenchmarkAssessment.Attachments.cs), [editor](../../src/LocalGPT/Components/Shared/NutsBenchmarkScenarioEditor.razor), [native request construction](../../src/LocalGPT/Services/NativeNutsAssessmentService.cs)

The two original ZIPs passed the editor ZIP callback, JSON export, and fresh JSON import. The legacy inline exercise retained its original identity.

| Order | Frozen definition SHA-256 | Held-out case data SHA-256 |
| --- | --- | --- |
| 12 units | `459BCFDBA558157E0DDA10F516A6679B8A4BFE924F71A2713FD6595E7D66B098` | `D54A8B0464981C8EC5BDE866514A6A0F01EC84D13557D51402C3B757153FEF34` |
| 13 units | `C6E75795F42BBDF1FDAFA6B8F2CC4E989E39650B4324D88D3EE012891C3CC022` | `7BFA69D7A907766A752F1434A5A141229C57F12C94CBFCD71095C471160CB2F6` |

Negative controls cover a missing file, altered sidecar bytes, altered inline text, traversal, case-insensitive duplicate paths, and an undeclared file. A native Council fixture received the exact verified order on first dispatch and after restart. Changing the attachment in the persisted manifest rejected a further resume before any new Council call. [Portable package fixture](../../tests/NutsWorkspace/PortableScenario.cs), [native dispatch fixture](../../tests/NativeCouncilContext/NativeAssessmentRecovery.cs)

The Release build also passed the editor regression that blocks dispatch of a previously valid form until the operator explicitly discards the failed import. The direct benchmark task included the verified order. The controlled native Council read its unit count from the received order and LocalGPT's objective scorer recorded the result.

The cross-application fixture passed the bound scenario and attachment identities through the compiled PublisherStudio Council form and LocalGPT envelope decoder. The final fixture run `LocalGPT-F00-26b02add0f744a8c96d9ae22b32802a0` recorded envelope SHA-256 `2385E3CF8592D7CD0541381E1F6B0A73554AB9C6D46A16A54848CC7B3C47663C`. The LocalGPT assembly SHA-256 was `34F4FBFCED1A842EB961CBCDB997D4062018DEAE01B35BA3070BBA307C872D3E`. The PublisherStudio assembly SHA-256 was `65FC41121B5D02F2EDEEFCBB24AD2827ED8A1388A73E439C3CB1781E0A0556A4`.

F00 still requires a live paired peer dispatch, attachment resolution on the receiving installation and an observed provider outcome. The file-based envelope and controlled Council fixture establish separate parts of that path.

The post-merge fixture used LocalGPT `1ffce0b3` and the PublisherStudio 5.2.9 assembly installed from the sealed Windows candidate. It reproduced the scenario and both attachment identities, rejected all six invalid packages, and decoded envelope SHA-256 `650fd4dd81974b988c63aa7e41d751ac4cc77ceec03a270793dd88a9a50512d9`. [Application identities and run log digest](VALIDATION-20261206-NUTS-POSTMERGE-REGRESSIONS.json)
