# M1 Max acceptance · 20261202-r1

## Environment

- MacBook Pro (MacBookPro18,4), Apple M1 Max, 10 CPU cores, 24 GPU cores, 32 GB unified memory.
- macOS 27.2.1 (26B131), arm64, native RID `osx-arm64`. Microsoft Edge 158.0.4370.45.
- Starting free space 141 GiB on the repository volume and 290 GiB on the isolated checkout volume.
- .NET 10.0.404, MSBuild 18.9.15.53019, PowerShell 7.6.5, Node 24.20.0, Python 3.14.7.
- Both apps were running at the start of the session. Installed version agrees between each app's Help page and its `/Applications` bundle metadata. Startup timing, launcher invocation history, and binary build commit remain unverified.
- Run ID selected on this machine. Source bases are the locally available `origin/main` tips and await coordinator comparison. QA branches were created in isolated local clones because the primary repositories' Git metadata was read-only.

## Source and installed app

- QA branch `codex/qa/20261202-r1/m1max`. Source base `77b08cd858fc317db9806411baead57d57063048`. The installed LocalGPT 8.1.6 uses loopback port 65290.
- Companion report on the same local QA branch in the [PublisherStudio checkout](/private/tmp/publisherstudio-qa-20261202-r1/maintenance/validation/VALIDATION-20261202-r1-m1max.md).

## Case evidence

| Case | Mode | Status | UI steps and observed result |
| --- | --- | --- | --- |
| B05 | installed | Pending | Already-running web app showed Help and working navigation. Bundle version agrees. Native install, update and timed startup remain open. |
| B06 | source + installed | Pending | Help opened both installed viewers. Source Debug generated 1,977 HTML source pages and a 5,122-page PDF. The Mermaid gate passed 12 desktop and narrow layouts. PDF p. 36 showed legible multiline labels inside boxes. The raw Mermaid negative fixture was rejected. Edge used 75 pages per chunk on this M1 Max; dry memory thresholds are in the local evidence. Further PDF sample and cross-host coverage remain open. |
| L01 | installed | Pending | Install reported 110 model tags on loopback Ollama. The 110 models under its OpenAI-compatible alias are the same instance. Separate LM Studio port 1234 refused the connection. The RTX 3060, Neo and Steam Deck probes all returned No route to host. The original loopback URI was restored and reverified. Provider writes, reload, stale/duplicate handling and scratch recovery remain open. |
| W01 | installed | Fail | LocalGPT received `localgpt.text.translate` and recorded the one-use approval as consumed (short request ID `5b6c0747`). PublisherStudio received a German result from `translategemma:27b` (Ollama). Number 12 and the line break survived. `{name}` became `{Name}`. The result was inserted and a native publication saved. |
| W04 | installed | Pending | LocalGPT listed one historical encrypted PublisherStudio trust record dated through 14 November 2026 and zero active connections. PublisherStudio initially reported saved trust and disconnected transport. Its Connect control opened a linked session against the existing LocalGPT loopback origin. An existing frontend link approval and the actual W01 request established traffic. Restart and recovery cases remain open. |
| B01 | source | Pass | Cold and warm package restore from a clean baseline path with spaces and Unicode. `dotnet restore src/LocalGPT/LocalGPT.csproj --packages <QA package cache> -p:NuGetAudit=false` exited 0 in 15.58 s and 1.01 s with dependency network access. The regular sandbox run did not complete during the observation window. |
| B02 | source | Pass | `dotnet build src/LocalGPT/LocalGPT.csproj -c Debug --no-restore` and the equivalent Release command exited 0 in 7:16 and 8:52. Both had four nullable-reference warnings and one Ghostscript provisioning warning. The W01 source candidate also built in Debug with the same five warnings. See source hashes below. |
| B03 | source | Pending | LocalGPT compile-only entry point started in the QA branch. Local development and native packaging remain open. |
| B04 | source | Pending | `Clean-Build.ps1 -WhatIf` predicted one removal. A held checkout lock rejected real cleanup. Releasing it allowed removal, and repeating cleanup removed zero objects. Tracked, completed-release, feed and custom-release fixture paths survived. Interrupted process and post-clean rebuild evidence remain open. |
| B07 | source + installed | Pending | 102 commits exist between v7.7.5 and this local baseline. W01 covers the specialist translation path, L01 probes provider discovery, and B06 covers generated docs. Full shipped-change case mapping remains open. |
| L02 | installed | Pending | Awaiting execution. |
| L03 | installed | Pending | Awaiting execution. |
| L04 | installed | Pending | Awaiting execution. |
| L05 | installed | Pending | Local Chat showed a live, accepted streaming request and result for Ollama `tinyllama:1.1b` on loopback. Arithmetic fixture expected `60` and returned `48`, a failed model-quality probe. The app presented send, streaming, stop and regenerate UI. Additional L05 acceptance remains open. |
| L06 | installed | Pending | Awaiting execution. |
| L07 | installed | Pending | Awaiting execution. |
| L08 | installed | Pending | Test Lab displayed its diagnostics and benchmark entry points. Frontend API Smoke → Health returned `GET /health -> 200 OK`. Capability-specific NUTS results remain open. |
| L09 | installed | Pending | Awaiting execution. |
| L10 | installed | Pending | Awaiting execution. |
| L11 | installed | Pending | Awaiting execution. |
| L12 | installed | Pending | Reached Projects, Project Maintenance, SQLite Database, Data Management, Remote Control, DX Functions & 1-Wire, 1-Wire Security, Minecraft Mod Builder, Game Studio and Help through the menu. Action fixtures and persistence remain open. |
| LM01 | installed | Pending | Awaiting execution. |
| LM02 | installed | Pending | Awaiting execution. |
| LM03 | installed | Pending | Awaiting execution. |
| LM04 | installed | Pending | Awaiting execution. |
| W02 | installed | Fail | LocalGPT showed exact one-use approval for `localgpt.vision.ocr` with short request ID `3e06d861`. Picture Studio received a reply saying that LocalGPT returned no OCR data for the synthetic sign. The receipt did not establish a successful OCR dispatch or recognitions. |
| W03 | installed | Pending | Awaiting execution. |
| W05 | installed | Pending | Awaiting execution. |

W01 input was the two-line synthetic fixture `The observatory opens at sunrise. Bring a warm jacket.` followed by `Bring 12 sample cards for {name}.` The returned lines were `Das Observatorium öffnet bei Sonnenaufgang. Bringen Sie eine warme Jacke mit.` and `Bringen Sie 12 Musterkarten für {Name} mit.`

## Fleet routing and model evidence

| Host | Status | Discovery | Exercised distinct routes | Outcome |
| --- | --- | --- | --- | --- |
| M1 Max | Pass | 110 Ollama tags over loopback. The OpenAI-compatible alias was counted once. | 2 | Chat and translation both returned actual replies. |
| RTX 3060 | Blocked | No route to host | 0 | Existing LAN route unavailable from this Mac. |
| MacBook Neo | Blocked | No route to host | 0 | Existing LAN route unavailable from this Mac. |
| Steam Deck | Blocked | No route to host | 0 | Existing LAN route unavailable from this Mac. |
| RX 7900 XTX | Blocked | LAN address absent from runbook | 0 | Address requested. |

| Provider | Host | Tag | Revision/quantization | Role | Status and result |
| --- | --- | --- | --- | --- | --- |
| Ollama | M1 Max loopback | `tinyllama:1.1b` | Unverified | Chat | Provider accepted and streamed a reply. Arithmetic correctness failed, `48` vs expected `60`. |
| Ollama | M1 Max loopback | `translategemma:27b` | Unverified | Translation | Returned the W01 result. Placeholder integrity failed. Chat configuration listed this tag at loopback. |

Coverage is 1/5 live hosts and 2/110 exercised model tags. No five-host Council, five-client timing comparison, complete NUTS inventory or LoRA evaluation ran. Source base `77b08cd858fc317db9806411baead57d57063048`, installed evidence checkpoint `c4d3ea50`, W01 candidate `8eea8223e6d957b613993613b7d486a1466efed8`.

## W01 source candidate

The service now masks named and numbered brace placeholders, restores the exact source spellings, and retries another route when the response drops or duplicates a marker. The regression script compiles and exercises the production service against a synthetic provider. It verifies case preservation, fallback, reordered and repeated markers, duplicate rejection and ordinary translation. The normal Debug build passed with the baseline warning set. The installed binary still needs the native retest.

## Local evidence

- Process executable `/Applications/LocalGPT.app/Contents/Resources/app/LocalGPT` confirmed by `lsof` on the Edge port.
- Build, cleanup and layout receipts are under `/private/tmp/qa-evidence-20261202-r1/localgpt`.
- Debug handbook `LocalGPT-8.1.6.pdf`, 154,872,051 bytes, SHA-256 `efec953404fd9f5aaf0608d6626b072fd33275fba3356de011c72f233badc145`. The Debug handbook had 5,122 pages and no tagged PDF tree or outline reported by inspection.
