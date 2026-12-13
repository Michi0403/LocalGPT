# Independent Whisper adapter replay

December 13, 2026 on Apple silicon. The [offline replay](../../tests/Test-GraftWhisperReload.ps1) checks a historical development case and reads no active training job or routing policy. The original managed job began on December 11 under LocalGPT 8.3.9 at `58aa8850`. The current test ran twice on one CPU thread with the installed Python environment. The two results agreed.

## What changed

Every reference sequence received a lower teacher-forced loss. Every independently generated, normalized word sequence stayed identical. The adapter failed to improve transcription accuracy on these three clips. There were no gains hidden by compensating regressions.

| Held-out clip | Reference words | Base errors | Adapter errors | Loss change |
| --- | ---: | ---: | ---: | ---: |
| 1 | 9 | 2 | 2 | −0.0469233 |
| 2 | 8 | 1 | 1 | −0.0331056 |
| 3 | 9 | 2 | 2 | −0.0513794 |

Both word error rates were 5/26, or 19.23%. Mean loss fell from 0.9005273 to 0.8567245. The independently calculated means were within 0.00001 of the saved verification. These clips have already been examined and cannot establish prospective transfer. Keep the candidate unqualified. A future comparison needs fresh speakers and tasks, verified transcripts and the ordinary approval path.

## Identity and method

The original training attempt was `5270d417-3f50-4d82-80ce-1716b9a03556`, with 24 optimizer steps and 73,728 trainable parameters. Its test deployment was revoked. The replay verified the pinned provenance, revoked record, 11 base files, ordered checkpoint digest, six audio and transcript pairs, evaluation split and two adapter files. It used the archived six-clip input list to locate the matching audio and base files. The list belongs to a separate replay, so its settings do not substitute for the managed recipe.

The separate transcript fixture `2a5ef67a-a395-4de7-a1ba-bd2f6a5e8491` shares adapter weight SHA-256 `622756d0dab86f4883503fa9db0f0fb61915d770107b189d42cac4dc0371b45d`. Its attempt identity differs. The second local configuration also serializes the two target modules in reverse order. The check refused the swapped configuration even with identical weights. Five additional controls modified one copy of each pinned file and were rejected. No authorization was reused across attempts.

The replay loaded Whisper Tiny revision `169d4a4341b33bc18d8881c4b69c2e104e1cc0af` offline and generated each transcript before passing reference tokens to the separate loss computation. It combined all 24 projection updates directly from the 48 low-rank safetensors using the recorded rank and scaling. It repeated generation, word alignment and next-token scoring, then rechecked the original files. The model was never exposed as a serving route. The 14 managed ASR regressions also passed.

## Reproduce from the local archive

Use the archived attempt directory containing the original provenance, serving record and output folder. Pass the original input locator JSON. The manifest contains absolute file locations and is intentionally pinned. No source audio, raw transcripts or weights are checked in.

```sh
pwsh -NoLogo -NoProfile -File tests/Test-GraftWhisperReload.ps1 \
  -Python "$python" -Attempt "$attempt" -Inputs "$inputs" -VerifyOnly
pwsh -NoLogo -NoProfile -File tests/Test-GraftWhisperReload.ps1 \
  -Python "$python" -Attempt "$attempt" -Inputs "$inputs"
```
