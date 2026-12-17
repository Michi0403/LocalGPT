# Council calendar verification on Apple Silicon · 17 December 2026

## Build and regression checks

The full macOS development build ran in a detached checkout at `70890d43` with SDK 10.0.405. The command was `pwsh -NoProfile -File ./Build-LocalDevelopment.ps1 -Platform arm64`. It completed protocol, application, installer and documentation. DocFX passed the HTML and link preflight on 2,189 pages. All 12 Mermaid layout checks passed. The PDF had 5,676 pages. Only the generated Pages archive changed. The four LF source files in the Windows handoff retained their original hashes. The WinUI executable needs Windows.

A .NET 10.0.16 folder and archive fixture passed the runtime guard. A mixed fixture and all seven older 8.9.1 portable app archives failed the guard as expected. The restore graph selected 10.0.16 for both runtime packs on all seven targets. A separate self-contained macOS arm64 test publish at `bfa1375a` passed the directory and ZIP checks. The validation, ASP.NET Core and core library assemblies reported 10.0.16. This unsigned preflight excluded the provisioned browser compiler and Hyperlight guests. Run this check on the actual 9.0.0 assets before publishing. See [the servicing advisory](https://github.com/advisories/GHSA-rqwp-67g9-2w53).

The later calendar changes passed a Release build and the in-process scheduler checks. For a test build, set `LocalGptBenchmarkChecks=true` as an MSBuild property and run `dotnet LocalGPT.dll --verify-benchmark --scheduler` from its output directory. The fixture uses disposable SQLite files and never needs an installed user's database.

- Read-only storage and an uncommitted claim prevented dispatch. Losing a receipt after dispatch left exactly one execution and no replay.
- A missed appointment stayed visible until marked read. History and the next regular occurrence remained available. A changed interval preserved the series and applied to the next slot.
- A declined approval stopped the dependent activity. An outdated selection or version could not import. Simulated receipt loss preserved the note and selection digest on the interrupted import.
- A paused Council displayed a pending approval. An independent report completed exactly once. A declined decision made the Council result red and kept its dependent report on hold.
- A new calendar reader showed old declines, failed operations and missing required answers in red. A separate occurrence sharing the conversation remained successful. Reading history preserved the saved phases and receipt and made no runner calls. This check used synthetic decisions in a disposable SQLite database.
- The tests cover model refusals, quoted text, required answers, month end, daylight saving transitions and local artifact links.
- Synthetic peer receipts covered missing or unrelated files, declined delivery, matched Story and PDF results, a queued browser request, a mismatched tab and a returned view. Live delivery needs an enabled, paired PublisherStudio editor and the applicable approvals.

The separate 1-Wire suite passed all four signed interaction modes and rejected altered confirmations. Offline LearnBase tests passed full Unicode replay, exclusions, approved regex extension, a same-document holdout and 251 passages across three review batches.

## Browser checks in a separate profile

1. An hourly benchmark report wrote 160 profile rows. Its folder follow-up wrote Excel, HTML and an SVG chart. File digests and spreadsheet contents were checked. Restarting after a different appointment marked it missed without producing output.
2. A filtered preview of `dotnet/docs` on `main` selected the .NET 10 overview. One explicit import of that selection created four passages. An independent read-only EF check matched each passage to the source file, label and pending editorial state. A comma-separated topic remained one label. Enter semicolons between separate topics.
3. A solo run and an explicit continuation shared the saved conversation. The refusal and missed-start alerts were visible. The scheduler form fit viewports of 390 and 1,440 CSS pixels. The disconnected PublisherStudio editor showed connection guidance.
4. For the hourly news example, a small-model draft loop was cancelled in the calendar. A separate Modern C# Host Development session with Qwen2.5-Coder 7B, 32,768 context tokens and 4,096 output tokens reached a source review. Eight proposed files included duplicate definitions of both the entity and its EF context in four C# files. This is a draft-quality failure. No build, launch or frontend acceptance was claimed. The wait exposed the need for the independent export check above.

[Calendar workflow and instructions](../../docs/architecture/council-runtime.md)
