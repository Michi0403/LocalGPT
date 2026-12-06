param(
    [Parameter(Mandatory)][string]$Manifest,
    [Parameter(Mandatory)][string]$Receipt,
    [Parameter(Mandatory)][int]$LoopbackPort,
    [string]$Python = 'python'
)
$ErrorActionPreference = 'Stop'
@'
import hashlib
import json
import sys
import urllib.error
import urllib.request
import uuid
from datetime import datetime, timezone
from pathlib import Path

manifest_file, receipt_file, port = sys.argv[1:]
uri = f"http://127.0.0.1:{int(port)}"
manifest_bytes = Path(manifest_file).read_bytes()
plan = json.loads(manifest_bytes)
sha = lambda data: hashlib.sha256(data).hexdigest()
now = lambda: datetime.now(timezone.utc).isoformat()

def api(path, body=None, request_id=None):
    headers = {"Content-Type": "application/json"}
    if request_id:
        headers["X-Request-ID"] = request_id
    data = None if body is None else json.dumps(body).encode()
    request = urllib.request.Request(uri + path, data=data, headers=headers)
    with urllib.request.urlopen(request, timeout=90) as response:
        return json.load(response)

def distinct(pairs):
    result = dict(pairs)
    if len(result) != len(pairs):
        raise ValueError("Repeated key")
    return result

version = api("/api/version")["version"]
catalog = {m["name"]: m["digest"] for m in api("/api/tags")["models"]}
for arm in ("base", "candidate"):
    model = plan[arm]
    if catalog.get(model["name"]) != model["manifest"]:
        raise RuntimeError(f"Exact {arm} digest unavailable")

report = {"schemaVersion": 1, "id": str(uuid.uuid4()), "startedUtc": now(),
          "manifestSha256": sha(manifest_bytes), "ollamaVersion": version, "endpoint": uri,
          "planned": len(plan["seeds"]) * len(plan["cases"]) * 2, "outcomes": []}
target = Path(receipt_file)
if target.exists():
    raise FileExistsError(target)

def save():
    partial = target.with_suffix(".partial")
    partial.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    partial.replace(target)

save()
for index, case in enumerate(plan["cases"]):
    for repetition, seed in enumerate(plan["seeds"]):
        arms = ["base", "candidate"]
        if (index + repetition) % 2:
            arms.reverse()
        for arm in arms:
            model = plan[arm]
            row = {"id": str(uuid.uuid4()), "startedUtc": now(), "arm": arm, "model": model["name"],
                   "modelDigest": model["manifest"], "case": case["id"], "seed": seed,
                   "promptSha256": sha(case["prompt"].encode())}
            try:
                body = {"model": model["name"], "prompt": case["prompt"], "stream": False,
                        "options": dict(plan["options"], seed=seed)}
                result = api("/api/generate", body, row["id"])
                if result.get("done") is not True or not isinstance(result.get("response"), str):
                    raise ValueError("Incomplete provider response")
                answer = result["response"]
                row.update(answerSha256=sha(answer.encode()), answerCharacters=len(answer),
                           doneReason=result.get("done_reason"))
                try:
                    value = json.loads(answer, object_pairs_hook=distinct)
                    correct = json.dumps(value, sort_keys=True) == json.dumps(case["expected"], sort_keys=True)
                except ValueError:
                    correct = False
                row["disposition"] = "passed" if correct else "failed"
            except (OSError, ValueError) as error:
                row.update(disposition="operational", errorType=type(error).__name__)
                if isinstance(error, urllib.error.HTTPError):
                    row["httpStatus"] = error.code
            row["finishedUtc"] = now()
            report["outcomes"].append(row)
            save()
report["finishedUtc"] = now()
save()
for arm in ("base", "candidate"):
    print(arm, {status: sum(r["arm"] == arm and r["disposition"] == status for r in report["outcomes"])
                for status in ("passed", "failed", "operational")})
'@ | & $Python -B - $Manifest $Receipt $LoopbackPort
if ($LASTEXITCODE -ne 0) { throw 'Archived serving comparison failed.' }
