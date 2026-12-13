# LocalGPT 8.5.7 candidate

This update follows [8.5.6](CHANGELOG-v8.5.6.md).

Use the evaluation-only `guest-revision-v3` comparison to include a new reviewed draft that exhausts its single file's author assignments. Freeze the total per-file limit with the approved revision and elapsed time budget. Inspection shows the number of assignments, provider attempts and the digest of the saved draft.

The Council verifies that it created the draft, observed every rejected response and read back the same assignments. A failure counts once toward task delivery. It supplies no stdout training label. Pending reviews, ambiguous outcomes and partially completed drafts stay unmeasured. A later change invalidates the outcome. The existing draft remains available for recovery.

See the [operator guide](../../docs/guide/chat-and-council.md#when-a-new-draft-exhausts-its-author-assignments) before reserving new trial families.
