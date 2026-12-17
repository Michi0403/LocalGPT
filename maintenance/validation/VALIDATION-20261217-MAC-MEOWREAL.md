# Mac validation of the LocalGPT browser helper

Tested on Apple Silicon on 17 December 2026 with disposable profiles. The
scope was LocalGPT and the browser bridge from MeowReal. The game engine
was outside this run.

## Runtime

The original browser binary failed during a real SmolLM2 load. The corrected
bridge at `65acdd7c` reads WorkerFS files normally and uses a 5 MiB stack.
The [source and build instructions](../../build/taco-wasm/README.md) include
the upstream revision and the full compiler configuration.

The Mac build used Emscripten 3.1.56, CMake, Ninja and llama.cpp b11878.
Its generated files differ from the shipped Windows pair.

| Mac output | SHA-256 |
| --- | --- |
| meowreal-llama.mjs | `a5d52bdd84dcc8a9e54b584ffdca3e5aefe658e4a07b2ed1ada696a42d983396` |
| meowreal-llama.wasm | `064d2955fd7df293884e510d88b3eddd72d47607dbcae06401cf00e423e5117d` |

Both pairs produced nonempty output in Edge for all 15 catalog files.
The output digests matched across the two builds for each file on the same
synthetic prompt. This checks compatibility only. It does not measure model
quality or add any NUTS results. The checked-in Windows pair was retained.

## Integration checks

- Edge and WebKit generated replies with the reference file. Persistent
  profiles saved, reopened and removed it. A private WebKit profile could
  run inference without persistent storage.
- The Install flow downloaded a pinned file, rejected a simulated corrupt
  mirror without damaging the saved copy, and exported verified bytes.
  The isolated worker smoke test also passed in Mac Edge.
- The host library downloaded and hashed SmolLM2 in its configured folder.
  Upload review was canceled before sending any bytes. Upload behavior was
  tested against a simulated service only.
- The companion fixture covered import consent, containment, format, length,
  digest, overwrite rejection, local adviser eligibility and tool restrictions.
  Restored operator-only selection alongside standalone mode and corrected
  targeted help for the quick controls.
- The public site tests covered the original scores, 225 configurations,
  35 roles, read-only downloads, range requests, packaging and rollback.
  All 15 local mirror responses matched the approved digests across
  3,739,824,000 bytes. Live deployment is a separate operation.

The Linux browser workflow tests the shipped JavaScript and WebAssembly
using Chrome. The full Install screen still requires an application test.
