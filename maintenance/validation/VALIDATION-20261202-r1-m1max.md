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
| B05 | installed | Blocked | The already-running app responded in Edge and `lsof` identified the installed arm64 executable. The bundle signature passed strict deep verification outside the sandbox. A disposable macOS profile is needed to exercise a native install/update and timed launcher startup without changing the existing application-data root. |
| B06 | source + installed | Pending | Help opened both installed viewers. Source Debug generated 1,977 HTML source pages and a 5,122-page PDF. The Mermaid gate passed 12 desktop and narrow layouts. PDF p. 36 showed legible multiline labels inside boxes. The raw Mermaid negative fixture was rejected. Edge used 75 pages per chunk on this M1 Max; dry memory thresholds are in the local evidence. Further PDF sample and cross-host coverage remain open. |
| L01 | installed | Pending | Five Ollama endpoints are reachable. The initial RTX 3060, Neo and Deck No route to host results cleared on retry. Saved the four remote endpoints as additional bindings and confirmed loopback stayed primary. Reload preserved the setup. The alternate LM Studio port refused connection. Scratch recovery and stale/duplicate handling beyond the alias remain open. |
| W01 | installed | Fail | LocalGPT received `localgpt.text.translate` and recorded the one-use approval as consumed (short ID `5b6c0747`). PublisherStudio received a German result from `translategemma:27b` (Ollama). Number 12 and the line break survived. `{name}` became `{Name}`. The result was inserted and a native publication saved. |
| W04 | installed | Pending | LocalGPT listed one historical encrypted PublisherStudio trust record dated through 14 November 2026 and zero active connections. PublisherStudio initially reported saved trust and disconnected transport. Its Connect control opened a linked session against the existing LocalGPT loopback origin. An existing frontend link approval and the actual W01 request established traffic. Restart and recovery cases remain open. |
| B01 | source | Pass | Cold and warm package restore from a clean baseline path with spaces and Unicode. `dotnet restore src/LocalGPT/LocalGPT.csproj --packages <QA package cache> -p:NuGetAudit=false` exited 0 in 15.58 s and 1.01 s with dependency network access. The regular sandbox run did not complete during the observation window. |
| B02 | source | Pass | `dotnet build src/LocalGPT/LocalGPT.csproj -c Debug --no-restore` and the equivalent Release command exited 0 in 7:16 and 8:52. Both had four nullable-reference warnings and one Ghostscript provisioning warning. The W01 source candidate also built in Debug with the same five warnings. See source hashes below. |
| B03 | source | Pending | Both maintained development builds passed for arm64, Debug in 7:56 and Release in 7:49. `Build-Release.ps1 -CompileOnly` passed in 2:00. The native osx-arm64 packaging pass exited 0 in 11:39 and produced signed PKG, DMG and TAR.GZ outputs. It used `-AllowUnsignedMacPackages` to skip notarization. Production notarization and other RID lanes remain open. |
| B04 | source | Pending | `Clean-Build.ps1 -WhatIf` predicted one removal. A held checkout lock rejected real cleanup. Releasing it allowed removal, and repeating cleanup removed zero objects. Tracked, completed-release, feed and custom-release fixture paths survived. The maintained arm64 Release build then completed in this disposable checkout. A forced interruption test remains open. |
| B07 | source + installed | Pending | 102 commits exist between v7.7.5 and this local baseline. W01 covers the specialist translation path, L01 probes provider discovery, and B06 covers generated docs. Full shipped-change case mapping remains open. |
| L02 | installed | Pending | Awaiting execution. |
| L03 | installed | Pending | Awaiting execution. |
| L04 | installed | Pending | Awaiting execution. |
| L05 | installed | Pending | Local Chat showed a live, accepted streaming request and result for Ollama `tinyllama:1.1b` on loopback. Arithmetic fixture expected `60` and returned `48`, a failed model-quality probe. The app presented send, streaming, stop and regenerate UI. Additional L05 acceptance remains open. |
| L06 | installed | Pending | Saved a five-host model preset, reloaded it, duplicated General Council as a named QA team and explicitly selected the clone. All five hosts completed independent answers and reviews. The local lead produced the correct consensus. Other shipped teams, the large Council and reconnect coverage remain open. |
| L07 | installed | Fail | Three attempts from the General Council selection routed to Learning Round and stopped before independent answers. The first request exceeded 2,048 tokens. Raising only the session setting to 8,192 left the road cap at 2,048. Setting the per-model caps applied 8,192 to the lead, but its workspace-curation request was 8,718 tokens. Explicit QA-team selection avoided the unrelated workflow and completed the same task. Learning Round prompt fit and automatic route selection remain open. |
| L08 | installed | Pending | Test Lab health returned 200. Direct benchmark `03a555d9` sent an actual C# loop-bound task to all five selected routes and received five responses. Three passed the benchmark rubric. The RTX 3060 and Steam Deck answers failed correctness. The full NUTS role matrix remains open. |
| L09 | installed | Pending | Awaiting execution. |
| L10 | installed | Pending | Awaiting execution. |
| L11 | installed | Pending | Awaiting execution. |
| L12 | installed | Pending | Reached Projects, Project Maintenance, SQLite Database, Data Management, Remote Control, DX Functions & 1-Wire, 1-Wire Security, Minecraft Mod Builder, Game Studio and Help through the menu. Action fixtures and persistence remain open. |
| LM01 | installed | Pending | Awaiting execution. |
| LM02 | installed | Pending | Awaiting execution. |
| LM03 | installed | Pending | Awaiting execution. |
| LM04 | installed | Pending | Awaiting execution. |
| W02 | installed | Pending | The Picture Studio OCR retest completed after five-host model discovery. The spreadsheet Council reached LocalGPT but did not return a workbook. Other specialist actions remain open. |
| W03 | installed | Pending | Awaiting execution. |
| W05 | installed | Pending | Awaiting execution. |


| Subcase | Mode | Status | Evidence |
| --- | --- | --- | --- |
| L01 five distinct hosts | Installed | Pass | All five responded to the app probe at 13:52–13:53 Europe/Berlin. The saved catalog contained 315 Ollama route tags at 13:54. |
| L06 five-host independent answers, review and consensus | Installed | Pass | Council `3d0e4151-f8b7-45be-b69b-fe93dbdd7ca3`, five independent answers, five peer reviews, and correct consensus `60`. |
| L06 preset persistence | Installed | Pass | Five checked model identities, session budget and model-specific roads survived reload. The QA team was saved and selected from the chat picker. |
| W01 focused regression | Source | Pass | The regression failed against the baseline. The candidate passed the same test, normal Debug build, compile-only validation, and native package build. Live installed verification remains open. |
| W02 initial OCR | Installed | Fail | LocalGPT showed an exact one-use approval for `localgpt.vision.ocr` (short ID `3e06d861`). PublisherStudio reported that LocalGPT returned no OCR data. |
| W02 OCR retest | Installed | Pass | The exact one-use approval for short request ID `c2b10743` was consumed at 14:36:29 Europe/Berlin. PublisherStudio reported completion with `deepseek-ocr:3b`. The output retained the title, time, date and sample count and was inserted as an editable Picture Studio text layer. The dispatch host was unverified. |
| W02 spreadsheet Council delivery | Installed | Fail | PublisherStudio submitted `305daf62-15f2-4bda-97dc-7f24528b2a1b` with a synthetic SUM/AVERAGE workbook request. LocalGPT history `ac94040c2f0c487d953bbe4f56f61e40` showed the matching fixture, one selected route (`deepseek-ocr:3b` on RX 7900 XTX), and no substantive consensus. Four recorded prompt sizes were 18,467, 12,001, 12,007 and 11,999 tokens against the provider-reported 8,192-token limit. The spreadsheet editor kept showing submitted, with no workbook or actionable error. |

## Council and model evidence

| Machine | Endpoint | Discovered | Exercised distinct tags | Selected Council model | Independent / review latency | Direct C# benchmark |
| --- | --- | ---: | ---: | --- | --- | --- |
| M1 Max | 127.0.0.1:11434 | 110 | 3 | `granite4.2:8b` | 51.1 s / 99.7 s | Pass, quality 1.000, 38.217 s |
| RTX 3060 | 192.168.178.66:11434 | 59 | 1 | `qwen2.5:1.5b` | 4.9 s / 0.9 s | Fail, used `i = 0` and `i < 5` |
| RX 7900 XTX | 192.168.178.68:11434 | 65 | 1 | `qwen3:0.6b` | 3.6 s / 1.6 s | Pass, quality 1.000, 3.220 s |
| MacBook Neo | 192.168.178.77:11434 | 70 | 1 | `smollm2:360m` | 2.7 s / 3.1 s | Pass, quality 1.000, 3.228 s |
| Steam Deck | 192.168.178.74:11434 | 11 | 1 | `gemma3:1b` | 5.6 s / 3.9 s | Fail, kept the original exclusive upper bound |

All rows use Ollama. Exact quantization/revision and physical accelerator remain unverified. The Council reported automatic GPU-layer placement and a maximum of one request per host. The five independent lanes were admitted together at 14:13:18 Europe/Berlin. The lead took 78.8 s for consensus. The benchmark used one deterministic C# loop-bound task, one profile, 4,096 context, 256 output and a 90-second call timeout. The fixture asks to repair `for (var i = 1; i < 5; i++)` so it sums integers 1 through 5. All five returned text. There were three rubric passes, two rubric failures and zero transport failures. The loopback `tinyllama:1.1b` chat and `translategemma:27b` translation were also exercised, so seven endpoint-and-tag combinations were confirmed. Picture Studio also confirmed a `deepseek-ocr:3b` response without identifying which host handled it. The duplicate OpenAI-compatible loopback alias was excluded. The initial network errors were resolved without changing macOS privacy permission. Five-client contention and training coverage remain open.

The initial runs `b90ddeb2`, `82ecf5ef` and `f0cb0da3` recorded the default General selection routing to Learning Round. The workspace-curation stage used 2,048 tokens in the first two attempts and 8,192 in the third. The third sent a request of 8,718 tokens, which the provider rejected. The UI Stop control then ended the run. The separate `QA five-host Council · 20261202-r1 · m1max` clone preserved the General team's three stages when explicitly selected. Its saved preset uses 256 output tokens and roads of 8,192 on the M1 Max and RX 7900 XTX, and 6,144 on the other machines. Both memory and downloadable artifacts were disabled for this chat-only test. Model selection and curated workflow were added for QA on this installation.

W01 input was the two-line synthetic fixture `The observatory opens at sunrise. Bring a warm jacket.` followed by `Bring 12 sample cards for {name}.` The returned lines were `Das Observatorium öffnet bei Sonnenaufgang. Bringen Sie eine warme Jacke mit.` and `Bringen Sie 12 Musterkarten für {Name} mit.`

## W01 source candidate

The service now masks named and numbered brace placeholders, restores the exact source spellings, and retries another route when the response drops or duplicates a marker. The regression script compiles and exercises the production service against a synthetic provider. It verifies case preservation, fallback, reordered and repeated markers, duplicate rejection and ordinary translation. The normal Debug build passed with the baseline warning set. The installed binary still needs the native retest.

## Local evidence

- Process executable `/Applications/LocalGPT.app/Contents/Resources/app/LocalGPT` confirmed by `lsof` on the Edge port.
- Build, cleanup and layout receipts are under `/private/tmp/qa-evidence-20261202-r1/localgpt`.
- Debug handbook `LocalGPT-8.1.6.pdf`, 154,872,051 bytes, SHA-256 `efec953404fd9f5aaf0608d6626b072fd33275fba3356de011c72f233badc145`. The Debug handbook had 5,122 pages and no tagged PDF tree or outline reported by inspection.

## Native packaging artifacts

These artifacts are local QA outputs. The build validated the PKG and DMG. Notarization was skipped for this test.

| File | Bytes | SHA-256 |
| --- | ---: | --- |
| `LocalGPT-8.1.6-osx-arm64-full.pkg` | 489998178 | `246b4c87b54e16191cd790fa448c57d2f0d733600676a9246312354aa58aed68` |
| `LocalGPT-8.1.6-osx-arm64-full.dmg` | 530459610 | `65c323677eccfb58e6cf19634512bccbf032313b060d2c13d29df1732421ace3` |
| `LocalGPT-8.1.6-osx-arm64-full.tar.gz` | 487574794 | `4d42144bcccb356f55209b7ba9aa805ab7a361b3f2289ec7d30a52cc990035fd` |

## Status summary

7 Pass, 4 Fail, 1 Blocked, 23 Pending, 0 Not applicable case/mode rows.

Open or failed cases: B05, B06, L01, W01, W04, B03, B04, B07, L02, L03, L04, L05, L06, L07, L08, L09, L10, L11, L12, LM01, LM02, LM03, LM04, W02, W03, W05, W02 initial OCR, W02 spreadsheet Council delivery.
