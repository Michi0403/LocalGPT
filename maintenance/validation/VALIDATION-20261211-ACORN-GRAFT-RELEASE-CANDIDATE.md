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

The fixed route already passed all eight development cases. The experiment needs new families that exercise ordinary verified deliverables and expose opportunities for different interventions under the same budget. The direct role screen supplied no learned decision, workbook or code delivery, and the two route scores cannot be used to estimate learned uplift. CR10 remains open. Freeze an ordinary configured arm, a strong fixed deliberate arm and a learned arm before sending those families through the application. Retain the completed or failed artifact, evaluator identity, model revision, resource counters and approved intervention choice for each planned trial.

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

## Version gate

LocalGPT 8.4.0 is the requested version after qualification. PublisherStudio 5.3.0 is the proposed paired version. Release versions and Git tags require the learned improvement test and end-to-end media acceptance, followed by verification of the exact paired sources and standard release builds. The qualification branches can carry tests and results while that gate is open.
