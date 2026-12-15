# NUTS attempts after a host outage

A disposable four-task direct scenario used a limit of two subject sends per case. The first task hit a simulated outage twice. A fresh process read the original plan and both continuation receipts and found zero eligible retries for that task. Three other tasks remained unstarted. It sent nothing. An old approval and a new preview with no eligible calls were both rejected for retry.

The second task failed once. The retry preview now showed two operational failures and just one eligible call. The resulting child mapped to the second task only. The remaining two tasks then finished with six sends in total. The first failure stayed visible. The tests also rejected a zero limit and kept the limit unknown on an older plan. They exercised missing continuation links, stale approvals, writer exclusion, cancellation, offline and returning hosts, revision mismatches and a killed provider fixture.

New direct NUTS plans record the effective maximum number of subject sends. The preview sums recorded attempts by original task and profile across the parent and all linked children. It includes these counts in the confirmation fingerprint. A sent request with no certain outcome remains excluded. A provider failure before sending consumes no subject call. The separate approval for operational retries remains necessary. The limit covers application-level sends, not individual network packets.

The original 8.4.0 assessment predates this field. Do not assign a retrospective limit, replace its plan or continue it before the terminal report is present. No test in this change contacted an installed model.

## Role clarification

Before the change a synthetic privacy refusal triggered a second request because it contained a generic capability phrase. Assessment scoring still uses the old rules. Automatic role clarification now requires a complete generic reply on a task which permits it. The reminder explains the text-only task and allows the model to decline. The fixture retained both the original failure and the successful second response. A repeated generic reply stopped after the reminder. Privacy, authorization, safety, uncertain delivery, missing input, abstention and an exhausted budget each stopped after one call.

## Verification

The Release build with the repository gates passed using cached project references, one CPU and a bounded managed heap. Compiler analyzers, guest and browser provisioning and DocFX generation were off. Four existing nullable warnings remained. The default `tests/NutsCaseAccounting` suite, all 35 chat route checks, 48 simulated Ollama combinations and the independent EF Core 10 query passed. The two recorded walkthrough requests remain closed.
