# ACORN and GRAFT qualification for LocalGPT 8.4.0

## Live ACORN development screen

The normal LocalGPT Chat → AI Council → Benchmark Council UI ran the eight [frozen development exercises](fixtures/acorn-route-development-screen.json) from `19043f30` on the Apple M1 Max. Profile settings were one evenly spaced profile, 4,096 context tokens, 512 output tokens, no reviewer and no early stop. Run `70f436a1-c5c7-44e3-b56e-4c33e1bd3b0c` recorded all 16 planned provider attempts. The UI reported canonical scenario digest `8418FF1F7F2AD24A45E8589957AAB620CFC6179A914AA986E1C1988D58E7FC43`.

| Exercise | Qwen2.5-Coder 3B | Inkling 2 Mini |
| --- | --- | --- |
| Stable distinct selection | Failed | Passed |
| Checked unsigned conversion | Passed | Passed |
| Nonadjacent worksheet sum | Failed | Passed |
| Change in error rate | Failed | Passed |
| Contemporaneous observation | Failed, correct ID under a different key | Passed |
| Candidate across mandatory gates | Failed | Passed |
| Exclusive right boundary | Failed | Passed |
| Unknown audio attribution | Passed | Passed |
| **Total** | **2/8** | **8/8** |

The independent key stayed outside the prompts. The result supports selecting Inkling for the strong fixed route on this development set. Its eight measured case durations total 111.82 seconds including cold load. Qwen's two successful cases took 0.52 seconds in total. The latter figure excludes unsuccessful attempts and cannot be compared as full-route cost.

The fixed route already passed all eight development cases. The experiment needs new families that exercise ordinary verified deliverables and expose opportunities for different interventions under the same budget. The direct role screen supplied no learned decision, workbook or code delivery, and the two route scores cannot be used to estimate learned uplift. CR10 remains open. The existing NUTS freeze/assess entry points bind a two-arm, single-member route comparison. The shared execution contract still needs a versioned fixed ZERG arm and a learned arm with recorded access to the same actions, routes and resource budget. The trial must retain the completed or failed artifact, evaluator identity, model revision, resource counters and approved intervention choice for each planned slot.

## Combined GRAFT candidate

The LocalGPT qualification branch combines Whisper transcript delivery, separate InstructPix2Pix edit training and distinct CogVideoX text-to-video and image-to-video adapters. The licensed combined macOS arm64 Release build at `58aa8850` passed with four existing nullable warnings and zero errors. It verified and staged Hyperlight v0.19.1 and the offline browser C/C++ inputs. The PublisherStudio build at `c52ba594` passed with zero warnings and zero errors. Builds were in disposable external SSD directories and left the installed apps running.

| Family | Verified result | Open qualification |
| --- | --- | --- |
| Image generation | Pinned tiny Stable Diffusion produced changed output through exact adapter serving and returned to the original output after rollback. | Representative semantic quality and authenticated native placement/replay. |
| Image editing | Two real CPU updates in seeded InstructPix2Pix, exact adapted PNG through independent serving, cold restart and revocation. Peer-bound sender and Publisher native reopen independently preserved the same 11,150-byte PNG through fixture transport. | Pretrained edit fidelity, authenticated cross-app UI and restart/replay with the same signed effect. |
| Speech recognition | Pinned Whisper Tiny completed 24 updates, independent reload, approved opt-in transcription through Python.NET, restart, publication from the exact transcription job and persistent revocation. Publisher native Story approval, DOCX and replay passed through fixture transport. Both arms made 5 errors over 26 held-out words. | Lower held-out WER on representative recordings, real timestamps for captions and authenticated UI delivery. |
| Text-to-video | Real CogVideoX classes on a seeded CPU pipeline produced a decodable changed MP4 and restored exact baseline bytes after rollback. | Representative semantic and temporal improvement, accelerator use and authenticated native placement. |
| Image-to-video | Independently exercised image conditioning and exact adapted MP4. Cross-mode use was refused and rollback restored exact baseline bytes. | Representative edit and motion quality, accelerator use and authenticated native placement. |
| Speech synthesis, sound generation and media understanding | Remain distinct training objectives in the compatibility matrix. | Implement and qualify representative architecture-specific adapters. |

## Ordinary macOS setup and exact managed dependencies

The disposable LocalGPT UI discovered eight Python runtimes, linked the installed native CPython 3.12.10 and created its managed environment. The Apple Metal, Transformers speech, CogVideoX LoRA and optional Hugging Face profiles completed through the normal installer. After the first embedded probe, the installer correctly surfaced the restart requirement for later packages. The ordinary DX workbench and Human Collaboration Inbox installed the approved `openai/whisper-tiny` revision `169d4a4341b33bc18d8881c4b69c2e104e1cc0af`. The durable operation `62af32aa-79ef-44e5-8377-bdf2e0ce4103` recorded `Completed` and `Succeeded=true`. Installation `55738e9cf4bbd6d7f005` advertised Transformers speech recognition with remote code disabled. Its safetensors matched `7ebd0e69e78190ffe1438491fa05cc1f5c1aa3a4c4db3bc1723adbb551ea2395`.

The managed speech inference profile did not include PEFT. A dedicated Whisper LoRA profile now supplies the training packages while holding the selected torch build. The change compiled under the licensed Release build at `67ffaa85` with four existing nullable warnings and zero errors. The isolated browser run used its existing media profiles before this change. The in-app browser file picker stalled during automation. The owner attached the same six files through Chat, and the shipped composer saved them in the managed workspace.

The combined Python source was exercised independently against the actual UI-installed PyTorch 2.15.0, Transformers 5.27.0, Diffusers 0.43.0 and PEFT 0.22.0. All 12 ASR bridge checks passed. The pinned app-downloaded Whisper checkpoint trained for 24 steps, independently reloaded adapter `622756d0dab86f4883503fa9db0f0fb61915d770107b189d42cac4dc0371b45d`, and reproduced 5/26 WER for each arm. Held-out mean loss fell from 0.9005273 to 0.8567248. The image-edit fixture trained and reloaded a changed raster. The CogVideoX fixture exposed a Transformers 5 incompatibility in its direct test-only tokenizer constructor. Switching the fixture to load a local SentencePiece checkpoint with `from_pretrained` restored training and independent reload for both modes. Each completed four updates and produced distinct decoded nine-frame results. The loaded weights and objective were real. The seeded image and video cases do not establish semantic improvement on useful pretrained models.

## Live Whisper training, serving and rollback from Chat

Chat created workspace `chat-upload-20261211-024551-sample-5-wav-edf72c3f`. All six saved originals matched the frozen test SHA-256 list. The workbench submitted three training clips from Samantha and three held-out clips from Daniel. The authorized CPU attempt `5270d417-3f50-4d82-80ce-1716b9a03556` independently reloaded the same adapter SHA-256 as the standalone worker. Both models made five errors over 26 held-out words. The application correctly recorded **QualityUnqualified** and the separate deployment only authorized a test with one exact held-out recording.

| UI operation | Durable operation ID | Actual result |
| --- | --- | --- |
| Approved training | `5d796b8e-d0fa-4fbc-bd2a-4817e0a70706` | Completed with the independent reload receipt. |
| Approved exact held-out test activation | `ee953623-3e54-4ec1-ac84-3244aa27b4d5` | Completed for sample 3 and the exact installed Whisper revision. |
| Base and adapted inference | `a8feb72a-203d-48ec-ba70-a90557440fd2`, `a86995dc-579f-4919-a094-fb10df6b73e2` | Both completed via ordinary workspace transcription. |
| Different recording with test adapter | `690caa91-c94b-43b2-a183-eb4fc796f637` | Refused by the bound recording check. |
| Adapted inference after restart | `38f3acb3-3f4d-4dd3-bfce-9bb5cdae89d0` | Completed from the same SSD profile after restarting the disposable app. |
| Approved unpaired publication control | `ba773f59-70cf-4731-8c15-e2359f273ce8` | Workbench approval executed the delivery handler, which returned `CapabilityUnavailable` with no send. The persisted record retained the workbench origin. |
| Approved rollback | `3f7d50b5-0d72-4c6a-924c-dbc72cd0c18a` | Completed. |
| Revoked inference and ordinary base | `0ea76db8-db83-4493-9610-c4a2f1151187`, `65f06ce8-163f-4c69-9160-3aa6d297dcb6` | Revoked deployment was refused. Ordinary base inference completed. |
| Same controls after a second restart | `3f8a4a6a-7399-4239-b7df-5564f8004226`, `b608533b-ca98-4c90-8c5a-76de531cb05c` | Revocation persisted and the workbench reported the unavailable serving test. Base inference completed. |

The workbench initially omitted transcript delivery because its selector used AI discovery. After upgrading and restarting the test profile, the action appeared in the interactive workbench. Its approved negative control executed from a deferred record with the correct operator origin. The licensed Release build passed with four existing nullable warnings and zero errors. The three-process Whisper fixture passed on the actual app-installed Python environment, including direct-dispatch refusal, absence from AI discovery, independent reload, approved transcript production through fixture transport, duplicate suppression and persistent revocation. The disposable PublisherStudio profile reported no trusted peer. Signed positive delivery still needs reciprocal pairing in the test profiles, exact receiver approval, native Story reopen and replay.

## 1-Wire layout and installed-pair verification

The pairing handoff opened the disposable LocalGPT profile on web port 49612 and 1-Wire port 51292. The owner's installed LocalGPT uses web port 49574 and 1-Wire port 51140. The test profile showed an uninitialized identity. The previous request to pair that profile was stopped.

The test host had moved a build output whose static-web-assets manifest still pointed to the old intermediate directory for `LocalGPT.styles.css`. Deleting that directory left the test stylesheet response empty. The private Apple silicon publish from `b152ea97` carries a physical stylesheet in `wwwroot`. The repaired test endpoint returned 367,641 bytes as `text/css`. At 1,280 pixels, the 1-Wire page computed as a grid, the security card had its defined padding, the actions wrapped in a flex container, and the pairing section showed no horizontal overflow. Existing operation receipts remain evidence for the test transactions. Layout verification uses the published payload.

Installed PublisherStudio 5.2.9 reconnected to its remembered installed LocalGPT 8.3.9 peer on 51140. The existing connection negotiated 261 capabilities and passed PublisherStudio's normal 1-Wire 2.1 Ping/Pong check. Installed LocalGPT's workbench exposed ordinary workspace transcription and lacked the candidate's Whisper LoRA delivery action. A positive signed Whisper delivery still requires a deployed candidate build.

## Version gate

LocalGPT 8.4.0 is the requested version after qualification. PublisherStudio 5.3.0 is the proposed paired version. Release versions and Git tags require the learned improvement test and end-to-end media acceptance, followed by verification of the exact paired sources and standard release builds. The qualification branches can carry tests and results while that gate is open.

## Follow-up on installed LocalGPT 8.4.0 and PublisherStudio 5.3.0

After reciprocal MFA renewal by the owner, PublisherStudio reconnected to the existing LocalGPT identity from the normal UI using discovery. The installed pair passed 1-Wire 2.1 Ping/Pong with 261 negotiated LocalGPT capabilities. The workbench exposed the approved Whisper transcript delivery function and refused an incomplete preview before approval. Chat saved all six synthetic WAVs with their expected SHA-256 digests.

The installed Python runtime probe failed because macOS library validation rejected the configured Python.org 3.14 library's different signing team. Both the installed app and its nested arm64 apphost passed strict signature verification. The configured 3.14 managed environment also lacked PyTorch, and the installed specialized model inventory listed Qwen but no Whisper checkpoint.

A disposable SSD test paired the unchanged hardened and signed apphost with the updated managed assembly and an existing QA 3.12 environment. The ordinary Install page detected the library validation error and completed two runtime probes through the fixed bridge in the managed Python process. The UI reported Metal and each completed job recorded the managed process as its execution lane. A Release build passed with four existing nullable warnings and zero errors. The test did not require a change to the installed apps or their signatures.

Saved-peer renewal and longer durations passed isolated release-build regression checks on both applications. LocalGPT preserved the pinned keys across seven-day renewal and rejected invalid MFA, a changed fingerprint and renewal after revocation. PublisherStudio renewed an expired saved binding for 30 days, reloaded both expiries and the original keys, and rejected the same negative cases.

Signed trained-transcript insertion and native reopen on the installed pair remain open. The next installed test needs a working managed PyTorch environment and the pinned Whisper checkpoint.
