# GRAFT multilingual Whisper LoRA on Apple silicon

`localgpt.training.whisper-lora.run` opens a managed CPU training attempt after approval of the installation ID, exact Hub revision, workspace, transcription language and WAV/transcript pairs. The catalog exposes the maintained checkpoint installed for Transformers ASR. The job verifies the pinned safetensors, rejects changes to approved audio bytes and keeps audio, transcript and family identities separate across training and evaluation. The private configuration and staged audio are removed from the attempt when it finishes. Its durable evidence records file and content digests, the trained adapter, model and worker revisions, and aggregate held-out results.

The worker loads `WhisperForConditionalGeneration` from the local checkpoint with safe weights and offline loading. LoRA updates the query and value projections using teacher-forced transcript loss. Independent verification starts a fresh process, evaluates the pinned base, reloads the PEFT adapter and evaluates the same held-out audio with greedy transcription. It reports aggregate word error rate and mean loss, leaving the quality assessment unqualified. The generated artifact is a PEFT adapter. The app does not register it as a new speech model or activate it on an installed model route. [Whisper Tiny pinned revision](https://huggingface.co/openai/whisper-tiny/tree/169d4a4341b33bc18d8881c4b69c2e104e1cc0af) · [Whisper training and evaluation reference](https://huggingface.co/blog/fine-tune-whisper)

## CPU training and reload

On the Apple M1 Max, CPython 3.12.10 used PyTorch 2.8.0, Transformers 4.56.2, PEFT 0.17.1 and safetensors 0.8.0. The official `openai/whisper-tiny` safetensors matched SHA-256 `7ebd0e69e78190ffe1438491fa05cc1f5c1aa3a4c4db3bc1723adbb551ea2395`. The test ran two steps with rank four, seed 1234 and learning rate 0.0001. Two synthetic 16 kHz mono clips used the Samantha voice. Two distinct clips from Daniel formed the held-out family. No installed application profile or model was changed.

| Observation | Result |
| --- | --- |
| Training | Two optimizer steps updated 73,728 parameters. Final training loss was 0.8806435. |
| Adapter | A fresh verification process reloaded adapter SHA-256 `fd3cdc3af2a1530c73c8652cd9431b1360af1af37a12fd9cf5ced39382b7b74a`. |
| Held-out word error rate | Base and reloaded adapter each made four errors across 15 reference words, for 26.67%. |
| Held-out mean loss | 0.9700152 at baseline and 0.9685909 after reload. |

This English synthetic fixture verifies optimizer updates, adapter persistence, fresh-process reload and held-out measurement for the multilingual architecture. It leaves meaningful accuracy improvement, additional languages and audio domains, installed UI activation, Mac GPU training, and PublisherStudio caption delivery open.

## Managed job and image regression

The isolated compiled DX handler and scheduler repeated the experiment as attempt `755a5161-9766-4f35-ab12-18e8fe324add` and reproduced the adapter hash and both held-out scores. The handler refused missing approval, a moving checkpoint revision, cross-split families, cross-split transcripts, a stale WAV hash and a workspace traversal. The reopened scheduler found the completed job by ID. The private WAV copies and the transcript configuration were cleared.

The Release application compiled with zero errors and four existing nullable warnings. Documentation and unrelated Hyperlight and browser toolchain provisioning were deferred for this compile. The model-training and PowerShell architecture guards and all nine ASR regressions passed. The existing pinned image fixture exited successfully in training mode as attempt `c78415d7-5db2-4f98-84cf-98e0dde78544`. It exercised the shared lifecycle, trained 23,040 parameters in four steps and independently reloaded the image adapter. The base and reloaded adapter produced different held-out pixels. The optional embedded image serving check stopped at its profile-isolation gate before writing to the installed application.

## Explicit held-out serving and revocation

`localgpt.training.whisper-lora.deploy-test` requires separate human approval. Its request binds the completed attempt, base installation and exact Hub revision, adapter SHA-256, and the SHA-256 of one held-out WAV in the training receipt. The approved record also binds the adapter configuration, every checkpoint file and the recorded transcription language. An ordinary call to `localai.audio.transcribe.workspace` uses the base unless `graftWhisperLoraTestDeploymentId` selects that approved test. The test only allows CPU transcription of the approved WAV and recorded language. The worker merges the LoRA into its own loaded model and caches it separately from the base. Revocation checks cover pending and in-flight work, and changing the approval invalidates the prior cache identity.

The compiled Release fixture used the production DX handlers, scheduler, embedded Python.NET runtime and isolated SSD application-path service. It ran as three separate processes with the same isolated profile. No installed app or installed profile was restarted or modified.

| Check | Result |
| --- | --- |
| Real training and exact approval | Attempt `020e8a03-673b-4545-8f71-f7635610c5ef` reproduced the adapter SHA-256 and 4/15 held-out errors in both arms. Unapproved activation, the wrong adapter digest and a training-split recording were refused. |
| Warm and cold test serving | The explicit transcription returned the expected adapter and approval identities repeatedly and after a process restart. A different held-out recording and a different language were refused. |
| Default isolation | The ordinary route reported no test adapter identity. Its transcript hash was unchanged before activation, while active, after restart, and after revocation. |
| Tampering and rollback | Changes to the adapter configuration and base checkpoint metadata were refused even with a warm cache. Unapproved revocation was refused. Approved revocation blocked further use of the warm cache, and the revocation persisted across a second restart. |

Release compilation passed with four existing nullable warnings. The two PowerShell source gates and all 12 ASR regressions passed. The isolated embedded interpreter emitted a CPython semaphore cleanup warning at process exit. The held-out test establishes opt-in serving and rollback. It leaves service-wide activation, improved transcription quality, and installed UI acceptance open.


## Verified Story delivery and second held-out comparison

The DX Functions workbench action \`localgpt.training.whisper-lora.publish-transcript\` requests its own approval for the recorded model installation, test deployment, workspace recording and exact PublisherStudio peer, editor session, publication, page and title. The application reruns the existing held-out CPU route and joins the verified transcription job, model revision, checkpoint, adapter, approval and audio digests to the canonical transcript SHA-256. The receiving app requests its own approval and independently reads back the text in the native Story. The protected receipt must match the source, publication and page recorded by the approved LocalGPT action. This path produces an editable plain transcript.

A second offline run on the pinned official checkpoint trained on three synthetic Samantha clips and evaluated three distinct Daniel clips. It updated 73,728 parameters in 12 steps with rank four, seed 1234 and a 0.0001 learning rate. A fresh worker reloaded adapter SHA-256 \`07837e6908771fb53151943e17c539f4ba27ba2113fae36d5ace7c9c069f86bc\`. The held-out mean loss fell from 0.9005271 to 0.8824304. Both base and adapter still made five errors over 26 reference words, for 19.23% word error rate. The held-out comparison has no demonstrated WER improvement. The separate historical managed activation/revocation evidence above remains applicable to the scope in which it was recorded.


The managed Release handlers repeated those six recordings as attempt \`8272bce3-25dc-442b-9913-7c41b89ad40f\`. The maintained recipe ran 24 steps, updated 73,728 parameters, and independently reloaded adapter SHA-256 \`A0C31CA7D37FBD501595A05298239B01E1D41743BA9DFEE3C39382E9D642F42B\`. Both versions made five errors over the same 26 words. Held-out mean loss fell from 0.9005271 to 0.8567246. Separate fixture approvals were required for training, activation, publication and revocation. The adapter served the one approved recording in the embedded runtime initially and after process restart. The approved publication emitted transcript SHA-256 \`1F2B177D4A5F20AEFE7D9BF44BB76DBB1D8CE656F8E65BC416651B01577B4EE5\`. The same approval could not dispatch a second Story. The isolated PublisherStudio receiver saved and reopened the exact text and provenance through the native Story approval route. The next LocalGPT process confirmed the revocation persisted and the default checkpoint still served the same text. These tests scripted the transport between the two native applications. Signed ordinary UI delivery, timing and demonstrated recognition improvement remain release checks.

The reproducible test project is \`tests/GraftWhisperTranscript/GraftWhisperTranscript.csproj\`. Use a disposable app profile under \`managed-profile\` in the supplied scratch root, the pinned files under \`model\`, and the six WAV/transcript records in \`fixture.json\`. Set \`PythonCore__ModelRoot\` to that scratch root and configure its Python.NET interpreter, venv and shared library. On macOS select the disposable user profile with \`CFFIXED_USER_HOME\`. Run the three \`train\`, \`publish\` and \`rolled-back\` phases as separate processes against the same scratch root. The fixture writes \`managed-transcript.json\` for the PublisherStudio native-delivery regression. The embedded Python runtime emitted its existing semaphore cleanup warning at process exit.
