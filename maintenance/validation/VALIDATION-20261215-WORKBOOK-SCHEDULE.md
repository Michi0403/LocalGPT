# Reopening a reviewed workbook comparison

The [operator guide](../../docs/guide/chat-and-council.md#checking-a-reserved-comparison) describes local inspection. Before this change, the direct inspection test on `9369c2ba` could reserve a comparison but could not retrieve it by trial ID.

The inspector uses a single deferred SQLite read transaction. It verifies the approved reservation and screens the stored families against the current candidate, its original observations, other reservations and later exposure. Only the exact reservation being inspected is excluded. It recomputes the original plan digest before returning any slots. A different build or changed comparison contract cannot silently replace the reviewed one.

The schedule uses the same deterministic three-strategy order as the guest comparison. Neither expected answers nor outcomes enter that order. The operator sees one-based positions, opaque family labels, repetition numbers, strategy names and policy revisions. The returned pages contain no prompts, controls, worksheet targets, verifier digests or endpoint addresses.

Run `pwsh -NoLogo -NoProfile -File tests/Test-WorkbookQualification.ps1 -PublisherRoot ../BlazorPublisher -IncludeStockReferences` with current Release builds in the adjacent checkouts. Four synthetic profiles exercised paired native workbook creation, original and revised balances, and memory saving on and off. The workbench opened page zero. The test checked all ten pages against an independently computed order for 51 families, three strategies and three repetitions. It reopened each profile in a separate process and compared the complete page digest. All 459 positions per profile and all four restart checks passed. The journal digest stayed unchanged.

A different role or project could not inspect the schedule. A later observation and altered training provenance each withheld all slots. Restoring the original fixture recovered the original page. These are inspection tests. No real model assignment, training authorization or verified improvement follows from a schedule.
