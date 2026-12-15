# From a reviewed article to a working EF Core query

The public walkthrough for site 1.5.4 uses 19 LocalGPT screenshots from the signed Apple Silicon 8.8.2 release. It keeps the PublisherStudio Story Editor screenshot in the shared section. The 96-second silent guide uses application captures, marked controls and result cards. The former 8.7.7 guide ended in the database. Its import did not require a model.

## What ran

In a disposable profile, both article presets returned one Markdown file each. The operator path inspected each result and approved the corresponding reviewed selection separately. The saved files matched both SHA-256 values in the [passage checks](VALIDATION-20261214-LEARNBASE-PASSAGES.md). The overview produced four passages and the ASP.NET Core notes three. Searching for “selective disabling” returned the fourth overview passage. Its text matched the original file. Only that passage was marked current and verified in the demo. The SQLite editor returned the identical full text. Its grid searches compressed previews, so the guide searches by verification status and selects the exact row before reading the long value.

The general chat test did not preserve the provider shown in the header. Its goal planner selected the default Ollama endpoint through the installed-model fallback. The disposable app was stopped. That path supplied no result for the comparison. Check explicit host selection and the routing decision before using general chat for any controlled comparison.

The two scored requests used the isolated loopback Ollama instance directly. The Qwen3 0.6B manifest was `6f76d4346c34ba89df6e137fb661b4bb4daf322c1151b6ef0dfda981070a851f`. Each fresh request used seed 42, temperature 0, thinking off, one CPU thread, a 1,024-token context and a 32-token answer limit. The question asked which EF Core 10 feature can disable the soft-delete filter without dropping the tenant filter.

| Input | Observation | Verdict |
| --- | --- | --- |
| Question alone | Denied the feature existed in the first sentence and reached the token limit | Incorrect |
| Same question with the reviewed clause | Answered “unsure” | Abstention |

Two calls exhausted the comparison budget. The second answer is not a safety refusal. The [independent SQLite check](../../tests/DocsFilterCase) ran with typed EF Core 10.0.15. It verified the default IDs, the extra row when only SoftDelete was disabled, the subsequent return to the original result, and exclusion of both other-tenant rows throughout.

## Site verification

The public integration tests passed for the two catalogs, 160 configurations, 35 roles, read-only endpoints, checksums, ranges, archives and rollback. The original, refreshed and lower-resolution H.264 recordings stalled in this Mac’s default headless Edge decoder. Software decoding played and sought the refreshed MP4 successfully. The final package offers VP8 WebM first and retains the H.264 MP4 fallback. With standard settings Edge selected WebM and played all eight chapter starts at 0, 8, 20, 36, 48, 64, 72 and 84 seconds. The full guide expanded. All 20 pictures on the LocalGPT page and all 16 on the PublisherStudio page decoded. Neither page overflowed at 320, 390, 768 or 1,440 CSS pixels.

## Training boundary

This is a demonstration of a knowledge gap. It grants no ACORN or NUTS success, policy promotion or consent. Preserve the source revision, separate model attempts from the independent execution result, and keep the shown example outside held-out evaluation. A proposed lesson requires review and consent. Use a fresh task family for evaluation. Stop on a legitimate refusal or an uncertain delivery. Do not retry those responses automatically.
