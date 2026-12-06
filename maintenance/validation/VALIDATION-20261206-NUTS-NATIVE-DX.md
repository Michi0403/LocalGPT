# Ordinary Council native DX learning verification

On December 6, 2026, Codex testing verified that a consented, read-only native DX call creates a durable parameter-validation receipt for the participant that issued it. Commit `0b1e5d94` introduced ordinary Council evidence. Commit `8b8b5033` connected the native registry audit to it. The tested source-built Release assembly had SHA-256 `18084ECF20FECF6F730744F632F144A324370597783F5D3FE4AD158E33F04D46`.

Before the fix, ordinary run `4ddb8620-f10f-419d-9716-1f6b5f5d4c32` persisted three successful discoveries and two pre-dispatch schema rejections. A fresh process found all five native registry operations. The learning journal contained just the run-consent record.

## Three post-fix runs

All three used the production Council service, registry, schema validator, read-only handlers and SQLite persistence in disposable profiles. Each run opted into learning and had its own frozen task. Each follow-up used a separate copy of the original synthetic project database. Only the discovery broker and the regex lookup were visible to the model.

| Provider and Council run ID | Observed operation | After reopening the database | Final answer |
| --- | --- | --- | --- |
| Live Ollama, original task, `ac59e3f3-1b70-4e3d-9f0e-9ad65d471c97` | Two calls omitted the required pattern name. The model printed a valid correction without dispatching it. | Two distinct failed receipts on the same candidate. | Failed exact comparison with `c`. |
| Live Ollama, operator-assisted follow-up, `ba18e045-1120-4996-a7ef-33b33ed7126a` | Codex testing supplied the correct name. Five dispatches returned the same stored row, `builtin.whitespace-pattern`, pattern `\s+`, flags `c`. | Five successful receipts on the original candidate, each tied to its own operation. | The model returned `UNMEASURED` despite receiving the correct flag. |
| Scripted loopback provider, `5eea0a2a-de37-4bb1-984b-c6fe6a157317` | The broker found the requested descriptor, the registry rejected the missing name, and a corrected lookup returned the seeded row. | Three native receipts. The failed and successful lookups shared a candidate. | The scripted provider returned the flag `c` from the handler response. |

Both live runs used `qwen2.5-coder:1.5b`, digest `d7372fd828518a4d38b1eb196c673c31a85f2ed302b3d1e406c4c2d1b64a0668`, in the same project, revision, team and role. Five repeated reads support one operator-assisted correction. Autonomous recovery, improved final answers, collaborative source-code repair and cohort efficacy remain unestablished. The scripted run verified the complete application path in a single run.

## Reproducible receipts

The verifier joined each learning receipt to its operation through the SHA-256 of the lowercase operation UUID, then checked run, role, project, revision, route, model digest, phase, schema and verdict against the reopened records and typed results. The SQLite retention, privacy, replay and consent regressions in `tests/CouncilLearning` passed. The transport and discovery regressions in `tests/LargeFunctionCatalog` passed. A versioned extract contains representative operation/receipt pairs, outcome counts, route digests and journal fingerprints. [Selected machine receipts](VALIDATION-20261206-NUTS-NATIVE-DX.receipts.json)

The retained local archive `artifacts/qualification-20261206-dx-native-fixed/dx-native-verification.zip` contains 44 files, including all three database snapshots and journals. SHA-256 is `C415FECDAEEF9C16CC7D22A293CC96C7580BB557110B87799E1FBB7E9DFD436F`. Its sealed narrative miscounted successful transport responses for the assisted live run. The raw responses and `checked.json` record one HTTP 400 followed by eight HTTP 200 responses. The pre-fix comparison archive `artifacts/qualification-20261206-dx-broker-pilot/dx-pilot-prepatch.zip` has SHA-256 `2D8DF3213A95DEC7FDEB8A36CCD8330C0AC0B9315860992152E3E69FCEA885FD`.
