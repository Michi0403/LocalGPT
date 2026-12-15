# Council results

[View the Council grid](https://localgptbymichi0403.legendarymichi.eu/#models) or [download the public aggregate](council-results.json). The UTC timestamp comes from the newest final receipt. An unfinished case contributes no score. Each nonempty cell lists completed cases, passes, first-attempt passes and ungraded outcomes, in that order. Subtract ungraded outcomes from completed cases to get the graded denominator. The stock workbook is separate from the 56,800 NUTS positions.

## Updating the grid

From the repository root, use a private evidence directory and a new file outside the repository. Use a Release build of LocalGPT for the accounting project.

```sh
dotnet run -c Release --project tests/NutsCaseAccounting -- --public-council-results "$EVIDENCE_ROOT" "$NEW_PROJECTION"
dotnet run -c Release --project tests/PublicSite -- --update-results "$NEW_PROJECTION"
pwsh -NoLogo -NoProfile -File build/Assert-PublicSiteAdvice.ps1
git diff --stat -- public-results/council-results.json
```

The exporter verifies the pinned plans and receipts. The update command accepts only advances in the four outcome categories for the existing model, host and role list. Unchanged projections leave the file alone. Review any correction, new model, new role or workbook change separately. Commit only the aggregate for routine updates. Never commit the evidence directory or the working export.

The site ships a local snapshot. To follow updates, enable `refreshCouncilResults` in the deployment's private `site-settings.json`. The service checks the fixed GitHub main file every ten minutes and keeps the last verified copy outside the web root. The read-only `/results/latest` endpoint serves the grid and download. A visible tab checks every five minutes and offers to refresh without resetting the filters. Compare the timestamp and per-host totals with the published aggregate after deployment.
