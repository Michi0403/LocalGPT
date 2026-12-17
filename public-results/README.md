# Council results

[View the Council grid](https://localgptbymichi0403.legendarymichi.eu/#models) or [download the public aggregate](council-results.json). Every system uses the same capability columns. Each row represents a model and a platform. Select a hardware label to filter the rows, or search for a model across systems. Matching model names alone cannot confirm matching revisions or thinking settings.

The UTC timestamp comes from the newest included receipt. Each nonempty cell lists completed cases, passes, first-attempt passes and ungraded outcomes, in that order. Subtract ungraded outcomes from completed cases to get the graded denominator. A null NUTS cell is pending. A null workbook cell means the separate control was not tested and contributes nothing to the row denominator.

The closed Mac and RTX comparison contains 56,800 NUTS positions with role totals. New calibration rows include 71 tasks at five requested settings. A task's `role` is a zero-based index into `roles`. Each string in `calibration.taskOutcomes` corresponds to one task in catalog order. Read its characters in `settings` order, with 0 for first-try pass, 1 for retry pass, 2 for format failure, 3 for wrong answer and 4 for ungraded. Retry calls are counted separately. Sampled allocation records observed contexts, which may be capped below the requested values.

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
