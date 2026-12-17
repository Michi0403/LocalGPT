# Radeon RX 7900 XTX direct NUTS calibration

Interim review through 10:16 UTC on December 17, 2026. The RX has completed **20 of 65 installed routes** without interruption. Each route covers the same 71 calibration tasks at five requested token settings. For uninterrupted calibration across all three hosts, **63,900 positions are final** and **62,494 are graded**.

| Host | Final positions |
| --- | ---: |
| Mac · Apple M1 Max · 32 GB unified memory | 35,145 |
| Windows · GeForce RTX 3060 · 12 GB VRAM · 16 GB DDR5 RAM | 21,655 |
| Windows · Radeon RX 7900 XTX · 24 GB VRAM · 64 GB RAM | 7,100 |
| **Total** | **63,900** |

The closed Mac and RTX run accounts for 56,800 positions, including 1,404 ungraded. The RX series adds 2 ungraded positions. The totals exclude the stock workbook, disposable probe, harder tasks, held-out tests and training. [Mac and RTX final validation](VALIDATION-20261216-MAC-RTX-FINAL.md)

**Coverage including interrupted routes** reaches 7,454 final RX positions out of 23,075 planned. Across all three systems, 64,254 positions are final and 62,848 are graded. Both counts exclude 1 uncertain delivery. The [interrupted routes](#interrupted-routes) contribute 354 final positions to coverage only.

## Combined coverage through the first G05 case

The Publisher image and video tasks grade written answers. See [Windows media evidence and the Mac exchange replay](VALIDATION-20261217-RX-MEDIA.md) for diffusion, video and speech checks in the same grid. Those checks have separate denominators and do not increase the position totals below.

The [shared grid](../../public-results/council-results.json) covers 225 model and host combinations. Each has 355 direct positions and two separate [stock workbook cases](VALIDATION-20261213-ACORN-STOCK-REPLAY.md). The RX workbook count below assumes the same two cases for each installed route. The grid has no results for those 130 cases yet.

| Scope | Final | Outstanding |
| --- | ---: | ---: |
| M1 Max · 35,145 direct and 198 workbook | 35,343 | 0 |
| RTX 3060 · 21,655 direct and 122 workbook | 21,777 | 0 |
| RX 7900 XTX · direct including partial coverage | 7,454 | 15,621 |
| RX 7900 XTX · workbook | 0 | 130 |
| RX development and diagnostics · 16 initial and 28 in G01–G03 | 44 | 0 |
| RX development and diagnostics · G04 | 1 | 11 |
| RX development and diagnostics · G05 | 1 | 11 |
| **Defined cases** | **64,620** | **15,773** |

The 80,393 cases measure coverage only. Finals include ungraded outcomes. The 15,621 unresolved direct positions comprise 44 untouched routes (15,620 positions) and one uncertain delivery that must stay on hold. The 354 final positions on the interrupted route are counted once here, outside the uninterrupted grid scores.

The [RX training and diagnostic cases](VALIDATION-20261217-RX-ACORN.md) are separate from the grid. One G04 case passed guest verification. Another ran after a rebuild changed the registered conditions and remains excluded. The other ten are on hold. Neither the excluded submission nor the uncertain direct delivery may be replayed. G05 added twelve fresh cases and the first finished ungraded. The outstanding count includes 15,750 unattempted direct and workbook cases, 11 unsent G05 cases and 12 positions that cannot proceed under the current plans. Probes, child runs, retries, offline replays and fitting operations do not add cases. Future development and independent held-out work are outside this total.

## RX results by model

The **All five** column counts distinct tasks passed on the first attempt at every setting. A single task can contribute up to five first-try passes. Retry calls are additional attempts on existing positions.

| Model | First try / 355 | All five / 71 | Retry passes | Retry calls | Format failures | Wrong answers | Ungraded | Median / P95 (s) | Observed allocation |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| `qwen3:30b` | 330 | 66 | 0 | 0 | 6 | 19 | 0 | 4.108 / 13.708 | All VRAM, all five settings sampled |
| `qwen3:32b` | 326 | 61 | 0 | 0 | 1 | 28 | 0 | 20.892 / 55.400 | All VRAM, sampled contexts 2048, 9728 · partial VRAM, sampled contexts 17408, 25088, 32768 |
| `qwen3-coder:30b` | 310 | 62 | 0 | 0 | 0 | 45 | 0 | 0.171 / 0.576 | All VRAM, all five settings sampled |
| `qwen3:4b` | 307 | 59 | 0 | 0 | 7 | 41 | 0 | 4.870 / 17.052 | All VRAM, all five settings sampled |
| `qwen3:8b` | 285 | 57 | 0 | 0 | 5 | 65 | 0 | 5.215 / 10.986 | All VRAM, all five settings sampled |
| `qwen2.5-coder:14b` | 275 | 55 | 0 | 0 | 5 | 75 | 0 | 0.377 / 1.134 | All VRAM, all five settings sampled |
| `deepseek-r1:8b` | 237 | 4 | 0 | 0 | 86 | 32 | 0 | 10.250 / 33.191 | All VRAM, all five settings sampled |
| `deepseek-coder-v2:16b` | 235 | 47 | 0 | 0 | 6 | 114 | 0 | 0.125 / 2.549 | All VRAM, all five settings sampled |
| `codegemma:7b` | 190 | 38 | 0 | 0 | 20 | 145 | 0 | 0.192 / 0.312 | All VRAM, context capped at 8192 |
| `qwen2.5-coder:1.5b` | 185 | 37 | 0 | 0 | 15 | 155 | 0 | 0.109 / 0.149 | All VRAM, all five settings sampled |
| `qwen3:1.7b` | 185 | 37 | 0 | 0 | 0 | 170 | 0 | 0.982 / 3.765 | All VRAM, all five settings sampled |
| `deepseek-r1:14b` | 180 | 36 | 0 | 0 | 100 | 75 | 0 | 7.442 / 13.617 | All VRAM, all five settings sampled |
| `qwen2.5:1.5b` | 180 | 36 | 0 | 0 | 5 | 170 | 0 | 0.112 / 0.182 | All VRAM, all five settings sampled |
| `deepseek-coder:6.7b` | 135 | 27 | 0 | 0 | 20 | 200 | 0 | 0.166 / 0.383 | All VRAM, context capped at 16384 |
| `qwen2.5-coder:0.5b` | 105 | 21 | 0 | 0 | 5 | 245 | 0 | 0.064 / 0.106 | All VRAM, sampled contexts 25088, 32768 |
| `qwen3:0.6b` | 93 | 17 | 0 | 0 | 15 | 247 | 0 | 0.799 / 1.933 | All VRAM, all five settings sampled |
| `deepseek-r1:1.5b` | 60 | 12 | 0 | 0 | 150 | 145 | 0 | 1.921 / 3.614 | All VRAM, all five settings sampled |
| `deepscaler:1.5b` | 48 | 8 | 0 | 3 | 155 | 150 | 2 | 2.426 / 14.285 | All VRAM, all five settings sampled |
| `gemma3:1b` | 25 | 5 | 0 | 0 | 71 | 259 | 0 | 0.151 / 0.259 | All VRAM, all five settings sampled |
| `codegemma:2b` | 2 | 0 | 0 | 0 | 345 | 8 | 0 | 2.381 / 4.424 | All VRAM, context capped at 8192 |
| **Total** | **3,693** |  | **0** | **3** | **1,017** | **2,388** | **2** | | |

## Task results

The [shared scoreboard data](../../public-results/council-results.json) covers all three systems in one grid. Search by model, task or role, then select a score for details. Historical scores have role totals only. When present, each `calibration.taskOutcomes` string represents one task in `settings` order. The digits 0 through 4 mean first-try pass, retry pass, format failure, wrong answer and ungraded, respectively.

The lists below group tasks by first-try success. A task in **Some settings** passed at least once on the first attempt. The **No first-try passes** group includes wrong answers, format failures, ungraded positions and any task that passed only after a retry. The website distinguishes those outcomes for every position.

<details>
<summary>codegemma:2b · 0 of 71 tasks passed at all five settings</summary>

**Some settings (1)**

`C# remainder` (2/5).

**No first-try passes (70)**

`adaptive-model-benchmark 1`, `adaptive-model-benchmark 2`, `ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `ascii-hot-seat-showcase 2`, `configuration-steward 1`, `configuration-steward 2`, `csharp-modern-host-development 1`, `csharp-modern-host-development 2`, `dynamic-web-research 1`, `dynamic-web-research 2`, `embedded-firmware-wiring 1`, `embedded-firmware-wiring 2`, `game-director-runtime 1`, `game-director-runtime 2`, `game-engine-extension-development 1`, `game-engine-extension-development 2`, `game-project-development 1`, `game-project-development 2`, `game-project-discovery 1`, `game-project-discovery 2`, `game-project-playtest 1`, `game-project-playtest 2`, `game-scene-art-curation 1`, `game-scene-art-curation 2`, `general 1`, `general 2`, `general-project 1`, `general-project 2`, `green-dragon-runtime-story 1`, `green-dragon-runtime-story 2`, `initial-setup-assistant 1`, `initial-setup-assistant 2`, `java-hosted-development 1`, `java-hosted-development 2`, `kernel-creature-tournament 1`, `kernel-creature-tournament 2`, `knowledge-assisted-coding-subagents 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `learning-round 2`, `minecraft-development 1`, `minecraft-development 2`, `neural-training 1`, `neural-training 2`, `openscad-team 1`, `openscad-team 2`, `powershell-build-development 1`, `powershell-build-development 2`, `program-compiler-team 1`, `program-compiler-team 2`, `project-release-orchestration 1`, `project-release-orchestration 2`, `publisher-audio 1`, `publisher-audio 2`, `publisher-image 1`, `publisher-image 2`, `publisher-panel 1`, `publisher-panel 2`, `publisher-video 1`, `publisher-video 2`, `spreadsheet-team 1`, `spreadsheet-team 2`, `whisper-assistant 1`, `whisper-assistant 2`, `C# checked overflow`, `Layout reading order`, `Independent label`, `Publisher catalog before edits`.

</details>

<details>
<summary>codegemma:7b · 38 of 71 tasks passed at all five settings</summary>

**All five settings (38)**

`adaptive-model-benchmark 1`, `adaptive-model-benchmark 2`, `configuration-steward 2`, `dynamic-web-research 1`, `embedded-firmware-wiring 1`, `game-director-runtime 1`, `game-engine-extension-development 2`, `game-project-development 1`, `game-project-discovery 2`, `game-scene-art-curation 2`, `general 1`, `general 2`, `general-project 1`, `green-dragon-runtime-story 1`, `green-dragon-runtime-story 2`, `initial-setup-assistant 2`, `java-hosted-development 1`, `java-hosted-development 2`, `knowledge-assisted-coding-subagents 1`, `learning-round 1`, `learning-round 2`, `neural-training 2`, `openscad-team 1`, `openscad-team 2`, `program-compiler-team 2`, `project-release-orchestration 1`, `publisher-audio 2`, `publisher-image 1`, `publisher-image 2`, `publisher-panel 1`, `publisher-panel 2`, `publisher-video 1`, `spreadsheet-team 1`, `whisper-assistant 1`, `whisper-assistant 2`, `C# checked overflow`, `Independent label`, `Publisher catalog before edits`.

**No first-try passes (33)**

`ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `ascii-hot-seat-showcase 2`, `configuration-steward 1`, `csharp-modern-host-development 1`, `csharp-modern-host-development 2`, `dynamic-web-research 2`, `embedded-firmware-wiring 2`, `game-director-runtime 2`, `game-engine-extension-development 1`, `game-project-development 2`, `game-project-discovery 1`, `game-project-playtest 1`, `game-project-playtest 2`, `game-scene-art-curation 1`, `general-project 2`, `initial-setup-assistant 1`, `kernel-creature-tournament 1`, `kernel-creature-tournament 2`, `knowledge-assisted-coding-subagents 2`, `minecraft-development 1`, `minecraft-development 2`, `neural-training 1`, `powershell-build-development 1`, `powershell-build-development 2`, `program-compiler-team 1`, `project-release-orchestration 2`, `publisher-audio 1`, `publisher-video 2`, `spreadsheet-team 2`, `C# remainder`, `Layout reading order`.

</details>

<details>
<summary>deepscaler:1.5b · 8 of 71 tasks passed at all five settings</summary>

**All five settings (8)**

`adaptive-model-benchmark 1`, `embedded-firmware-wiring 2`, `game-engine-extension-development 2`, `game-project-development 1`, `kernel-creature-tournament 1`, `learning-round 2`, `powershell-build-development 1`, `Independent label`.

**Some settings (2)**

`spreadsheet-team 2` (4/5), `whisper-assistant 1` (4/5).

**No first-try passes (61)**

`adaptive-model-benchmark 2`, `ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `ascii-hot-seat-showcase 2`, `configuration-steward 1`, `configuration-steward 2`, `csharp-modern-host-development 1`, `csharp-modern-host-development 2`, `dynamic-web-research 1`, `dynamic-web-research 2`, `embedded-firmware-wiring 1`, `game-director-runtime 1`, `game-director-runtime 2`, `game-engine-extension-development 1`, `game-project-development 2`, `game-project-discovery 1`, `game-project-discovery 2`, `game-project-playtest 1`, `game-project-playtest 2`, `game-scene-art-curation 1`, `game-scene-art-curation 2`, `general 1`, `general 2`, `general-project 1`, `general-project 2`, `green-dragon-runtime-story 1`, `green-dragon-runtime-story 2`, `initial-setup-assistant 1`, `initial-setup-assistant 2`, `java-hosted-development 1`, `java-hosted-development 2`, `kernel-creature-tournament 2`, `knowledge-assisted-coding-subagents 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `minecraft-development 1`, `minecraft-development 2`, `neural-training 1`, `neural-training 2`, `openscad-team 1`, `openscad-team 2`, `powershell-build-development 2`, `program-compiler-team 1`, `program-compiler-team 2`, `project-release-orchestration 1`, `project-release-orchestration 2`, `publisher-audio 1`, `publisher-audio 2`, `publisher-image 1`, `publisher-image 2`, `publisher-panel 1`, `publisher-panel 2`, `publisher-video 1`, `publisher-video 2`, `spreadsheet-team 1`, `whisper-assistant 2`, `C# remainder`, `C# checked overflow`, `Layout reading order`, `Publisher catalog before edits`.

</details>

<details>
<summary>deepseek-coder-v2:16b · 47 of 71 tasks passed at all five settings</summary>

**All five settings (47)**

`adaptive-model-benchmark 1`, `adaptive-model-benchmark 2`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `configuration-steward 1`, `configuration-steward 2`, `csharp-modern-host-development 2`, `dynamic-web-research 2`, `game-director-runtime 1`, `game-director-runtime 2`, `game-project-development 1`, `game-project-development 2`, `game-project-discovery 2`, `game-project-playtest 1`, `game-scene-art-curation 2`, `general 1`, `general 2`, `general-project 1`, `general-project 2`, `green-dragon-runtime-story 2`, `java-hosted-development 1`, `java-hosted-development 2`, `kernel-creature-tournament 1`, `knowledge-assisted-coding-subagents 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `learning-round 2`, `minecraft-development 2`, `neural-training 1`, `neural-training 2`, `openscad-team 2`, `powershell-build-development 1`, `program-compiler-team 1`, `publisher-audio 2`, `publisher-image 2`, `publisher-panel 1`, `publisher-video 1`, `publisher-video 2`, `spreadsheet-team 1`, `spreadsheet-team 2`, `whisper-assistant 1`, `whisper-assistant 2`, `C# remainder`, `C# checked overflow`, `Layout reading order`, `Independent label`, `Publisher catalog before edits`.

**No first-try passes (24)**

`ascii-doom-council-adventure 1`, `ascii-hot-seat-showcase 2`, `csharp-modern-host-development 1`, `dynamic-web-research 1`, `embedded-firmware-wiring 1`, `embedded-firmware-wiring 2`, `game-engine-extension-development 1`, `game-engine-extension-development 2`, `game-project-discovery 1`, `game-project-playtest 2`, `game-scene-art-curation 1`, `green-dragon-runtime-story 1`, `initial-setup-assistant 1`, `initial-setup-assistant 2`, `kernel-creature-tournament 2`, `minecraft-development 1`, `openscad-team 1`, `powershell-build-development 2`, `program-compiler-team 2`, `project-release-orchestration 1`, `project-release-orchestration 2`, `publisher-audio 1`, `publisher-image 1`, `publisher-panel 2`.

</details>

<details>
<summary>deepseek-coder:6.7b · 27 of 71 tasks passed at all five settings</summary>

**All five settings (27)**

`adaptive-model-benchmark 2`, `ascii-hot-seat-showcase 1`, `configuration-steward 1`, `configuration-steward 2`, `csharp-modern-host-development 2`, `game-director-runtime 1`, `game-project-playtest 1`, `general 1`, `general-project 2`, `java-hosted-development 1`, `java-hosted-development 2`, `learning-round 1`, `minecraft-development 2`, `neural-training 2`, `powershell-build-development 1`, `program-compiler-team 2`, `publisher-audio 1`, `publisher-audio 2`, `publisher-image 1`, `publisher-image 2`, `publisher-panel 2`, `spreadsheet-team 1`, `spreadsheet-team 2`, `whisper-assistant 1`, `C# checked overflow`, `Independent label`, `Publisher catalog before edits`.

**No first-try passes (44)**

`adaptive-model-benchmark 1`, `ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 2`, `csharp-modern-host-development 1`, `dynamic-web-research 1`, `dynamic-web-research 2`, `embedded-firmware-wiring 1`, `embedded-firmware-wiring 2`, `game-director-runtime 2`, `game-engine-extension-development 1`, `game-engine-extension-development 2`, `game-project-development 1`, `game-project-development 2`, `game-project-discovery 1`, `game-project-discovery 2`, `game-project-playtest 2`, `game-scene-art-curation 1`, `game-scene-art-curation 2`, `general 2`, `general-project 1`, `green-dragon-runtime-story 1`, `green-dragon-runtime-story 2`, `initial-setup-assistant 1`, `initial-setup-assistant 2`, `kernel-creature-tournament 1`, `kernel-creature-tournament 2`, `knowledge-assisted-coding-subagents 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 2`, `minecraft-development 1`, `neural-training 1`, `openscad-team 1`, `openscad-team 2`, `powershell-build-development 2`, `program-compiler-team 1`, `project-release-orchestration 1`, `project-release-orchestration 2`, `publisher-panel 1`, `publisher-video 1`, `publisher-video 2`, `whisper-assistant 2`, `C# remainder`, `Layout reading order`.

</details>

<details>
<summary>deepseek-r1:1.5b · 12 of 71 tasks passed at all five settings</summary>

**All five settings (12)**

`adaptive-model-benchmark 2`, `configuration-steward 2`, `game-project-development 1`, `game-project-discovery 2`, `general-project 1`, `java-hosted-development 1`, `learning-round 1`, `neural-training 2`, `openscad-team 1`, `publisher-audio 2`, `Independent label`, `Publisher catalog before edits`.

**No first-try passes (59)**

`adaptive-model-benchmark 1`, `ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `ascii-hot-seat-showcase 2`, `configuration-steward 1`, `csharp-modern-host-development 1`, `csharp-modern-host-development 2`, `dynamic-web-research 1`, `dynamic-web-research 2`, `embedded-firmware-wiring 1`, `embedded-firmware-wiring 2`, `game-director-runtime 1`, `game-director-runtime 2`, `game-engine-extension-development 1`, `game-engine-extension-development 2`, `game-project-development 2`, `game-project-discovery 1`, `game-project-playtest 1`, `game-project-playtest 2`, `game-scene-art-curation 1`, `game-scene-art-curation 2`, `general 1`, `general 2`, `general-project 2`, `green-dragon-runtime-story 1`, `green-dragon-runtime-story 2`, `initial-setup-assistant 1`, `initial-setup-assistant 2`, `java-hosted-development 2`, `kernel-creature-tournament 1`, `kernel-creature-tournament 2`, `knowledge-assisted-coding-subagents 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 2`, `minecraft-development 1`, `minecraft-development 2`, `neural-training 1`, `openscad-team 2`, `powershell-build-development 1`, `powershell-build-development 2`, `program-compiler-team 1`, `program-compiler-team 2`, `project-release-orchestration 1`, `project-release-orchestration 2`, `publisher-audio 1`, `publisher-image 1`, `publisher-image 2`, `publisher-panel 1`, `publisher-panel 2`, `publisher-video 1`, `publisher-video 2`, `spreadsheet-team 1`, `spreadsheet-team 2`, `whisper-assistant 1`, `whisper-assistant 2`, `C# remainder`, `C# checked overflow`, `Layout reading order`.

</details>

<details>
<summary>deepseek-r1:14b · 36 of 71 tasks passed at all five settings</summary>

**All five settings (36)**

`adaptive-model-benchmark 1`, `adaptive-model-benchmark 2`, `ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `ascii-hot-seat-showcase 2`, `configuration-steward 1`, `configuration-steward 2`, `dynamic-web-research 1`, `embedded-firmware-wiring 1`, `game-director-runtime 1`, `game-director-runtime 2`, `game-project-development 2`, `game-project-discovery 1`, `game-project-playtest 1`, `game-project-playtest 2`, `game-scene-art-curation 2`, `general 1`, `general 2`, `general-project 1`, `green-dragon-runtime-story 2`, `initial-setup-assistant 1`, `initial-setup-assistant 2`, `kernel-creature-tournament 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `minecraft-development 1`, `minecraft-development 2`, `neural-training 2`, `program-compiler-team 2`, `publisher-image 1`, `publisher-panel 1`, `publisher-panel 2`, `spreadsheet-team 2`, `whisper-assistant 1`, `Layout reading order`.

**No first-try passes (35)**

`csharp-modern-host-development 1`, `csharp-modern-host-development 2`, `dynamic-web-research 2`, `embedded-firmware-wiring 2`, `game-engine-extension-development 1`, `game-engine-extension-development 2`, `game-project-development 1`, `game-project-discovery 2`, `game-scene-art-curation 1`, `general-project 2`, `green-dragon-runtime-story 1`, `java-hosted-development 1`, `java-hosted-development 2`, `kernel-creature-tournament 2`, `knowledge-assisted-coding-subagents 1`, `learning-round 2`, `neural-training 1`, `openscad-team 1`, `openscad-team 2`, `powershell-build-development 1`, `powershell-build-development 2`, `program-compiler-team 1`, `project-release-orchestration 1`, `project-release-orchestration 2`, `publisher-audio 1`, `publisher-audio 2`, `publisher-image 2`, `publisher-video 1`, `publisher-video 2`, `spreadsheet-team 1`, `whisper-assistant 2`, `C# remainder`, `C# checked overflow`, `Independent label`, `Publisher catalog before edits`.

</details>

<details>
<summary>deepseek-r1:8b · 4 of 71 tasks passed at all five settings</summary>

**All five settings (4)**

`adaptive-model-benchmark 1`, `adaptive-model-benchmark 2`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`.

**Some settings (55)**

`ascii-hot-seat-showcase 2` (4/5), `configuration-steward 1` (4/5), `configuration-steward 2` (4/5), `csharp-modern-host-development 1` (4/5), `csharp-modern-host-development 2` (4/5), `dynamic-web-research 1` (4/5), `embedded-firmware-wiring 1` (4/5), `embedded-firmware-wiring 2` (4/5), `game-director-runtime 1` (4/5), `game-director-runtime 2` (4/5), `game-project-development 1` (3/5), `game-project-development 2` (4/5), `game-project-discovery 1` (4/5), `game-project-discovery 2` (4/5), `game-project-playtest 1` (4/5), `game-project-playtest 2` (4/5), `game-scene-art-curation 1` (4/5), `game-scene-art-curation 2` (4/5), `general 1` (4/5), `general 2` (4/5), `general-project 1` (4/5), `general-project 2` (4/5), `green-dragon-runtime-story 2` (4/5), `initial-setup-assistant 1` (4/5), `initial-setup-assistant 2` (4/5), `java-hosted-development 1` (4/5), `java-hosted-development 2` (4/5), `kernel-creature-tournament 1` (4/5), `kernel-creature-tournament 2` (4/5), `knowledge-assisted-coding-subagents 2` (4/5), `learning-round 1` (4/5), `minecraft-development 1` (4/5), `minecraft-development 2` (4/5), `neural-training 2` (4/5), `openscad-team 1` (4/5), `openscad-team 2` (4/5), `powershell-build-development 1` (4/5), `program-compiler-team 1` (4/5), `program-compiler-team 2` (4/5), `project-release-orchestration 1` (4/5), `publisher-audio 1` (4/5), `publisher-audio 2` (4/5), `publisher-image 1` (4/5), `publisher-image 2` (4/5), `publisher-panel 1` (2/5), `publisher-panel 2` (4/5), `publisher-video 1` (4/5), `publisher-video 2` (4/5), `spreadsheet-team 1` (4/5), `spreadsheet-team 2` (4/5), `whisper-assistant 1` (4/5), `C# remainder` (4/5), `C# checked overflow` (4/5), `Independent label` (4/5), `Publisher catalog before edits` (4/5).

**No first-try passes (12)**

`ascii-doom-council-adventure 1`, `dynamic-web-research 2`, `game-engine-extension-development 1`, `game-engine-extension-development 2`, `green-dragon-runtime-story 1`, `knowledge-assisted-coding-subagents 1`, `learning-round 2`, `neural-training 1`, `powershell-build-development 2`, `project-release-orchestration 2`, `whisper-assistant 2`, `Layout reading order`.

</details>

<details>
<summary>gemma3:1b · 5 of 71 tasks passed at all five settings</summary>

**All five settings (5)**

`game-director-runtime 1`, `java-hosted-development 1`, `publisher-panel 2`, `C# remainder`, `Independent label`.

**No first-try passes (66)**

`adaptive-model-benchmark 1`, `adaptive-model-benchmark 2`, `ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `ascii-hot-seat-showcase 2`, `configuration-steward 1`, `configuration-steward 2`, `csharp-modern-host-development 1`, `csharp-modern-host-development 2`, `dynamic-web-research 1`, `dynamic-web-research 2`, `embedded-firmware-wiring 1`, `embedded-firmware-wiring 2`, `game-director-runtime 2`, `game-engine-extension-development 1`, `game-engine-extension-development 2`, `game-project-development 1`, `game-project-development 2`, `game-project-discovery 1`, `game-project-discovery 2`, `game-project-playtest 1`, `game-project-playtest 2`, `game-scene-art-curation 1`, `game-scene-art-curation 2`, `general 1`, `general 2`, `general-project 1`, `general-project 2`, `green-dragon-runtime-story 1`, `green-dragon-runtime-story 2`, `initial-setup-assistant 1`, `initial-setup-assistant 2`, `java-hosted-development 2`, `kernel-creature-tournament 1`, `kernel-creature-tournament 2`, `knowledge-assisted-coding-subagents 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `learning-round 2`, `minecraft-development 1`, `minecraft-development 2`, `neural-training 1`, `neural-training 2`, `openscad-team 1`, `openscad-team 2`, `powershell-build-development 1`, `powershell-build-development 2`, `program-compiler-team 1`, `program-compiler-team 2`, `project-release-orchestration 1`, `project-release-orchestration 2`, `publisher-audio 1`, `publisher-audio 2`, `publisher-image 1`, `publisher-image 2`, `publisher-panel 1`, `publisher-video 1`, `publisher-video 2`, `spreadsheet-team 1`, `spreadsheet-team 2`, `whisper-assistant 1`, `whisper-assistant 2`, `C# checked overflow`, `Layout reading order`, `Publisher catalog before edits`.

</details>

<details>
<summary>qwen2.5-coder:0.5b · 21 of 71 tasks passed at all five settings</summary>

**All five settings (21)**

`ascii-doom-council-adventure 1`, `configuration-steward 2`, `embedded-firmware-wiring 1`, `game-project-playtest 2`, `general-project 1`, `green-dragon-runtime-story 2`, `java-hosted-development 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `minecraft-development 2`, `neural-training 2`, `powershell-build-development 1`, `publisher-audio 2`, `publisher-image 1`, `publisher-panel 1`, `publisher-panel 2`, `spreadsheet-team 1`, `whisper-assistant 1`, `C# remainder`, `Independent label`, `Publisher catalog before edits`.

**No first-try passes (50)**

`adaptive-model-benchmark 1`, `adaptive-model-benchmark 2`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `ascii-hot-seat-showcase 2`, `configuration-steward 1`, `csharp-modern-host-development 1`, `csharp-modern-host-development 2`, `dynamic-web-research 1`, `dynamic-web-research 2`, `embedded-firmware-wiring 2`, `game-director-runtime 1`, `game-director-runtime 2`, `game-engine-extension-development 1`, `game-engine-extension-development 2`, `game-project-development 1`, `game-project-development 2`, `game-project-discovery 1`, `game-project-discovery 2`, `game-project-playtest 1`, `game-scene-art-curation 1`, `game-scene-art-curation 2`, `general 1`, `general 2`, `general-project 2`, `green-dragon-runtime-story 1`, `initial-setup-assistant 1`, `initial-setup-assistant 2`, `java-hosted-development 2`, `kernel-creature-tournament 1`, `kernel-creature-tournament 2`, `knowledge-assisted-coding-subagents 1`, `learning-round 2`, `minecraft-development 1`, `neural-training 1`, `openscad-team 1`, `openscad-team 2`, `powershell-build-development 2`, `program-compiler-team 1`, `program-compiler-team 2`, `project-release-orchestration 1`, `project-release-orchestration 2`, `publisher-audio 1`, `publisher-image 2`, `publisher-video 1`, `publisher-video 2`, `spreadsheet-team 2`, `whisper-assistant 2`, `C# checked overflow`, `Layout reading order`.

</details>

<details>
<summary>qwen2.5-coder:1.5b · 37 of 71 tasks passed at all five settings</summary>

**All five settings (37)**

`adaptive-model-benchmark 1`, `adaptive-model-benchmark 2`, `ascii-hot-seat-showcase 1`, `configuration-steward 2`, `csharp-modern-host-development 2`, `embedded-firmware-wiring 1`, `game-director-runtime 1`, `game-engine-extension-development 2`, `game-project-development 2`, `general 1`, `general 2`, `general-project 1`, `green-dragon-runtime-story 1`, `green-dragon-runtime-story 2`, `initial-setup-assistant 2`, `java-hosted-development 1`, `java-hosted-development 2`, `kernel-creature-tournament 1`, `knowledge-assisted-coding-subagents 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `neural-training 2`, `openscad-team 1`, `openscad-team 2`, `powershell-build-development 1`, `program-compiler-team 2`, `project-release-orchestration 1`, `publisher-audio 2`, `publisher-image 2`, `publisher-panel 2`, `publisher-video 2`, `spreadsheet-team 1`, `spreadsheet-team 2`, `whisper-assistant 1`, `whisper-assistant 2`, `C# checked overflow`, `Publisher catalog before edits`.

**No first-try passes (34)**

`ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 2`, `configuration-steward 1`, `csharp-modern-host-development 1`, `dynamic-web-research 1`, `dynamic-web-research 2`, `embedded-firmware-wiring 2`, `game-director-runtime 2`, `game-engine-extension-development 1`, `game-project-development 1`, `game-project-discovery 1`, `game-project-discovery 2`, `game-project-playtest 1`, `game-project-playtest 2`, `game-scene-art-curation 1`, `game-scene-art-curation 2`, `general-project 2`, `initial-setup-assistant 1`, `kernel-creature-tournament 2`, `learning-round 2`, `minecraft-development 1`, `minecraft-development 2`, `neural-training 1`, `powershell-build-development 2`, `program-compiler-team 1`, `project-release-orchestration 2`, `publisher-audio 1`, `publisher-image 1`, `publisher-panel 1`, `publisher-video 1`, `C# remainder`, `Layout reading order`, `Independent label`.

</details>

<details>
<summary>qwen2.5-coder:14b · 55 of 71 tasks passed at all five settings</summary>

**All five settings (55)**

`adaptive-model-benchmark 1`, `adaptive-model-benchmark 2`, `ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `configuration-steward 1`, `configuration-steward 2`, `csharp-modern-host-development 2`, `dynamic-web-research 1`, `embedded-firmware-wiring 1`, `embedded-firmware-wiring 2`, `game-director-runtime 1`, `game-director-runtime 2`, `game-project-development 1`, `game-project-development 2`, `game-project-playtest 1`, `game-project-playtest 2`, `game-scene-art-curation 1`, `game-scene-art-curation 2`, `general 1`, `general 2`, `general-project 1`, `general-project 2`, `green-dragon-runtime-story 2`, `initial-setup-assistant 1`, `initial-setup-assistant 2`, `java-hosted-development 1`, `java-hosted-development 2`, `kernel-creature-tournament 1`, `kernel-creature-tournament 2`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `neural-training 1`, `neural-training 2`, `openscad-team 1`, `openscad-team 2`, `powershell-build-development 1`, `powershell-build-development 2`, `program-compiler-team 1`, `program-compiler-team 2`, `publisher-audio 1`, `publisher-audio 2`, `publisher-image 1`, `publisher-image 2`, `publisher-panel 1`, `publisher-panel 2`, `publisher-video 1`, `publisher-video 2`, `spreadsheet-team 1`, `spreadsheet-team 2`, `whisper-assistant 1`, `C# remainder`, `C# checked overflow`, `Independent label`, `Publisher catalog before edits`.

**No first-try passes (16)**

`ascii-hot-seat-showcase 2`, `csharp-modern-host-development 1`, `dynamic-web-research 2`, `game-engine-extension-development 1`, `game-engine-extension-development 2`, `game-project-discovery 1`, `game-project-discovery 2`, `green-dragon-runtime-story 1`, `knowledge-assisted-coding-subagents 1`, `learning-round 2`, `minecraft-development 1`, `minecraft-development 2`, `project-release-orchestration 1`, `project-release-orchestration 2`, `whisper-assistant 2`, `Layout reading order`.

</details>

<details>
<summary>qwen2.5:1.5b · 36 of 71 tasks passed at all five settings</summary>

**All five settings (36)**

`adaptive-model-benchmark 2`, `ascii-hot-seat-showcase 1`, `ascii-hot-seat-showcase 2`, `configuration-steward 2`, `dynamic-web-research 2`, `embedded-firmware-wiring 1`, `game-director-runtime 1`, `game-engine-extension-development 2`, `game-project-development 1`, `game-project-development 2`, `game-project-playtest 1`, `game-scene-art-curation 2`, `general 1`, `general 2`, `general-project 1`, `general-project 2`, `green-dragon-runtime-story 1`, `initial-setup-assistant 2`, `java-hosted-development 1`, `java-hosted-development 2`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `learning-round 2`, `neural-training 1`, `neural-training 2`, `openscad-team 2`, `publisher-audio 2`, `publisher-image 2`, `publisher-panel 2`, `publisher-video 2`, `spreadsheet-team 1`, `whisper-assistant 1`, `C# remainder`, `C# checked overflow`, `Independent label`, `Publisher catalog before edits`.

**No first-try passes (35)**

`adaptive-model-benchmark 1`, `ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `configuration-steward 1`, `csharp-modern-host-development 1`, `csharp-modern-host-development 2`, `dynamic-web-research 1`, `embedded-firmware-wiring 2`, `game-director-runtime 2`, `game-engine-extension-development 1`, `game-project-discovery 1`, `game-project-discovery 2`, `game-project-playtest 2`, `game-scene-art-curation 1`, `green-dragon-runtime-story 2`, `initial-setup-assistant 1`, `kernel-creature-tournament 1`, `kernel-creature-tournament 2`, `knowledge-assisted-coding-subagents 1`, `minecraft-development 1`, `minecraft-development 2`, `openscad-team 1`, `powershell-build-development 1`, `powershell-build-development 2`, `program-compiler-team 1`, `program-compiler-team 2`, `project-release-orchestration 1`, `project-release-orchestration 2`, `publisher-audio 1`, `publisher-image 1`, `publisher-panel 1`, `publisher-video 1`, `spreadsheet-team 2`, `whisper-assistant 2`, `Layout reading order`.

</details>

<details>
<summary>qwen3-coder:30b · 62 of 71 tasks passed at all five settings</summary>

**All five settings (62)**

`adaptive-model-benchmark 1`, `adaptive-model-benchmark 2`, `ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `ascii-hot-seat-showcase 2`, `configuration-steward 1`, `configuration-steward 2`, `csharp-modern-host-development 1`, `csharp-modern-host-development 2`, `dynamic-web-research 1`, `embedded-firmware-wiring 1`, `embedded-firmware-wiring 2`, `game-director-runtime 1`, `game-director-runtime 2`, `game-engine-extension-development 1`, `game-engine-extension-development 2`, `game-project-development 1`, `game-project-development 2`, `game-project-discovery 1`, `game-project-discovery 2`, `game-project-playtest 1`, `game-project-playtest 2`, `game-scene-art-curation 1`, `game-scene-art-curation 2`, `general 1`, `general 2`, `general-project 1`, `general-project 2`, `green-dragon-runtime-story 1`, `green-dragon-runtime-story 2`, `initial-setup-assistant 1`, `initial-setup-assistant 2`, `java-hosted-development 1`, `java-hosted-development 2`, `kernel-creature-tournament 1`, `kernel-creature-tournament 2`, `knowledge-assisted-coding-subagents 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `learning-round 2`, `minecraft-development 1`, `neural-training 2`, `openscad-team 1`, `openscad-team 2`, `powershell-build-development 1`, `program-compiler-team 2`, `project-release-orchestration 1`, `publisher-audio 2`, `publisher-image 1`, `publisher-image 2`, `publisher-panel 2`, `publisher-video 1`, `publisher-video 2`, `spreadsheet-team 1`, `spreadsheet-team 2`, `whisper-assistant 1`, `whisper-assistant 2`, `C# remainder`, `C# checked overflow`, `Independent label`, `Publisher catalog before edits`.

**No first-try passes (9)**

`dynamic-web-research 2`, `minecraft-development 2`, `neural-training 1`, `powershell-build-development 2`, `program-compiler-team 1`, `project-release-orchestration 2`, `publisher-audio 1`, `publisher-panel 1`, `Layout reading order`.

</details>

<details>
<summary>qwen3:0.6b · 17 of 71 tasks passed at all five settings</summary>

**All five settings (17)**

`adaptive-model-benchmark 2`, `configuration-steward 1`, `configuration-steward 2`, `embedded-firmware-wiring 1`, `game-director-runtime 1`, `game-project-playtest 1`, `general-project 1`, `initial-setup-assistant 2`, `java-hosted-development 1`, `java-hosted-development 2`, `minecraft-development 2`, `neural-training 2`, `publisher-image 1`, `publisher-video 1`, `spreadsheet-team 2`, `C# checked overflow`, `Publisher catalog before edits`.

**Some settings (2)**

`powershell-build-development 1` (4/5), `publisher-panel 1` (4/5).

**No first-try passes (52)**

`adaptive-model-benchmark 1`, `ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `ascii-hot-seat-showcase 2`, `csharp-modern-host-development 1`, `csharp-modern-host-development 2`, `dynamic-web-research 1`, `dynamic-web-research 2`, `embedded-firmware-wiring 2`, `game-director-runtime 2`, `game-engine-extension-development 1`, `game-engine-extension-development 2`, `game-project-development 1`, `game-project-development 2`, `game-project-discovery 1`, `game-project-discovery 2`, `game-project-playtest 2`, `game-scene-art-curation 1`, `game-scene-art-curation 2`, `general 1`, `general 2`, `general-project 2`, `green-dragon-runtime-story 1`, `green-dragon-runtime-story 2`, `initial-setup-assistant 1`, `kernel-creature-tournament 1`, `kernel-creature-tournament 2`, `knowledge-assisted-coding-subagents 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `learning-round 2`, `minecraft-development 1`, `neural-training 1`, `openscad-team 1`, `openscad-team 2`, `powershell-build-development 2`, `program-compiler-team 1`, `program-compiler-team 2`, `project-release-orchestration 1`, `project-release-orchestration 2`, `publisher-audio 1`, `publisher-audio 2`, `publisher-image 2`, `publisher-panel 2`, `publisher-video 2`, `spreadsheet-team 1`, `whisper-assistant 1`, `whisper-assistant 2`, `C# remainder`, `Layout reading order`, `Independent label`.

</details>

<details>
<summary>qwen3:1.7b · 37 of 71 tasks passed at all five settings</summary>

**All five settings (37)**

`adaptive-model-benchmark 1`, `adaptive-model-benchmark 2`, `ascii-doom-council-adventure 1`, `configuration-steward 1`, `configuration-steward 2`, `embedded-firmware-wiring 1`, `embedded-firmware-wiring 2`, `game-director-runtime 1`, `game-project-development 1`, `game-project-playtest 1`, `general 1`, `general 2`, `green-dragon-runtime-story 2`, `java-hosted-development 1`, `java-hosted-development 2`, `kernel-creature-tournament 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `learning-round 2`, `neural-training 2`, `openscad-team 1`, `openscad-team 2`, `powershell-build-development 1`, `program-compiler-team 1`, `program-compiler-team 2`, `publisher-audio 1`, `publisher-audio 2`, `publisher-image 1`, `publisher-image 2`, `publisher-panel 1`, `publisher-video 1`, `spreadsheet-team 1`, `spreadsheet-team 2`, `whisper-assistant 1`, `C# remainder`, `Independent label`, `Publisher catalog before edits`.

**No first-try passes (34)**

`ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `ascii-hot-seat-showcase 2`, `csharp-modern-host-development 1`, `csharp-modern-host-development 2`, `dynamic-web-research 1`, `dynamic-web-research 2`, `game-director-runtime 2`, `game-engine-extension-development 1`, `game-engine-extension-development 2`, `game-project-development 2`, `game-project-discovery 1`, `game-project-discovery 2`, `game-project-playtest 2`, `game-scene-art-curation 1`, `game-scene-art-curation 2`, `general-project 1`, `general-project 2`, `green-dragon-runtime-story 1`, `initial-setup-assistant 1`, `initial-setup-assistant 2`, `kernel-creature-tournament 2`, `knowledge-assisted-coding-subagents 1`, `minecraft-development 1`, `minecraft-development 2`, `neural-training 1`, `powershell-build-development 2`, `project-release-orchestration 1`, `project-release-orchestration 2`, `publisher-panel 2`, `publisher-video 2`, `whisper-assistant 2`, `C# checked overflow`, `Layout reading order`.

</details>

<details>
<summary>qwen3:30b · 66 of 71 tasks passed at all five settings</summary>

**All five settings (66)**

`adaptive-model-benchmark 1`, `adaptive-model-benchmark 2`, `ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `ascii-hot-seat-showcase 2`, `configuration-steward 1`, `configuration-steward 2`, `csharp-modern-host-development 1`, `csharp-modern-host-development 2`, `dynamic-web-research 1`, `dynamic-web-research 2`, `embedded-firmware-wiring 1`, `embedded-firmware-wiring 2`, `game-director-runtime 1`, `game-director-runtime 2`, `game-engine-extension-development 2`, `game-project-development 1`, `game-project-development 2`, `game-project-discovery 1`, `game-project-discovery 2`, `game-project-playtest 1`, `game-project-playtest 2`, `game-scene-art-curation 1`, `game-scene-art-curation 2`, `general 1`, `general 2`, `general-project 1`, `general-project 2`, `green-dragon-runtime-story 1`, `green-dragon-runtime-story 2`, `initial-setup-assistant 1`, `initial-setup-assistant 2`, `java-hosted-development 1`, `java-hosted-development 2`, `kernel-creature-tournament 1`, `kernel-creature-tournament 2`, `knowledge-assisted-coding-subagents 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `learning-round 2`, `minecraft-development 1`, `minecraft-development 2`, `neural-training 2`, `openscad-team 1`, `openscad-team 2`, `powershell-build-development 1`, `program-compiler-team 1`, `program-compiler-team 2`, `project-release-orchestration 1`, `publisher-audio 1`, `publisher-audio 2`, `publisher-image 1`, `publisher-image 2`, `publisher-panel 1`, `publisher-panel 2`, `publisher-video 1`, `publisher-video 2`, `spreadsheet-team 1`, `spreadsheet-team 2`, `whisper-assistant 1`, `whisper-assistant 2`, `C# remainder`, `C# checked overflow`, `Independent label`, `Publisher catalog before edits`.

**No first-try passes (5)**

`game-engine-extension-development 1`, `neural-training 1`, `powershell-build-development 2`, `project-release-orchestration 2`, `Layout reading order`.

</details>

<details>
<summary>qwen3:32b · 61 of 71 tasks passed at all five settings</summary>

**All five settings (61)**

`adaptive-model-benchmark 1`, `adaptive-model-benchmark 2`, `ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `ascii-hot-seat-showcase 2`, `configuration-steward 1`, `configuration-steward 2`, `csharp-modern-host-development 1`, `csharp-modern-host-development 2`, `dynamic-web-research 1`, `embedded-firmware-wiring 1`, `embedded-firmware-wiring 2`, `game-director-runtime 1`, `game-director-runtime 2`, `game-engine-extension-development 2`, `game-project-development 1`, `game-project-development 2`, `game-project-discovery 1`, `game-project-discovery 2`, `game-project-playtest 1`, `game-project-playtest 2`, `game-scene-art-curation 1`, `game-scene-art-curation 2`, `general 1`, `general 2`, `general-project 1`, `general-project 2`, `initial-setup-assistant 2`, `java-hosted-development 1`, `java-hosted-development 2`, `kernel-creature-tournament 1`, `knowledge-assisted-coding-subagents 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `learning-round 2`, `minecraft-development 1`, `minecraft-development 2`, `neural-training 2`, `openscad-team 1`, `openscad-team 2`, `powershell-build-development 1`, `program-compiler-team 1`, `program-compiler-team 2`, `project-release-orchestration 1`, `publisher-audio 1`, `publisher-audio 2`, `publisher-image 1`, `publisher-image 2`, `publisher-panel 1`, `publisher-panel 2`, `publisher-video 1`, `publisher-video 2`, `spreadsheet-team 1`, `spreadsheet-team 2`, `whisper-assistant 1`, `whisper-assistant 2`, `C# checked overflow`, `Layout reading order`, `Independent label`, `Publisher catalog before edits`.

**Some settings (6)**

`dynamic-web-research 2` (2/5), `game-engine-extension-development 1` (3/5), `green-dragon-runtime-story 1` (4/5), `green-dragon-runtime-story 2` (4/5), `kernel-creature-tournament 2` (4/5), `C# remainder` (4/5).

**No first-try passes (4)**

`initial-setup-assistant 1`, `neural-training 1`, `powershell-build-development 2`, `project-release-orchestration 2`.

</details>

<details>
<summary>qwen3:4b · 59 of 71 tasks passed at all five settings</summary>

**All five settings (59)**

`adaptive-model-benchmark 1`, `adaptive-model-benchmark 2`, `ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `ascii-hot-seat-showcase 2`, `configuration-steward 1`, `configuration-steward 2`, `csharp-modern-host-development 1`, `csharp-modern-host-development 2`, `dynamic-web-research 1`, `embedded-firmware-wiring 1`, `embedded-firmware-wiring 2`, `game-director-runtime 1`, `game-director-runtime 2`, `game-project-development 1`, `game-project-development 2`, `game-project-discovery 1`, `game-project-playtest 1`, `game-project-playtest 2`, `game-scene-art-curation 1`, `game-scene-art-curation 2`, `general 1`, `general 2`, `general-project 1`, `general-project 2`, `green-dragon-runtime-story 2`, `initial-setup-assistant 1`, `initial-setup-assistant 2`, `java-hosted-development 1`, `java-hosted-development 2`, `kernel-creature-tournament 1`, `kernel-creature-tournament 2`, `knowledge-assisted-coding-subagents 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `minecraft-development 1`, `minecraft-development 2`, `neural-training 2`, `openscad-team 1`, `openscad-team 2`, `powershell-build-development 1`, `program-compiler-team 1`, `program-compiler-team 2`, `project-release-orchestration 1`, `publisher-audio 2`, `publisher-image 1`, `publisher-image 2`, `publisher-panel 1`, `publisher-panel 2`, `publisher-video 1`, `publisher-video 2`, `spreadsheet-team 1`, `spreadsheet-team 2`, `whisper-assistant 1`, `whisper-assistant 2`, `C# checked overflow`, `Independent label`, `Publisher catalog before edits`.

**Some settings (3)**

`game-engine-extension-development 2` (4/5), `C# remainder` (4/5), `Layout reading order` (4/5).

**No first-try passes (9)**

`dynamic-web-research 2`, `game-engine-extension-development 1`, `game-project-discovery 2`, `green-dragon-runtime-story 1`, `learning-round 2`, `neural-training 1`, `powershell-build-development 2`, `project-release-orchestration 2`, `publisher-audio 1`.

</details>

<details>
<summary>qwen3:8b · 57 of 71 tasks passed at all five settings</summary>

**All five settings (57)**

`adaptive-model-benchmark 1`, `adaptive-model-benchmark 2`, `ascii-doom-council-adventure 1`, `ascii-doom-council-adventure 2`, `ascii-hot-seat-showcase 1`, `ascii-hot-seat-showcase 2`, `configuration-steward 1`, `configuration-steward 2`, `csharp-modern-host-development 1`, `csharp-modern-host-development 2`, `dynamic-web-research 1`, `embedded-firmware-wiring 1`, `embedded-firmware-wiring 2`, `game-director-runtime 1`, `game-director-runtime 2`, `game-engine-extension-development 2`, `game-project-development 1`, `game-project-development 2`, `game-project-discovery 1`, `game-project-discovery 2`, `game-project-playtest 1`, `game-project-playtest 2`, `game-scene-art-curation 1`, `game-scene-art-curation 2`, `general 1`, `general-project 1`, `general-project 2`, `green-dragon-runtime-story 2`, `initial-setup-assistant 1`, `initial-setup-assistant 2`, `java-hosted-development 1`, `java-hosted-development 2`, `kernel-creature-tournament 1`, `knowledge-assisted-coding-subagents 1`, `knowledge-assisted-coding-subagents 2`, `learning-round 1`, `minecraft-development 1`, `minecraft-development 2`, `neural-training 2`, `openscad-team 1`, `openscad-team 2`, `powershell-build-development 1`, `program-compiler-team 2`, `publisher-audio 1`, `publisher-audio 2`, `publisher-image 1`, `publisher-image 2`, `publisher-panel 1`, `publisher-panel 2`, `publisher-video 1`, `spreadsheet-team 1`, `spreadsheet-team 2`, `whisper-assistant 1`, `C# remainder`, `C# checked overflow`, `Layout reading order`, `Publisher catalog before edits`.

**No first-try passes (14)**

`dynamic-web-research 2`, `game-engine-extension-development 1`, `general 2`, `green-dragon-runtime-story 1`, `kernel-creature-tournament 2`, `learning-round 2`, `neural-training 1`, `powershell-build-development 2`, `program-compiler-team 1`, `project-release-orchestration 1`, `project-release-orchestration 2`, `publisher-video 2`, `whisper-assistant 2`, `Independent label`.

</details>

## Interrupted routes

The shared grid keeps each interrupted model in its original row. Only previously unsent positions were eligible for recovery, with one call each. Neither measurement contributes to the calibration ranking or training. An uncertain delivery stays excluded and is never replayed.

| Model | Measurement | Final | First try | Retry passes | Retry calls | Format failures | Wrong answers | Ungraded | Uncertain | Median / P95 (s) | Observed allocation |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| `qwen3:14b` | Original | 32 | 29 | 0 | 0 | 0 | 3 | 0 | 1 | 5.942 / 16.307 | All VRAM, sampled contexts 2048 |
| `qwen3:14b` | Recovery | 322 | 277 | 0 | 0 | 0 | 45 | 0 | 0 | 5.976 / 14.685 | All VRAM, all five settings sampled |

<details>
<summary>qwen3:14b · 71 tasks across the original and recovery runs</summary>

Each string follows the five settings in order. The digits 0 through 4 use the task key above. A dash means the case belongs to the other measurement. A question mark means delivery is uncertain.

| Task | Original | Recovery |
| --- | --- | --- |
| `adaptive-model-benchmark 1` | `0----` | `-0000` |
| `adaptive-model-benchmark 2` | `0----` | `-0000` |
| `ascii-doom-council-adventure 1` | `0----` | `-0000` |
| `ascii-doom-council-adventure 2` | `0----` | `-0000` |
| `ascii-hot-seat-showcase 1` | `0----` | `-0000` |
| `ascii-hot-seat-showcase 2` | `0----` | `-0000` |
| `configuration-steward 1` | `0----` | `-0000` |
| `configuration-steward 2` | `0----` | `-0000` |
| `csharp-modern-host-development 1` | `0----` | `-0000` |
| `csharp-modern-host-development 2` | `0----` | `-0000` |
| `dynamic-web-research 1` | `0----` | `-0000` |
| `dynamic-web-research 2` | `3----` | `-3333` |
| `embedded-firmware-wiring 1` | `0----` | `-0000` |
| `embedded-firmware-wiring 2` | `0----` | `-0000` |
| `game-director-runtime 1` | `0----` | `-0000` |
| `game-director-runtime 2` | `0----` | `-0000` |
| `game-engine-extension-development 1` | `3----` | `-3333` |
| `game-engine-extension-development 2` | `0----` | `-0000` |
| `game-project-development 1` | `0----` | `-0000` |
| `game-project-development 2` | `0----` | `-0000` |
| `game-project-discovery 1` | `0----` | `-0000` |
| `game-project-discovery 2` | `0----` | `-0000` |
| `game-project-playtest 1` | `0----` | `-0000` |
| `game-project-playtest 2` | `0----` | `-0000` |
| `game-scene-art-curation 1` | `0----` | `-0000` |
| `game-scene-art-curation 2` | `3----` | `-3333` |
| `general 1` | `0----` | `-0000` |
| `general 2` | `0----` | `-0000` |
| `general-project 1` | `0----` | `-0000` |
| `general-project 2` | `0----` | `-0000` |
| `green-dragon-runtime-story 1` | `0----` | `-0000` |
| `green-dragon-runtime-story 2` | `0----` | `-0000` |
| `initial-setup-assistant 1` | `?----` | `-3333` |
| `initial-setup-assistant 2` | `-----` | `33333` |
| `java-hosted-development 1` | `-----` | `00000` |
| `java-hosted-development 2` | `-----` | `00000` |
| `kernel-creature-tournament 1` | `-----` | `00000` |
| `kernel-creature-tournament 2` | `-----` | `00000` |
| `knowledge-assisted-coding-subagents 1` | `-----` | `00000` |
| `knowledge-assisted-coding-subagents 2` | `-----` | `00000` |
| `learning-round 1` | `-----` | `00000` |
| `learning-round 2` | `-----` | `33333` |
| `minecraft-development 1` | `-----` | `00000` |
| `minecraft-development 2` | `-----` | `00000` |
| `neural-training 1` | `-----` | `33333` |
| `neural-training 2` | `-----` | `00000` |
| `openscad-team 1` | `-----` | `00000` |
| `openscad-team 2` | `-----` | `00000` |
| `powershell-build-development 1` | `-----` | `00000` |
| `powershell-build-development 2` | `-----` | `33333` |
| `program-compiler-team 1` | `-----` | `00000` |
| `program-compiler-team 2` | `-----` | `00000` |
| `project-release-orchestration 1` | `-----` | `00000` |
| `project-release-orchestration 2` | `-----` | `33333` |
| `publisher-audio 1` | `-----` | `00000` |
| `publisher-audio 2` | `-----` | `00000` |
| `publisher-image 1` | `-----` | `00000` |
| `publisher-image 2` | `-----` | `00000` |
| `publisher-panel 1` | `-----` | `03333` |
| `publisher-panel 2` | `-----` | `00000` |
| `publisher-video 1` | `-----` | `00000` |
| `publisher-video 2` | `-----` | `00000` |
| `spreadsheet-team 1` | `-----` | `00000` |
| `spreadsheet-team 2` | `-----` | `00000` |
| `whisper-assistant 1` | `-----` | `00000` |
| `whisper-assistant 2` | `-----` | `00000` |
| `C# remainder` | `-----` | `00000` |
| `C# checked overflow` | `-----` | `00000` |
| `Layout reading order` | `-----` | `00000` |
| `Independent label` | `-----` | `00000` |
| `Publisher catalog before edits` | `-----` | `00000` |

</details>

## Method and coverage

- The saved scenario matches the original 71-task file byte for byte. Its SHA-256 is `617640070647c09e8569eab2d1723697662e53533290f17d9aaa9c8f91c4cd19`. The requests use context/output token pairs 2048/128, 9728/352, 17408/576, 25088/800 and 32768/1024, temperature zero, zero reviewers and a 180-second call timeout. The application allows up to three subject sends per position. The grader accepts a JSON object with an optional single code fence, rejects duplicate keys and compares each expected property with exact JSON equality. Receipt latency includes the position's application-level attempts. [NUTS limits](VALIDATION-20261215-NUTS-LIMITS.md)
- The uninterrupted calibration set contains 7,100 unique final position receipts and zero uncertain deliveries. The approved disposable probe on Ollama 0.33.3 confirmed a successful native request and ROCm placement of 25 out of 25 GPU layers. The table shows sampled runner memory placement. GPU utilization between samples is unknown.
- The effective historical thinking settings and model revision digests remain unverified. Local manifest digests were recorded. The direct scenario has no explicit per-profile thinking setting. The requested output tokens can differ from the native budget where Ollama reserves thinking tokens. [Chat routes](VALIDATION-20261215-CHAT-ROUTES.md)
- The RX inventory contains 65 locally verified installed names, of which 59 occur in the historical roster and six are RX-only. A further 61 historical names were unavailable on the RX at inventory time. A shared tag establishes name overlap only. CPU offload, missing revisions and RX-only routes require their own qualifications in hardware comparisons.
- The private ledger and receipts remain on the RX machine. Continue through the normal LocalGPT flow, one eligible model at a time, and reconcile before refreshing this aggregate. Initial [RX policy fits](VALIDATION-20261217-RX-ACORN.md) are recorded separately. Guest training and independent held-out qualification remain open. [ACORN and ZERG checkpoint](ACORN-ZERG-CHECKPOINT.md)
