# macOS startup and Squirrel follow-up · 10 December 2026

## Installed applications and packaging

The original LocalGPT 8.3.9 installation contained the published Intel payload. The launcher reported x86_64 under Rosetta on Apple silicon and rejected the payload. The signed Apple silicon PKG matched the GitHub release digest and passed Gatekeeper assessment. After the owner installed it, the arm64 process reported ready and returned HTTP 200 on health, home and Setup. Installed PublisherStudio 5.2.9 continued to serve health and home.

LocalGPT commit `4d3ed158` adds a hardware check before the PKG stops or replaces an installation and identifies the target architecture in Installer. Both architecture fixtures were built and read by macOS Installer. The packaged Intel preinstall refused the Apple silicon test host in both native and Rosetta shells. The launcher regression passed browser handoff, relaunch, foreground lifetime and orderly quit controls.

In the installed LocalGPT workbench, a C++17 program using `<iostream>` and `<string>` compiled and executed with output 42 and exit 0. Hyperlight Python returned exit 0 for both the matching and incorrect stdout controls, with separate Passed and Failed stdout checks. A guest that exited 7 was Failed with an Unmeasured stdout check. These were manual synthetic runs through the arm64 application.

## Branch review

All origin branch heads were fetched. LocalGPT's integrated baseline is `261f651e`. The current source already contains the terminal-repair branch's committed-source binding and Ollama output-floor changes. The older qualification and terminal branches retain archived evaluation manifests and evidence, and their source snapshots predate the current repairable Hyperlight installer and runtime. PublisherStudio's paired-integration and qualification branches are ancestors of `981bb6dd`. The release compile from that PublisherStudio checkout passed with zero warnings and errors.

## NUTS acceptance

All nine Release suites passed on the QA candidate. The CouncilLearning parallel build lost an MSBuild worker and passed when rerun with a single build worker. The OneWireInteraction fixture passed when its child used a disposable macOS profile. That fixture emitted a database-logger service-provider disposal warning after the assertions. The portable PublisherStudio scenario and scoring, managed Python admission, and historical frozen-manifest checks passed.

The source regression coverage below uses fixture inputs. The previous qualification ledger remains the record of live training, cross-host and transfer claims. [December 6 qualification ledger](VALIDATION-20261206-NUTS-QUALIFICATION.md)

| Requirement | Evidence from this follow-up | Remaining acceptance |
| --- | --- | --- |
| CR01–CR02 | Candidate journal, consent, attribution, triage, reminders and recovery fixtures passed. | CR01 still needs a joined ordinary Council candidate with compiler, approved DX, and authenticated receiver evidence. |
| CR03–CR04 | The native Council fixture covered 96 same-name model routes, frozen revisions, context attachments, recovery and signed memory preferences. | Repeat across installed providers and complete an ordinary Council goal review. |
| CR05–CR06 | Workspace build/reopen, deterministic scoring, recorded provider faults, interrupted-case recovery and installed guest verdicts passed. | Correlate actual Council-generated code and receiver effects with the same candidate and report. |
| CR07 | SQLite ranker controls passed guest-verdict admission, activation, restart, invalidation and rollback. | A qualifying live intervention with a comparable baseline is still required. |
| CR08 | The portable scenario verified archive bytes, rejected six invalid fixtures and round-tripped an envelope using the installed PublisherStudio assembly. The isolated 1-Wire suite verified signed interaction modes. | A later ordinary Council run still has to produce and read back a real authenticated PublisherStudio edit. |
| CR09 | Managed Python passed seven dataset, one recipe and three tokenizer admission controls. The exact archived pair was absent from Mac Ollama. On the configured RTX Windows Ollama 0.40.21 host both exact digests matched, produced HTTP 500 with `runner_key_not_found`, and returned zero answer characters. | The archived pair remains unusable for scoring. Qualify an independently servable new pair. |
| CR10 | The frozen manifest verified 51 distinct tasks and 306 planned slots. Twenty-five comparison controls and the installed typed guest checks passed. | Independent live gain and governed activation, restart and subsequent ordinary transfer remain open. The local archive-lineage replay requires the original checkpoint and converted artifact. |

The Squirrel release gate remains open. Published baselines are LocalGPT 8.3.9 and PublisherStudio 5.2.9. [Previous native package run](https://github.com/Michi0403/LocalGPT/actions/runs/48095611523) · [Current package workflow](https://github.com/Michi0403/LocalGPT/actions/runs/48544751591)
