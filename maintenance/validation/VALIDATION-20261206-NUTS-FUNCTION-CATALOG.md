# F20 large local function catalog

Codex testing used a temporary SQLite database, the production LocalGPT registry, user-function service, discovery brokers and a loopback Ollama-compatible fixture. Each custom function points at a benign read-only pipeline that returns a fixed value. The fixture supplies provider responses and tool proposals. Model inference and the operator's installed database are outside this test.

## Provider exposure regression

Before the fix, the first native Ollama request contained 71 schemas. The transport sent schemas for a hidden function, a catalog-disabled function and a stale function, even though broker discovery excluded each one. The compact retry exposed the three discovery brokers. Baseline invocation audit ID `a8ed0bfa-6bdd-471b-a513-4ea3ffb67989` identifies the approved read in that temporary test run.

## Verified behavior

Codex testing built the LocalGPT Release assembly with the pinned browser inputs. The build finished with zero errors and four nullable warnings. Tested assembly SHA-256 was `34F4FBFCED1A842EB961CBCDB997D4062018DEAE01B35BA3070BBA307C872D3E`.

| Path | Observed result |
| --- | --- |
| Local saves and catalog policy | Saved 68 user functions. Entry 49 was initially hidden, then appeared after a catalog policy update attributed to Codex testing. Hidden, catalog-disabled, stale and definition-disabled entries stayed excluded. |
| Discovery and exact invocation | Two broker pages returned all 64 eligible custom names in order, 50 plus 14. Entry 49 returned its parameter schema on demand, guarded preview and read-only pipeline result. The altered preview was rejected. SQLite contained the successful operation and step. Operation ID was `8d395cc0-e6ee-41ea-813e-ec4536c361aa`. |
| Ollama chat | The initial request contained all 68 eligible schemas, comprising 64 custom functions, one read and three brokers. A simulated provider rejection triggered the three-broker compact retry. With each broker individually hidden, the native request and subsequent text fallback offered every eligible custom name. |
| Request-specific access | Both strict native and textual lists enforced persisted exposure. The normal broker-enabled request dispatched a proposed eligible function at position 64. Hidden and strict-unlisted proposals produced no read, and rejection hints excluded policy-hidden names. |
| Goal planning | Through `GoalExecutionService.PlanAsync`, the 48-entry full and 8-entry compact planner projections included required eligible entry 64 and excluded the four unavailable names. Saved team preferences and required-function metadata obeyed exposure. A simulated proposal naming the four unavailable routes left them in local missing requirements and excluded them from the accepted plan. |
| Tool disable and repository guards | All 12 cases in `tests/OllamaToolDisable` passed, including streaming, native and textual proposals with tools enabled and disabled. The application static policy and Council wiring checks passed. |

The broker page size is capped at 50 and reports the full eligible total. Model planning ranks a bounded subset, with eligible required functions first. The ordinary native provider request has the complete eligible inventory. The provider-specific compact retries and planner projections are separate from discovery pagination.

## Reproduction

From the repository root, build LocalGPT in Release using its documented prerequisites. The following commands build only the fixtures against the finished application and then exercise both suites.

```powershell
$testBin = (Resolve-Path src/LocalGPT/bin/Release/net10.0).Path
dotnet build tests/LargeFunctionCatalog/LargeFunctionCatalog.csproj -c Release -m:1 -p:BuildProjectReferences=false
dotnet run --project tests/LargeFunctionCatalog/LargeFunctionCatalog.csproj -c Release --no-build
dotnet build tests/OllamaToolDisable/OllamaToolDisable.csproj -c Release -m:1 "-p:LocalGptBin=$testBin"
dotnet run --project tests/OllamaToolDisable/OllamaToolDisable.csproj -c Release --no-build
./build/Assert-ApplicationStaticPolicy.ps1
./build/Assert-CouncilXRoundWiring.ps1
```

Each run creates an isolated SQLite database and fresh operation IDs. Pooling is disabled so the fixture can remove its database after checking the persisted operation and step.
