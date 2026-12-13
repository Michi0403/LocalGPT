# LocalGPT 8.6.4

- Archive and restore a single reviewed package for a pinned model, with a separate confirmation for training examples.
- Keep package bytes and identity intact. Prevent duplicate import of an archived version and leave outgoing copies unchanged.
- Remove an archived layer from the current selection while preserving the other layers. Restoring a package does not select or load it.
- Protect the selected files while a render uses them and reject a move when the checkpoint or payload differs from the review.

[Learning exchange](../../docs/guide/learning-exchange.md#archive-or-restore-a-package)
