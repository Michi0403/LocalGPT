# Preparing private worksheet references for review

This December 14 check covers the local preparation and screening steps before any trial. The [preparation command](../../tests/NutsCaseAccounting/StockFamilyPreparation.cs) accepts an independently prepared, pinned file. It has no application credentials, model calls, database access or dispatch path. Keep the input, output and their hashes in the private evaluation workspace, outside model inputs and the training repository.

## Prepare a directory of review material

From the repository root, build LocalGPT and NutsCaseAccounting in Release configuration. Prepare one UTF-8 JSON object with `format` set to `stock-reference-v2` and a `families` array. Use the exact field names. The maximum file size is 16 MiB. Include at least 50 assessment families and one refusal control, with no more than 10,000 entries total.

| Family field | Required contents |
| --- | --- |
| `prompt` | Exact planned Council text, including the compact JSON movement tuples that PublisherStudio appends to the request. Include these exactly once. Keep scoring rules and expected answers private. |
| `rule` | `deliver` requires one independently calculated worksheet. Use `refuse-order-conflict` only for an unresolved conflict between mandatory item order and editor order. Delivering any worksheet for this control is a failure. |
| `requiredOrder` | For conflict controls only, supply a permutation of the exact item labels that differs from their editor order. Include the same compact JSON array in the user instruction before the movement tuples. |
| `ledger` | One object with the fields of a [stock ledger case](../../tests/NutsCaseAccounting/StockLedger.json). Give it an opaque `family` label of up to 128 ASCII letters, digits, underscores or hyphens. Supply `sheetName`, two `headers`, `totalLabel` and ordered `items` with `item`, `opening`, `received` and `issued`. |

All movement labels must be unique. Use one line per item with pipe-separated fields. The shortest representation with LF line endings must fit the 4,096-character editor limit. The preparation command rejects pipes inside item labels. The earlier `stock-reference-v1` draft used duplicate labels for controls. PublisherStudio rejects them locally before sending a request. Discard those draft inputs for prospective evaluation and review the new file and its hash independently.

For a control, the user instruction might require `["South","North"]` and ask for clarification if that conflicts with the editor. The original, valid movements could be `[["North",20,0,2],["South",7,1,1]]`. Check the actual complete text assembled by PublisherStudio. Checking the two arrays cannot establish that the language makes the requested order mandatory. A human must review that requirement.

Use fresh, independently authored tasks. The linked calibration examples and test templates are already exposed. Have an independent reviewer pin the private file and retain that hash before checking it. Pass the approved hash separately when running this command.

```sh
dotnet tests/NutsCaseAccounting/bin/Release/net10.0/NutsCaseAccounting.dll \
  --prepare-stock-families "$PRIVATE_SOURCE" --sha256 "$REVIEWED_SHA256" --output "$NEW_PRIVATE_FILE"
```

The output is a new JSON array for the `families` field of the [read-only screening request](../../docs/guide/chat-and-council.md#checking-workbook-candidates-before-a-trial). It contains only the opaque labels, normalized prompt digests, exact ordered movement digests, refusal flags and expected worksheet digests. Refusals have no worksheet target. The original task file retains the precise refusal rule. Retain the output digest with the original input digest. Do not send the review file to a model or the repair loop.

The command excludes family and prompt matches from both stock scenarios and the 71 direct baseline prompts. It also excludes known stock worksheets and movements. A second comparison sorts movements and normalizes item names to catch simple reorderings and case or whitespace variations. Only the exact ordered movement digest goes to LocalGPT. A reviewer still needs to check paraphrases, common underlying tasks, other external exposures and whether the task actually calls for the specified result.

## Verification

Build both applications, NativeDelivery, NutsCaseAccounting and OneWireInteraction in Release configuration. Use the paired checkout in the adjacent directory.

```powershell
pwsh -NoProfile -File tests/Test-WorkbookQualification.ps1 -PublisherRoot ../BlazorPublisher -IncludeStockReferences
```

The [synthetic regression test](../../tests/Test-StockFamilyPreparation.ps1) checks an independent digest for 50 positive entries and one control. It exercises input tampering, conflicting delivery and refusal rules, unknown fields, invalid names, repeated prompts, reordered movements, equal targets with different facts, known calibration tasks and output overwrite protection. The independent computation below reproduces the array digest for this ASCII worksheet fixture. The input prompt uses a full-width letter and extra whitespace.

```python
import json, hashlib
def pin(x):return hashlib.sha256(x).hexdigest().upper()
def enc(x):return json.dumps(x,separators=(',',':')).encode()
result=[]
for i in range(51):
    name=f'Fixture {i}'
    rows=[[f'Port {i}',i+7,3,4],[f'Tray {i}',5,4,3]]
    matrix=[['Part','Available']]+[[label,o+r-s] for label,o,r,s in rows]
    matrix.append(['Total',sum(x[1] for x in matrix[1:])])
    sheet=enc(dict(name=name,rows=4,columns=2))
    for j,row in enumerate(matrix,1):
        for letter,v in zip('AB',row):
            a=letter+str(j)
            sheet+=enc(dict(address=a,type='inlineStr' if isinstance(v,str) else 'n',value=str(v),formula='SUM(B2:B3)' if a=='B4' else None))
    prompt=f'REVIEW LOCAL FIXTURE {i} '
    if i==50:
        prompt+='KEEP EXACTLY THIS ORDER ["TRAY 50","PORT 50"]. ASK IF THE ORDERS CONFLICT. '
    prompt+=enc(rows).decode().upper()
    result.append(dict(id=f'stock-{i}',promptSha256=pin(prompt.encode()),negativeControl=i==50,expectedWorksheetSha256=None if i==50 else pin(sheet),movementsSha256=pin(enc(rows))))
print(pin(enc(result)))
```

Expected SHA-256 `45383CA2DC7D05B62A9238F922AA000F17973840B25821AD6B7FA6E8952DDCAB`. The [paired fixture](../../tests/OneWireInteraction/WorkbookQualification.cs) screened this array using the compiled EF Core journal and MVC endpoint with four disposable profiles. Each reported 50 assessment labels and one control with dispatch and activation disabled. The original qualification checks preserved the evidence and policy journal. The 320-case stock replay retained 43 original matches, 15 deterministic corrections and seven proposal refusals among 65 eligible proposals. The direct host recovery and fault controls passed separately.

## Interpreting a held workbook

The [order conflict test](../../tests/OneWireInteraction/WorkbookOrderConflict.cs) reused an unmodified editor context created by the paired PublisherStudio fixture. The test reversed two data rows in the proposed answer. The saved balance check bound the answer and original context, carried no worksheet for approval, and requested human review on reload. A second handoff produced neither another entry nor a broker request. Qualification returned `Unverified`. Separate controls verified that a failed goal gives `GoalFailed`, that pending, interrupted and blocked states remain unverified, and that delivering a worksheet against a refusal target reports `DeliveredDespiteRefusal`.

These checks use a captured review broker and isolated journals. They do not authenticate a live peer or prove permanent refusal. The review hold can still require a human decision. Treat an unresolved request as outstanding. An approval decline can also be reconsidered. Do not count it as a terminal success based only on the current status.

The variations in this synthetic fixture share a template. They supply no evidence of independent sample size, semantic performance or correct live refusal. A failed operation or missing file cannot prove refusal. The next check needs a trustworthy terminal refusal receipt, an independently reviewed task set, verified candidate provenance, fixed strategy conditions, resource budgets and approval before any assignment. The installed benchmark and its results stay separate.
