# Model card comparisons and shared gallery checks

## LocalGPT 8.7.7

On 14 December the local macOS Release build passed with four nullable warnings and DocFX generation disabled. The web and model checks ran with separate test data, leaving the installed NUTS writer untouched.

- The Ollama model-card probe displayed a switch for Qwen3.5 9B, low, medium and high values for GPT-OSS 20B, and no selector for CodeGemma 2B. This read metadata only. The production model-card controls are described in [Chat and AI Council](../../docs/guide/chat-and-council.md#compare-thinking-effort-on-the-model-card).
- [Ollama transport checks](../../tests/OllamaToolDisable/Program.cs) passed all 48 controlled combinations, including streamed and plain responses, tools enabled and disabled, and Boolean and named thinking values. A direct, multi-model NUTS run receives no new effort choices.
- [Benchmark qualification](../../tests/NutsCaseAccounting/BenchmarkFaultQualification.cs) passed a two-point comparison against three distinct levels, a duplicate value, unsupported-value rejection, tier ranking, preset approval, archive, revision, route and malformed-data checks. The full accounting suite also passed interruption, reconnect, longer outage and cancellation tests.
- The initial EF Core fixture found that matching display names against tier names lost a tier once the effort label was present. A separate original hardware profile name now accompanies each effort-specific display name. After the fix, an isolated SQLite check wrote and reloaded a recommendation and five tier presets through HardwarePerformancePresetService. Low and Normal reused the measured medium setting. High, Expert and Max selected the higher scoring high setting. These were controlled measurements. No real model speed or quality gain is inferred.
- The translation fixture passed placeholder restoration, fallback and duplicate rejection. PublisherStudio 5.3.4 at `7cb716dd` passed controlled PNG integrity checks, native save and fresh-process replay. This exercise used a test provider and a test PNG. Live generation and human approvals across a linked pair remain separate checks.

## Public site 1.4.0

A disposable Edge profile captured the model controls, chat settings, terminal and media workflows. The gallery covers twenty LocalGPT and sixteen PublisherStudio examples, with four shared workflows. The three recordings show Photo Blog exported and opened in a browser, a 4.5-second capture of that exported tab and a completed five-second MP4 to WebM conversion. The controlled stream used loopback with two editor tabs. Its two-second HLS fragment decoded to 120 frames with stereo audio. No external broadcast was started.

[Public site checks](../../tests/PublicSite/PairedReleaseCheck.cs) passed on the staged package, including all screenshot and MP4 bytes, seven DocFX checks, the 160 by 35 results grid and both release catalogs. Edge checks covered 1550, 960 and 390 CSS pixels, enlargement and playback of all three silent videos. The separate deployment suite passed approval, tampering, private file, checksum, range, rollback and read-only HTTP checks.

The paired site is a separate deployment. Passing the local package tests does not establish that the public host has switched versions. The current installer catalogs remain LocalGPT 8.6.7 and PublisherStudio 5.3.3.
