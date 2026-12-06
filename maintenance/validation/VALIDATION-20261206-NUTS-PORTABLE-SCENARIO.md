# F00 portable scenario and attachment evidence

F00 remains open. On December 6, 2026, Codex testing exported a versioned inline scenario from LocalGPT's scenario form, reopened it in a fresh form instance and froze its executable definition. The scenario ID was `1b50985d-1c76-4972-aba4-1e2969f8bb67`, revision 1. Both forms produced SHA-256 `8E65EB29D3F7B81F90119CE1289523B88FA1E8E3AF67B52D860ABE3CFEB1634F`. Editing the executable prompt produced a different digest.

The test then uploaded two deterministic ZIPs through the Chat upload service. Each contained the same exercise and an order JSON attachment. The exercise declared the relative attachment path and its SHA-256. Changing the order from 12 to 13 units changed both the attachment digest and the ZIP digest. LocalGPT's workspace service reopened each order and verified its bytes.

| Input | ZIP SHA-256 | Order SHA-256 |
| --- | --- | --- |
| 12 units | `2228E8D41FBFC8AE52FD1EAED3C970C298DCBF891803CE82C8415895AD487B57` | `04B4E2F5302D9200A2C50F279B136A7A49FE51C5729BDA2C5689EB5F4A469977` |
| 13 units | `1C189831CEF5FFA153593002F32C04D83F30FC78738E3E60DE12604535AC1668` | `52575A1E2AEA363ABCCE0C1AB948735082267FED0F99BFBB2634068717CC7839` |

The form discarded the top-level `attachments` field on both imports. Both reopened exercises produced the original executable digest. The native run constructs its Council request from the case prompt and frozen team. Binding these uploaded bytes to an assessment, and checking the digest before execution, remain open. [Scenario model](../../src/LocalGPT/BusinessObjects/NutsBenchmarkScenario.cs) and [native request construction](../../src/LocalGPT/Services/NativeNutsAssessmentService.cs)

PublisherStudio's compiled Council form applied the scenario and attachment digest references as external project context. Its envelope factory and encoder serialized the request. LocalGPT's decoder reopened the saved envelope, validated its integrity and recovered the original reference string, team and prompt. The envelope SHA-256 was `CE86DFBCEF12FE131AA503D32B8504EA1035DA9BED02756A335DD03763D5006F`. This was a file-based interoperability check. Launching the assessment from both installed applications, resolving the attached bytes and observing an actual Council outcome still require verification.

The tested LocalGPT assembly SHA-256 was `A410B6CED724A36541B106EC0DD77CE362659F742E14F49DB89BDFD6D290B56B`. The PublisherStudio assembly SHA-256 was `7507E53183363CD16ED3330A9CB6EA8F692813E0473D94B00B530DE1B1E73040`. Run `dotnet run --project tests/NutsWorkspace -- <evidence-directory> --portable-scenario <PublisherStudio.Web.dll>` to retain the ZIPs, envelope and machine-readable receipt. [Reproduction](../../tests/NutsWorkspace/PortableScenario.cs)
