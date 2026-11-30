# LocalGPT 8.0.4

- Check the macOS notarization profile before the release build starts. Document signing setup and migration for release developers.
- Finalize macOS packages sequentially and wait for Apple to return a final status for each known submission.
- Preserve pending transactions for recovery when an upload result is ambiguous, and retain UTC timestamps when comparing them with Apple submission history.
