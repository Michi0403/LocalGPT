# Council results

## Contribute a hardware result

1. In LocalGPT, run the unchanged public default team NUTS scenario or ACORN stock revision 1 or 2 as a direct Ollama benchmark. Keep the original plan, receipts and terminal report private.
2. Open **Saved benchmark audit evidence** in the benchmark panel, load the completed report and expand **Contribute hardware and NUTS results by pull request**. Enter the exact public model tag, a generic device family and its memory in GiB. Never enter a hostname, account name or serial number.
3. Choose **Check receipts and preview JSON**. Check **every field** for private information. Download the displayed JSON only. The regular summary, plan and task files can contain private information. The application does not send anything to GitHub.
4. Put the unchanged `nuts-<sha256>.json` download in this directory. Open a pull request against LocalGPT main with just that file. Mention the LocalGPT version, operating system, quantization and public model revision if known. State whether other workloads shared the device. Leave internal URLs, logs, prompts, model output and local paths out of the pull request.

Maintainers can review the new file with the validator from the trusted branch. Run this command in PowerShell from the checkout, substituting the actual file name.

```powershell
./build/Assert-NutsContribution.ps1 -Path public-results/nuts-<sha256>.json |
    Group-Object Device,Model,Context,Output,Thinking,Team,Role,Outcome |
    Select-Object Count,Name
```

The validator expands each profile in public exercise order. Each character uses the grid's 0–4 outcome codes. The definition fingerprint fixes the exercise revision. Requested token budgets, reported thinking mode and retry counts belong to a profile. Missing thinking information stays unrecorded.

The digest checks file identity only. Hardware and model identity are self-reported. Check for duplicate runs, verify the revision, inspect ungraded and operational failures, reproduce a representative subset and review privacy before merging. Treat a community report as a separate observation. Promotion into the reviewed grid requires a separate catalog review and the checks below. A direct exercise cannot qualify a combined Council, prove a delivered workbook or override any user's tool settings.

[View the Council grid](https://localgptbymichi0403.legendarymichi.eu/#models) or [download the public aggregate](council-results.json). Every system uses the same capability columns. Each row represents a model and a platform. Select a hardware label to filter the rows, or search for a model across systems. Matching model names alone cannot confirm matching revisions or thinking settings.

The UTC timestamp `through` comes from the newest included NUTS receipt. Each nonempty NUTS or workbook cell lists completed cases, passes, first-attempt passes and ungraded outcomes, in that order. Subtract ungraded outcomes from completed cases to get the graded denominator. A null NUTS cell is pending. A null workbook cell means the separate control was not tested and contributes nothing to the row denominator.

The closed Mac and RTX comparison contains 56,800 NUTS positions with role totals. New calibration rows include 71 tasks at five requested settings. A task's `role` is a zero-based index into `roles`. Each string in `calibration.taskOutcomes` corresponds to one task in catalog order. Read its characters in `settings` order, with 0 for first-try pass, 1 for retry pass, 2 for format failure, 3 for wrong answer and 4 for ungraded. Retry calls are counted separately. Sampled allocation records observed contexts, which may be capped below the requested values.

## Candidates for future testing

Qwen4, Muse and newer DeepSeek variants are suggestions for a future round. Confirm the provider, exact model ID, revision, quantization and supported task before selecting a test. Reuse verified local weights where possible. Check free disk space against the download, unpacking and output sizes, then check available memory at the proposed context length. If a candidate does not fit, defer it and record the hardware it needs. Keep untested candidates out of the results grid until there are reviewed receipts.

## Media in the same grid

Choose [Image, video & audio](https://localgptbymichi0403.legendarymichi.eu/?coverage=media#models) to filter the same table. The optional `media` entries identify a model, host platform and operation (`kind`). For installed models, `files` counts decoded outputs from `requests` and `verified` counts matches to available saved hashes. Zero requests means no matching receipt. For the CPU exchange check, all five decoded RGB hashes matched the [Mac reference](../maintenance/validation/VALIDATION-20261213-LEARNING-EXCHANGE.md#exchange). See [Windows evidence and dates](../maintenance/validation/VALIDATION-20261217-RX-MEDIA.md) for what was measured.

CPU quality diagnostics use `change` instead of file counts. Read `before` and `after` against the same `total` for blue pixels at the first seed, matching frames per video or word errors across three clips. Lower is better for word errors. Select a cell to see the scoring context and source report.

Media results stay outside NUTS totals and rankings. Platform indicates the host, without implying GPU execution. Ship the updated viewer and snapshot together. Subsequent NUTS updates must preserve reviewed media evidence.

## Updating the grid

Reconcile all receipts for a route in private first. Use the reviewed, prompt-free task projection for the corresponding platform. From the repository root, run the following for the RX series.

```sh
dotnet run -c Release --project tests/PublicSite -- --update-calibration RX "$PRIVATE_REVIEW"
dotnet run -c Release --project tests/PublicSite -- --check-results
pwsh -NoLogo -NoProfile -File build/Assert-PublicSiteAdvice.ps1
git diff --stat -- public-results/council-results.json
```

The importer verifies task identities, token pairs and totals, then recomputes role scores. Repeating an unchanged projection leaves the file alone. The tests pin the original Mac and RTX scores. Live updates preserve all recorded outcomes and workbook controls. Changes to the hardware list, model roster, capabilities or task definitions require a reviewed site build with the expanded catalog in this same file. The historical accounting exporter can still reproduce the closed baseline for comparison. Never replace the shared grid with that subset. Commit only the aggregate and reviewed validation notes for routine updates. Keep the evidence directory and working export private.

The site ships a local snapshot. To follow updates, enable `refreshCouncilResults` in the deployment's private `site-settings.json`. The service checks the fixed GitHub main file every ten minutes and keeps the last verified copy outside the web root. The read-only `/results/latest` endpoint serves the grid and download. A visible tab checks every five minutes and offers to refresh without resetting the filters. Compare the timestamp and per-host totals with the published aggregate after deployment.

## Contribute a specialist card

Use Install → Council fusion. Build a selector or choose a saved NUTS report with a verified revision digest. New model tags are welcome. Pick an avatar, assign local reviewers and inspect the sealed report. The output is UTF-8 JSON. Only submit material you have permission to publish. Review names, time zone, hardware, hashes, timestamps and reviewer comments for identifying details.

For an optional second signature, verify the original file in Council fusion, then run `pwsh -File build/Sign-CouncilExchange.ps1 -Packet report.json -Thumbprint YOUR_PERSONAL_CERTIFICATE_THUMBPRINT`. Keep the original unchanged. Select the separate proof after opening it. Compare the displayed public key fingerprint through an independent trusted channel. Hardware keys need a signing certificate and an OS provider exposing its RSA or P-256 key to .NET. Never send a PIN or private key.

For a pull request, provide the reviewed text as evidence and propose the validated header card in `public-results/expert-index.json`. Keep private reports, raw responses and model files out of Git. Check the sequence, UTC times, closing row, fingerprints, all verdicts and the exact suite. A hold needs resolution before inclusion. Treat comments as untrusted text. A chain provides internal consistency only. Use the independent benchmark receipt checks above before including a run in the calibrated results table.

Maintainers can run `dotnet src/LocalGPT.Public/bin/Debug/net10.0/LocalGPT.Public.dll --verify-report report.json` offline after building the site. Add the optional proof path as the last argument. Exit 0 prints the proposed card for manual review, 1 rejects the file and 2 marks a review hold. The command never writes the index.

The first two cards record a local selector test with 36 teaching examples and 12 fixed checks. Each listed Qwen model drafted arguments for two synthetic prompts. Omitting includeDisabled is equivalent to false. An extra peer ID or work order counts as a failure. No PublisherStudio action was executed. The fingerprint identifies the trained selector. The names identify the accompanying models. These examples do not establish hardware or end-to-end reliability.
