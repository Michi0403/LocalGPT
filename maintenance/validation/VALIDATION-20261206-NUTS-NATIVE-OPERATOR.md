# Native assessment and enterprise operation · 6 December 2026

## Native assessment

On the isolated LocalGPT source build the operator selected the local Ollama `qwen2.5:1.5b` route in Chat configuration, applied a versioned one-case scenario, and ran it through the native Council. Scenario `956d6ce1-e4b3-4e29-b1de-353dae4655a8` revision 1 requested the train platform number in JSON. Assessment `e39c3297-518c-4e21-aafd-5990a08f65f9` produced Council run `5e70b063-bce3-4563-9607-7399576c2c2c`. The native evaluator graded the subject correct. Zero independent reviewers were configured or required. Two provider turns succeeded and four peer-review attempts failed. Opening the assessment by ID and following its linked Chat showed the completed transcript, including the final answer and Human follow-up status.

| Application file | SHA-256 |
| --- | --- |
| Frozen assessment manifest | `0B077EFDC59B3BAC003F107429AE7BDC7B0478AFBD57D7529607EB034C2FBBFF` |
| Dispatch receipt | `5618A3AB625732123FD222BDA282D13A6DD66719A81BF8B118DC43E02E9D7642` |
| Case evaluation receipt | `83BE6F1080FFF3ECEF280AA5C2402DF7C31740D8428566596762E28C036BCF20` |
| Archived Chat transcript | `F13D6275F5079CA145FBBB4587453D587F9A46D45CFEA34AF55510FC2280A76D` |

The compiled native recovery regression opens an interrupted three-case fixture in a new service. Of six planned subject cases, one had an answer and five remained unmeasured. The JSON retained the two ordered routes, saved results and planned cases, excluded the held-out answer, and rejected an evaluation copied from a different case. The live single-subject case supplies no independent reviewer qualification.

### Independent reviewer calibration

Codex testing froze two held-out families for direct reviewer calibration. The two-route run qualified one reviewer with 2/2. The four-route run qualified three with 2/2. Gemma scored 1/2 in both runs. The native assessment used a separately frozen ordering task whose prompt and family differed from both calibration cases. Each calibration report contains the verified digest of each actual route.

| Native assessment | Required reviews | Provider turns | Subject and review results |
| --- | ---: | ---: | --- |
| `8f2e1b8b-a1b9-4cb0-b540-0852b2e4a39b` | 0 | 5 completed, 1 failed | The UI submission retained zero required reviews and no calibration run. |
| `67158215-8754-47df-afda-6ca88f521a3f` | 2 | 5 completed, 1 failed | One subject was unmeasured, one incorrect. The evaluator rejected the eligible review during JSON parsing. |
| `56e00cfe-e89d-4008-9136-425a5d966f0d` | 2 | 9 completed, 1 failed | Of four subjects one was unmeasured, one incorrect and two had invalid format. The evaluator rejected all six attempted independent decisions. Self reviews were excluded. |

The original Ollama client passed HTML-encoded display text to the independent decision parser. The fix decodes that transport once and still requires a single JSON object, a Boolean decision, a nonempty reason and unique properties. A negative decision remains valid dissent. The original receipts retain their parsing failures. The new assessment manifest also binds the selected route to its observed digest where available. Historical manifests export unknown digests. [Calibration, assessment and transcript receipt hashes](VALIDATION-20261206-NUTS-NATIVE-REVIEWS.json)

## Signed document delivery and remote Council

A fresh enterprise test pairing used registered identities, MFA and native approval paths in LocalGPT and PublisherStudio. PublisherStudio 5.2.9 advertised its capabilities. With LocalGPT signing fix `731ccf5436436989ed1b2208544c076afc9becf9`, a request with unspecified interaction kind was signed and encrypted, approved in both applications and applied in the active PublisherStudio Word editor. LocalGPT received the resulting 1,980-byte DOCX. Its `word/document.xml` contained the exact synthetic test paragraph. Download SHA-256 was `F0CEE801428B28F7799CC708A54E4C4754101F47D542024181A1D6D5CEB806B7`.

| Receipt | Identifier |
| --- | --- |
| Sender completion | `10fd51f5-ae3f-41de-a350-d18a6e031c2c` |
| Receiver request | `93d70374-aae5-4512-8d0a-3f9adce4081c` |
| Correlation | `44aa4bde-f79b-42f0-ad65-4e8588ede0d1` |
| Native object | `b89042d3-078e-4629-96ae-5a4fb306c83c` |
| Native page | `ef2e040f-32ab-4e44-bc74-301bb693c203` |

In the reverse direction, PublisherStudio's normal Council sender requested `gemma3:270m` and `qwen2.5:0.5b`, in that order, on the local Ollama endpoint. LocalGPT received both selections under request `c457737c-c886-4285-a6ad-6a89ee17ad6e`, correlation `cb8d6f78-f7dc-4a09-9cb3-1bfcaaca7aab`. Approval `83a3f049-8bdc-4d5c-b0ab-1d6d6b73b8c5` was used once. Run `829b50a0-5f6b-4e9e-96cf-81cb95031866` completed five steps. Chat rejoin by run ID showed both participants, review, consensus and the final answer. These two routes are the measured remote roster for this run.

A second signed request selected six local routes. Run `830a5a30-b88d-4253-8db6-06e1cbfdb071`, correlation `9535b5ba-15a1-4e8b-9543-cab11b8156d8`, retained all six on both ends. The selected adaptive workflow used the compiler team. Thirty actual provider turns completed with peak concurrency one. Native execution completed and the outer compiler goal failed. A third request preserved three selections including an unavailable second endpoint for the same model name. Run `d486db36-1189-47f1-abba-e5b09519ce4e` failed before a provider turn. The original durable goal incorrectly indicated completion. Commit `312e4328` carries a pre-dispatch failure into the final goal and serialized result. Its compiled regression also exercised legacy successes and verification failures.

Codex testing completed the eleven scoped, one-use approval actions across the paired scenarios. The signed wire receipts and native editor verification are preserved in PublisherStudio's `artifacts/validation/careful-chipmunk-live-pair-20261206` with its checksum manifest `9FE120F9FD5570A9DED86F4F3721308A73D85FEEBA4478C89C316D5E3495902B`.
