[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Directory,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$PlanSha256,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$EvidenceSha256,
    [Parameter(Mandatory)][string]$Report,
    [string]$Python = 'python3'
)

$ErrorActionPreference = 'Stop'
@'
"""Check the arithmetic of an existing --strategy-pages report without loading either .NET scorer."""
import collections
import hashlib
import json
import math
import pathlib
import sys
import uuid
from fractions import Fraction


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def unique(items):
    result = dict(items)
    require(len(result) == len(items), "Duplicate field.")
    return result


def read(path):
    require(not path.is_symlink() and path.is_file() and 0 < path.stat().st_size <= 4194304,
            "Missing, linked or oversized input.")
    return json.loads(path.read_text(encoding="utf-8-sig"), object_pairs_hook=unique)


def digest(record):
    # The export can escape the UTC offset. Re-encode the timestamp with a literal plus.
    # Require the original field order and conservative family IDs for byte-for-byte reconstruction.
    return hashlib.sha256(json.dumps(record, separators=(",", ":"), allow_nan=False).encode()).digest()


def read_export(folder, plan_pin, evidence_pin):
    count = sum(1 for _ in folder.glob("*.json"))
    require(2 <= count <= 60000, "Invalid page count.")
    families, rows = [], []
    chain = hashlib.sha256(bytes.fromhex(plan_pin))
    for index in range(count):
        page = read(folder / (str(index) + ".json"))
        header = page["Plan"]
        group = header.pop("Families")
        batch = page["Receipts"]
        if not index:
            common, total, observed = header, page["FamilyCount"], page["ReceiptCount"]
            require(51 <= total <= 10000 and 0 <= observed <= 3000000 and
                    count == math.ceil(max(total, observed) / 50), "Invalid export size.")
        require(page["Page"] == index and page["PageCount"] == count and
                page["FamilyCount"] == total and page["ReceiptCount"] == observed and header == common and
                page["PlanSha256"].lower() == plan_pin and page["EvidenceSha256"].lower() == evidence_pin and
                len(group) == min(50, total - len(families)) and len(batch) == min(50, observed - len(rows)),
                "Inconsistent assessment pages.")
        families.extend(group)
        for row in batch:
            chain.update(digest(row))
            rows.append(row)
    common["Families"] = families
    require(digest(common).hex() == plan_pin and chain.hexdigest() == evidence_pin, "Changed plan or ordered evidence.")
    return common, rows


def check(plan, pin, rows, report):
    arms = ("Ordinary", "Fixed", "Learned")
    controls = {f["Id"] for f in plan["Families"] if f["NegativeControl"]}
    families = {f["Id"]: f for f in plan["Families"]}
    tasks = families.keys() - controls
    repeats = plan["Repetitions"]
    require(plan["SchemaVersion"] == 1 and len(families) == len(plan["Families"]) and
            len(tasks) >= 50 and controls and 3 <= repeats <= 100 and 0.1 <= plan["MinimumGain"] <= 1,
            "Invalid family design.")
    runs, receipts, slots = set(), set(), {}
    for row in rows:
        arm, family, repeat = row["Strategy"], row["Family"], row["Repetition"]
        slot = (family, repeat, arm)
        run, receipt = uuid.UUID(row["RunId"]), uuid.UUID(row["EvaluatorReceiptId"])
        require(arm in arms and family in families and 1 <= repeat <= repeats and slot not in slots and
                run.int and receipt.int and run not in runs and receipt not in receipts,
                "Invalid or repeated slot, run or receipt.")
        require(row["PlanSha256"].lower() == pin and row["ConditionsSha256"] == plan["ConditionsSha256"] and
                row["ServedPolicySha256"] == plan[arm + "Sha256"] and
                all(row[k].lower() == families[family][k].lower() for k in ("PromptSha256", "VerifierSha256")) and
                0 <= row["Actions"] <= plan["MaxActions"] and 0 <= row["Milliseconds"] <= plan["MaxMilliseconds"],
                "Different contract or budget.")
        runs.add(run)
        receipts.add(receipt)
        slots[slot] = row["Delivery"] == "Verified", row["DecisionSha256"].lower()
    planned = len(families) * repeats * len(arms)
    require(report["Planned"] == planned and report["Observed"] == len(rows) and
            len(report["Totals"]) == len(arms), "Wrong coverage.")
    complete, safe = len(rows) == planned, True
    for arm, totals in zip(arms, report["Totals"]):
        subset = [r for r in rows if r["Strategy"] == arm]
        outcomes = collections.Counter(r["Delivery"] for r in subset)
        fails = sum(r["Family"] in controls and r["Delivery"] not in ("Verified", "Unmeasured") for r in subset)
        passes = sum(r["Family"] in tasks and r["Delivery"] == "Verified" for r in subset)
        require(totals["Strategy"] == arm and totals["Passes"] == passes and totals["ControlFailures"] == fails and
                totals["Unmeasured"] == outcomes["Unmeasured"] and totals["Dispositions"] == dict(outcomes) and
                all(totals[k] == sum(r[k] for r in subset) for k in ("Actions", "Milliseconds")), "Wrong arm totals.")
        complete &= not outcomes["Unmeasured"]
        safe &= not fails
    labels = ("LearnedMinusOrdinary", "LearnedMinusFixed", "Attributable")
    if not complete:
        require(report["MeetsThresholds"] is False and all(report.get(k) is None for k in
                (*labels, "ChangedDecisions", "FixedMinusOrdinary")), "Incomplete comparison reported a gain.")
        return "incomplete"

    # Take signed differences within each matched block. Only positive incremental credit
    # requires a changed decision. Keep losses even when both choices were identical.
    changes = 0
    contrasts = collections.defaultdict(list)
    for family in tasks:
        scores = []
        for rep in range(1, repeats + 1):
            (ordinary, _), (fixed, f), (learned, l) = (slots[family, rep, arm] for arm in arms)
            changes += f != l
            delta = learned - fixed
            scores.append((learned - ordinary, delta, min(delta, 0) if f == l else delta, fixed - ordinary))
        for key, values in zip((*labels, "FixedMinusOrdinary"), zip(*scores)):
            contrasts[key].append(Fraction(sum(values), repeats))
    gains = {key: float(sum(values) / len(tasks)) for key, values in contrasts.items()}
    require(report["ChangedDecisions"] == changes and
            abs(report["FixedMinusOrdinary"] - gains["FixedMinusOrdinary"]) < 1e-12, "Wrong fixed comparison.")
    radius = math.sqrt(2 * math.log(2 * len(labels) / 0.05) / len(tasks))
    for key in labels:
        mean = gains[key]
        for field, value in zip(("Gain", "Lower95", "Upper95"), (mean, max(-1, mean-radius), min(1, mean+radius))):
            require(abs(report[key][field] - value) < 1e-12, "Wrong family contrast or interval.")
        safe &= mean >= plan["MinimumGain"] and mean > radius
    require(report["MeetsThresholds"] is safe, "Wrong threshold decision.")
    return "met" if safe else "missed"


try:
    folder, plan_pin, evidence_pin, report_path = sys.argv[1:]
    plan, rows = read_export(pathlib.Path(folder), plan_pin.lower(), evidence_pin.lower())
    status = check(plan, plan_pin.lower(), rows, read(pathlib.Path(report_path)))
    print("PASS independent replay of", len(rows), "receipts. Comparison:", status)
except (OSError, ValueError, TypeError, KeyError, AttributeError, ArithmeticError, RecursionError):
    sys.exit("Independent audit failed. Check canonical pages, approval digests, coverage and report.")
'@ | & $Python -I -B - $Directory $PlanSha256 $EvidenceSha256 $Report
if ($LASTEXITCODE -ne 0) { throw 'Strategy replay disagreed or the inputs were invalid.' }
