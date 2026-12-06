# Family admission and historical evidence, 6 December 2026

Codex testing inspected the existing Windows LocalGPT data read-only. The installed historical LoRA attempt and evaluation files are traceable. They do not establish the family-disjoint, prospective transfer comparison needed to activate a learned Council routing policy.

## Installed source inventory

The installed `localgpt-memory.db` had 61 tables through EF migration `20261126100000_AddModelAdapterRevisions`. A read-only SQLite connection with query-only mode found 140 Council knowledge entries, including nine current user-verified entries that passed the initial reviewed-source filter. Verification classifications were 9 UserVerified, 52 SourceBacked, 1 RuntimeDetected and 78 ModelSuggested. There were 242 archived Council Markdown logs and 88 benchmark evidence directories. The database had neither the CouncilLearningEvidence table nor the NutsNeuralRecords table. Historical knowledge, log and benchmark counts do not supply a persisted coordinator-verified schema outcome with its exact role, scope, prompt and provider revision for the new ranker.

## Archived dataset

The source job was `ModelTraining/codex-qa-20261205-r3-dx-lora`. Its attempt `6de36bb187a2419abe907cea5835c89f` recorded `Dataset.Kind = legacy-unverified` and application revision `8.2.9+1006d72586ab30bc049969cab6a2999b085d7256`. The SHA-256 of `attempts/6de36bb187a2419abe907cea5835c89f/provenance.json` was `62703ae5f3389e83325f4352622aea8ce0ea97053535b4d91b04675b1d1adfa7`. Train and evaluation files at both the job and attempt matched the stored digests. Held-out and challenge inputs came from `QA Acceptance/20261205-r3/model-qualification/lora/installed-approval-served`. All paths here are relative to the installed LocalGPT data root.

| Artifact | Rows | Distinct normalized prompts | File SHA-256 |
|---|---:|---:|---|
| train.jsonl | 900 | 614 | `04fa921deadde28bb366a5a6682b4ac00651a380a0a7b618fe6e3dfe3fb15e9e` |
| eval.jsonl | 16 | 10 | `f06246e0bd87ba0f6030a09421273616bc602b138a6b866817ac54260498bf74` |
| heldout.jsonl | 24 | 14 | `828056f8cd2a6482b5b59ccb8c1000e17d7370ab4c891c43c8f83293b447a463` |
| challenge.jsonl | 24 | 24 | `f6ec4d4f1e82d56ba9274efdf2eb9ccf9ccecbc294c1f27666769337060ada4d` |

Prompt comparison used Unicode NFKC, whitespace collapse and uppercase. No pair of files shared an exact normalized prompt. Parsing each expected DX call and comparing the function name and typed JSON arguments independent of property order found two exact calls repeated between train and eval, four between train and heldout, and none between train and challenge. The 24 heldout rows contained ten different expected calls. All 24 distinct challenge calls had the same function and argument-key shape. These counts identify literal overlap and repeated structures. They do not establish semantic independence. Both evaluation files were already used in archived assessments and cannot become previously unseen prospective trials by renaming cases or splitting rows.

## Maintained qualification path

The approved knowledge and DX preparation functions require the operator to assign a reviewed family to each source example. Both reject normalized duplicate prompts and families spanning the training and evaluation sets. The DX path also compares exact function names and typed arguments across splits. The persisted family manifest records split, normalized family, prompt and line hashes, and the knowledge revision or registered DX schema revision. The preparation receipt and training attempt bind the manifest digest. Older jobs with no mapping remain readable with unverified family qualification. The installed historical files above were left unchanged.

Native reviewer calibration compares individual prompt digests across scopes and reviewed families within a team and role. A report without this index cannot certify a reviewer. Calibrated review also requires two distinct families, a pass on every role case and the matching provider revision. Family names are operator judgments. Equivalent tasks given unrelated family labels still require independent review.

## Regression controls

Source commit `d2874881`. Both Debug test executables exited 0 on Windows. `NativeCouncilContext` tested reordered cases, relabeled or Unicode-equivalent prompts, a paraphrase in the same declared family, a different role, missing case indexes, duplicated DX calls with reordered argument properties, split violations, row and source revision hashes, manifest tampering and legacy reads. `NutsNeural` exercised the approved SQLite training and transfer lifecycle, including a Unicode-equivalent family crossing a split. These were test fixtures. The Debug application compiled and emitted its DLL, with four warnings in other files. The full command later failed in the post-build browser compiler provisioning step.
