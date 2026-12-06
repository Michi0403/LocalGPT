# Installed applications and serving · RTX 3060 · 6 December 2026

## Installed applications

The existing installations opened through their normal launchers on their original profiles. LocalGPT reported 8.2.9+`1006d72586ab30bc049969cab6a2999b085d7256` at loopback port 5000. PublisherStudio reported 5.2.2+`005c5a1297572d44c98189f77d39d9ac9f2d3da6` at port 58071. Ordinary Chat dispatched a synthetic workbook arithmetic request to the selected local Ollama `qwen3.5:2b` route. The model returned a proposed tool invocation instead of the requested two numeric fields. The operation supplied no receiver-effect or learning-transfer evidence.

PublisherStudio's saved-peer prompt attempted reconnect and reported expired 1-Wire trust. Its trust screen showed no current trusted peer. The five-system runbook calls for preserving the existing trust and identity. The receiver-dependent installed cases stop at reconnect on this host.

LocalGPT Human Collaboration recorded six operator responses under “Codex testing · 20261206”. Four approved the requested Council revisit, transcript translation proposal, workbook inspection and bounded web search. The translation approval later showed Consumed. One answer to a Council guidance question requested verification of prerequisites and the actual receiver. One declined screen capture because the addressed peer identified an Ollama model and the task called for document work. The queue displayed zero open requests after these decisions.

PublisherStudio's installed editor saved a two-page synthetic publication. The first download retained the default title. After entering the intended title and committing the field, the editor downloaded `Codex QA 20261206 RTX.pubstudio.json` (18,625 bytes, SHA-256 `242286ab17fe0b1905e2057f78ce2efb4547a41dd6c9263a531e0fc58b59b5bf`). Reopening that file after a full editor reload restored the title, both page names and “Page 1 of 2”. The installed LocalGPT Help viewer rendered the packaged HTML and reported its PDF ready. LocalGPT Chat accepted the same publication through its upload picker, displayed the exact filename and “Uploaded”, and removed it on request. The operator left the Chat composer empty. These observations cover the applications' local file paths. Authenticated peer delivery still requires a trusted connection.

## Exact serving probe

The direct diagnostic `tests/Test-NutsExactServing.ps1` compared both catalog digests before sending a bounded generation request to each route. Local Ollama reported 0.40.21. Both responses returned HTTP 500 with diagnostic `unordered_map::at: key not found` and zero answer characters.

| Arm and tag | SHA-256 from the catalog, matching the expected value | Request ID | Start UTC |
| --- | --- | --- | --- |
| Base · `codex-nuts-gguf-base:all57` | `83ff6cfaa0971d2081527d7be26bddfae54739875e2ec2de382ed073ac9c5148` | `e6a5fa9e-2c34-4862-b463-aafad4f8cc5e` | 13:58:39.6117227 |
| Candidate · `codex-nuts-gguf-lora:all57` | `a7aadbce05a1f0e07b181c0134873e8d85b05a04a921019c0a2d0c3a26890c0b` | `03b90bd1-1788-4e1d-afd3-5049e9193eac` | 13:58:40.2513770 |

Both responses are operational failures. There are zero assessed competence cases for this pair. Ollama's model metadata and the local historical exports identify the actual GGUF layers as `24ec53fd…578ead5fb` and `f8f18050…dbb5ec01`. S4 previously reproduced the serving failures on 0.40.19. [Historical S4](NUTS-ACCEPTANCE-7.9.4.md#s4-exact-ollama-pair)

The original CPU fixture used three training rows, two evaluation rows and six steps. All four available token IDs were special. Applying all 14 LoRA matrix pairs to the original base reproduced all 21 saved merged tensors exactly. Zero tensors changed from the base. The last checkpoint and exported adapter have the same digest. Fresh F16 conversion using archived llama.cpp revision `10e9780154365b191fb43ca4830659ef12def80f` reproduced both deployed GGUF layer hashes byte for byte. The current trainer rejected this exact tokenizer at normal job preflight before writing an output directory. [Inputs, converter and tensor checks](VALIDATION-20261206-NUTS-LORA-LINEAGE.json)

## Five-system observations

The read-only probes from the RTX host used the version and tags endpoints at the runbook addresses starting at 14:06 UTC. Only the local service returned an inventory. A missed probe says nothing about a remote machine's training capability.

| Target | Current provider inventory from RTX | Prior native or remote evidence |
| --- | --- | --- |
| RTX 3060 | 59 tags, 59 digests, Ollama 0.40.21 | Historical CUDA training, independently served adapter. Current installed Chat observation and exact-pair diagnostics above. |
| M1 Max | HTTP request exception | Two native MLX trainings. In the structured trial the base passed 2/4 and adapter 1/4 at each tested setting. |
| MacBook Neo | Timed out | Installed local service and saved/reopened Publisher document and image. |
| RX 7900 XTX | Historical LAN address timed out. Its current address is unconfirmed. | Installed Windows and ROCm training evidence. |
| Steam Deck | Timed out | Earlier remote Ollama routes. The runbook designates this host as an Ollama provider. |

The [ledger](VALIDATION-20261206-NUTS-QUALIFICATION.md) links the exact revisions and original host reports. Current native runs of the candidate binaries remain outstanding.

A second read-only check on 6 December used the same five configured addresses outside the build sandbox. At 16:13:08 UTC, the RTX loopback service returned Ollama 0.40.21 and 59 model tags. The M1 Max address refused the connection at 16:13:11 UTC. The MacBook Neo, previous RX address and Steam Deck each exceeded the three-second deadline at 16:13:14, 16:13:17 and 16:13:20 UTC respectively. Only the RTX host supplied current provider inventory. The other four hosts’ current native acceptance results remain unknown.

A parallel recheck at 17:50 UTC returned the same results. RTX had 59 tags and 59 revision digests. M1 Max refused the connection. The Neo, last recorded RX address and Deck reached the three-second deadline. A read-only count of the original LocalGPT Human Collaboration database still showed zero Pending requests after the Codex decisions.

At 18:31 UTC, after the latest-main integration, the RTX loopback still returned Ollama 0.40.21 with 59 tags and 59 revision digests. M1 Max refused the connection. The Neo, last recorded RX address and Deck again reached the three-second deadline. The original LocalGPT Human Collaboration database still showed zero Pending requests.

## Mandatory scenario

| Mission steps | Evidence still needed on the installed candidate |
| --- | --- |
| 1–3 · Submit, run, evaluate | Run `41847d73-52b6-4240-900b-0c1ddb0ff2e7` executed from 14:12:40 to 14:13:04 UTC on the selected local `llama3.2:1b` and `qwen3.5:2b` routes. Five lanes reached a terminal state. Two qwen calls returned HTTP 400 `OllamaContextBudgetExceeded`. The coordinator requested human review. The requested sum 36 and mean 12 were never verified as a published two-field answer. The queue then showed zero open approvals. The candidate builds still need one ordinary run joined to its independently evaluated weakness. |
| 4–7 · Ingest, retain, present, approve | The same failure ID in the durable candidate and its operator decision. The older approval queue entries belong to separate operations. |
| 8–10 · Train, compare, determine outcome | Frozen independently worded families with real baseline and treatment outcomes. The historical exact pair failed serving. |
| 11–14 · Activate, restart, submit, consume | A qualifying comparison, approved policy transition, installed restart and actual request receipt for a new ordinary task. |
| 15–18 · Verify, retain, roll back, detect recurrence | Objective result joined to the same run and revision, verifiable rollback and a second ordinary weakness. |
