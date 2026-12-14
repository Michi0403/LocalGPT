# NUTS host recovery and the paired release site

On 14 December 2026 the LocalGPT candidate on `main` was `33f8d9ba` (8.7.6). PublisherStudio remained on `a00479cf`. Both repositories used their main checkout. The installed benchmark kept its existing executable, route order, approvals, profiles and evidence. No second benchmark writer was started.

## Recovery

In new saved direct assessments, the scheduler alternates hosts by model, preserving order within each host. A connection failure or timeout triggers a bounded check before the next unstarted case on that Ollama endpoint. A returning route has to match the original model and revision and support the benchmark. If the wait expires, later models on that host get one probe each until a probe succeeds. Missing and changed revisions stay deferred.

The [reconnect tests](../../tests/NutsCaseAccounting/HostRecoveryQualification.cs) use a controlled provider. They checked model order, the exact number and order of calls and receipts after an interruption, cancellation and the shorter probe on later targets. The full `NutsCaseAccounting` suite passed against the Release assembly. It also checked loopback HTTP failures, a terminated process, exclusive continuation, stale approvals, missing evidence, child mappings and separate operational retries. The live PC was reachable and listed all 61 selected models at the inventory check. No real host was deliberately disconnected.

`tests/Test-NutsEvidenceScoring.ps1 -LocalGptAssembly src/LocalGPT/bin/Release/net10.0/LocalGPT.dll` passed 17 assertion groups in an isolated profile. These include assessment grading, exact delivery receipts, SQLite lookup, job monitoring, serialization and recovery of stored reports. Keep the [independent worksheet comparisons](VALIDATION-20261214-LEDGER-REFERENCES.md) separate from new held-out assessments.

## Older active run

At 09:44 UTC a private copy on the same Mac contained the pinned plan, the scenario and 26,511 task files. Each copied receipt and the plan matched the source bytes by SHA-256. The two snapshot commands agreed on `cbb6dd0beb0088683b4c7828803565da8c85bcd76fec80e5c47d5660149450e0`. The point-in-time copy cannot supersede later work in the live directory.

| Host | Final | In flight | Unstarted |
| --- | ---: | ---: | ---: |
| Mac | 26,510 | 1 | 8,634 |
| PC | 0 | 0 | 21,655 |
| Total | 26,510 | 1 | 30,289 |

The last final was at 09:43:23 UTC. The total includes 14,424 correct answers, 13 HTTP failures and five timeouts. The preceding 24 hours yielded 2,736 final cases. At that rate the remaining 30,290 cases would take 11.07 days. PC throughput was still unmeasured.

The original process schedules the 99 Mac models before the 61 PC models. Reconcile the original directory again when its terminal report arrives. Follow [the continuation procedure](../../docs/guide/chat-and-council.md#continue-postponed-direct-nuts-cases) for missing receipts. Keep uncertain calls separate from missing cases and operational retries. The installed run has no writer lease and cannot be continued safely while active.

## Website and packaging

Website 1.3.1 from `08ebe1b5` serves LocalGPT v8.6.7 and PublisherStudio v533 (5.3.3). The operator settings and private files stay outside Git and the web root. The live checks passed for the shared Impressum, both galleries, both products, seven DocFX pages, the paw cursor and the 160 by 35 results grid. The site uses a reviewed results snapshot. It does not expose live receipts.

The public site tests passed local checksum, fallback, read-only HTTP, archive containment, approval, selection and rollback checks. The live `--check-mirrors` run verified headers, sizes, ETags, fallbacks and byte ranges for all 14 installers. A separate HTTPS check compared the first and last 2 KiB of each installer with locally hashed release files using `If-Range`. All 28 ranges matched. Together the installers occupy 4,765,990,641 bytes. Review and update both catalogs when publishing newer installers.

The [previous Linux package check](https://github.com/Michi0403/LocalGPT/actions/runs/49247635462) rejected a single-page PDF batch below the size threshold. `54a9e1ad` balances the final batches while keeping that threshold. The 2,097-page fixture now ends with groups of nine and eight. All 1,330 partition cases and the repository PowerShell compatibility checks passed.


In the [8.7.6 CI run](https://github.com/Michi0403/LocalGPT/actions/runs/49254542364), Ubuntu and Windows passed. The queued Apple Silicon job was cancelled before it started. The local macOS checks and the hosted macOS job are separate results.
