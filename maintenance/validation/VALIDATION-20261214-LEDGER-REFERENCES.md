# Independent worksheet references for the two stock calibration cases

On December 14, 2026 the read-only [balance replay](VALIDATION-20261214-ACORN-BALANCE-REPLAY.md) was repeated against the 8.7.5 assembly. These are exposed calibration cases. The new references were derived after the original benchmark and before checking any proposals during this replay. They cannot establish advance registration, a successful live delivery or a gained capability.

## What was compared

The [reference builder](../../tests/NutsCaseAccounting/StockWorksheetReference.cs) receives the independently transcribed ledger. It constructs the expected worksheet digest from the name, bounds, ordered header and item labels, integer closing balances, total label, SUM range and calculated total. It computes the digest before considering a model answer. It passes only the movement rows to the balance check.

The [replay](../../tests/NutsCaseAccounting/StockBalanceReplay.cs) measures the proposed cells using the compiled workbook policy and compares the resulting digest with the ledger reference. It repeats that check on each accepted, possibly corrected worksheet. A disagreement with the independent field-by-field diagnosis stops the test. The original source files and scores remain unchanged.

| Stage | Compared | Equal to reference | Differ from reference |
| --- | ---: | ---: | ---: |
| Eligible original proposals | 65 | 43 | 22 |
| Accepted after review | 58 | 58 | 0 |

All 123 comparisons agreed with the independent diagnosis. Fifteen arithmetic corrections account for the difference between 43 and 58. Seven proposals were refused and supply no post-review worksheet. The other 255 planned cases lacked an eligible typed proposal. The 123 comparisons reuse the same 65 inputs across just two known tasks.

## Reproduction

Use the [pinned replay command](VALIDATION-20261214-ACORN-BALANCE-REPLAY.md#reproduction) with the rebuilt `NutsCaseAccounting` test executable. The reference line should report the ordered SHA-256 `9ED17363DC2E3DA5A90BF89AFF0C303EBC7DB0180650D70A1E6CB2A4CF489243`. Two fresh processes gave identical output, and a separate checksum of all input files and the normal replay output remained unchanged. The checks rejected a wrong ledger, plan or scenario and a plan without a completed report. Synthetic controls exercised integer overflow beyond 32 bits, different rows with the same total, a wrong range with the same cached total and changes to the ledger after reference creation.

The following separate Python calculation reproduced the ordered reference from the ASCII fixture without calling LocalGPT or reading a proposal. Run from the repository root. This is specific to the two fixture sheets and their simple ASCII labels.

```python
import hashlib
import json
from pathlib import Path


def encode(value):
    return json.dumps(value, separators=(",", ":"), ensure_ascii=True).encode()


def digest(data):
    return hashlib.sha256(data).hexdigest().upper()


def worksheet(sheet):
    items = sheet["items"]
    closing = [item["opening"] + item["received"] - item["issued"] for item in items]
    rows = [sheet["headers"]]
    rows.extend([item["item"], balance] for item, balance in zip(items, closing))
    rows.append([sheet["totalLabel"], sum(closing)])
    parts = [encode(dict(name=sheet["sheetName"], rows=len(rows), columns=2))]
    for number, row in enumerate(rows, 1):
        for column, value in zip("AB", row):
            total = column == "B" and number == len(rows)
            parts.append(encode(dict(
                address=f"{column}{number}",
                type="n" if isinstance(value, int) else "inlineStr",
                value=str(value),
                formula=f"SUM(B2:B{len(rows) - 1})" if total else None,
            )))
    return digest(b"".join(parts))


source = Path("tests/NutsCaseAccounting/StockLedger.json").read_bytes()
assert digest(source) == "E9959E4A81295A3B9FD74A1F4F6A81257AA0874B6351EFCBCA47C7FF24BA4BB1"
pins = [worksheet(sheet) for sheet in json.loads(source)["cases"]]
print(digest(encode(pins)))
```

For prospective work, establish the expected output independently of the model, pin the verifier and task contract before assignment, and handle refusal controls separately. A rejected balance proposal alone cannot establish that the overall application correctly refused the request.
