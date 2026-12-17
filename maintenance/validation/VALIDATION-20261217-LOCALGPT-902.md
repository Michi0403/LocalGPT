# LocalGPT 9.0.2 integration checks

The Mac integration used a disposable application profile and an isolated Edge session. PublisherStudio remained on 5.3.5. The results describe these fixtures, not a performance ranking.

## Local generation and publishing

- Qwen 3.5 9B and Qwen 2.5 7B proposed a three-section gallery. The parser initially rejected a palette array. Reopened the original proposal after adding bounded palette support and checked the six prompts, captions and seeds against the saved proposal.
- The first single-use request stopped before the first image because embedded Python had no configured shared library. After configuring the runtime, the embedded probe could not see PyTorch in the managed environment. Probed the separate managed interpreter successfully and obtained a separately authorized retry. The preflight now runs before submitting media requests and gallery batches to the inbox.
- SDXL base generated six 1216 × 704 images at 32 steps with guidance 6.5, without adapters. The test ran from 21:40 to 21:56 UTC. Chat displayed partial progress and the final editable publication. PublisherStudio opened three pages with two images per native gallery. The regular single-file HTML export displayed all three collections with external requests blocked. Verified menu clicks and a change of image in each collection. Keyboard-only menu coverage remains open.
- In the merged build, enabled the isolated worker in Install, saved, reloaded and successfully probed again. Verified the benchmark editor for an installed model and the Training studio evidence grid on a local Qwen route. Other operating systems still need live device checks for this option.

## Regression scope

- The opt-in benchmark build completed with zero warnings and errors. The in-app scheduler and neural fixtures passed, including unavailable runtime, exact approval, invalid palette, duplicate field, receipt recovery, missed appointment and split isolation checks.
- Six video encoder tests and sixteen speech tests passed on the combined source with the Mac Python environment and FFmpeg. These tests cover conditioning and encoding independently of GPU performance.
- The offline 1-Wire suite passed MCP scope, approval, GGUF, companion cue and persistence checks. The Edge smoke test verified download integrity, device guidance, independent selection, persistence, import, inference, follow-up, reset and deletion. An independent Chat test verified a read-only inventory call and rejection of duplicate JSON keys. A small browser model gave a poor answer to a basic arithmetic question. Successful transport does not establish reasoning accuracy.
- The public-site test suite passed for the device guidance changes. Release signing, notarization, GitHub upload and live deployment need their own receipts.

Windows contributions adapted for this build include d239409a, 9f461a27, 3484e53f and 6101bdcb. The existing operating system checks and approval gates remain in force.

## Release layout and browser regression checks

- The first packaging pass removed intermediate assets used by a running Debug preview. Its scoped stylesheet returned HTTP 200 with an empty body. Restored the preview and stopped that packaging pass. The cleanup fixture now checks configuration isolation. The runtime test rejects missing or empty scoped styles in staged and archived applications.
- Opened the calendar with saved activities at widths of 1440, 1280, 910 and 390 CSS pixels. Checked the side controls and opened and closed New activity without saving. Chat suggestion text measured at least 8.89 to 1 against its background in Office White, Cyborg, Journal and Fluent Dark. Turning the sky off removed the text glow.
- Reproduced a hidden chat input when switching models after a spoken reply. Rebuilt with the context refresh fix. In isolated Edge sessions, SmolLM2 135M Q2_K and Q4_K_M each answered a question. Switching cleared previous turns and kept the input visible. The two-file browser smoke test also passed narrow selection, reload, invalid download, export, generation and deletion checks.
