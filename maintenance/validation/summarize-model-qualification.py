"""Summarize probe dispositions and score exact matches without copying model completions."""
import argparse
from collections import Counter
import csv
import json
from pathlib import Path


def read_lines(path):
    if not path.exists():
        return []
    return [json.loads(line) for line in path.read_text(encoding="utf-8").splitlines()]


def status(row, field):
    return row.get(field, {}).get("status", "")


def summarize(root):
    hosts = {}
    matrix = []
    catalog = []
    for path in sorted(root.glob("*.inventory.json")):
        host = path.name.removesuffix(".inventory.json")
        inventory = json.loads(path.read_text(encoding="utf-8"))
        if not isinstance(inventory, list):
            hosts[host] = {"unavailable": inventory}
            continue
        primary = read_lines(root / f"{host}.jsonl")
        extra = {(row["tag"], row["digest"]): row for row in
                 read_lines(root / "supplement" / f"{host}.supplement.jsonl")}
        hosts[host] = {"inventory": len(inventory), "recorded": len(primary),
                       "dispositions": Counter(row["disposition"] for row in primary)}
        for row in primary:
            more = extra.get((row["tag"], row["digest"]), {})
            probe = row.get("probes", {})
            matrix.append({
                "host": host, "tag": row["tag"], "digest": row["digest"],
                "family": row["family"], "capabilities": " ".join(row["caps"]),
                "disposition": row["disposition"], "function": row.get("tool_case", ""),
                "completion": status(probe, "completion"), "embedding": status(probe, "embedding"),
                "translation": status(probe, "translation"), "vision": status(more, "vision"),
                "native": status(probe, "tool_native"), "tagged_json": status(probe, "tool_text"),
                "textual_dx": status(more, "standalone"), "textual_dx_schema": status(more, "schema_assisted"),
            })
        for row in read_lines(root / "supplement" / f"{host}.catalog.jsonl"):
            catalog.append({"host": host, **row})
    return hosts, matrix, catalog


def write_rows(path, rows):
    if rows:
        with path.open("w", encoding="utf-8", newline="") as file:
            writer = csv.DictWriter(file, fieldnames=list(rows[0]))
            writer.writeheader()
            writer.writerows(rows)


def catalog_counts(rows):
    return {
        "proposals": len(rows),
        "unique_functions": len({row["functionName"] for row in rows}),
        "standalone": Counter(row["standalone"] for row in rows),
        "schema_assisted": Counter(row["schema_assisted"] for row in rows),
        "exact_in_either_mode": sum("pass" in (row["standalone"], row["schema_assisted"]) for row in rows),
    }


def exact_catalog_functions(*lanes):
    return {row["functionName"] for rows in lanes for row in rows
            if "pass" in (row["standalone"], row["schema_assisted"])}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    root = parser.parse_args().root
    hosts, matrix, catalog = summarize(root)
    fields = ("completion", "embedding", "translation", "vision", "native", "tagged_json",
              "textual_dx", "textual_dx_schema")
    statuses = {field: Counter(row[field] for row in matrix if row[field]) for field in fields}
    proposal_fields = ("native", "tagged_json", "textual_dx", "textual_dx_schema")
    tried = sum(any(row[field] and row[field] != "not_advertised"
                   for field in proposal_fields) for row in matrix)
    passed = sum(any(row[field] == "pass" for field in proposal_fields) for row in matrix)
    full_catalog = read_lines(root / "rtx-full-catalog" / "rtx3060.catalog.jsonl")
    retries = read_lines(root / "rtx-full-catalog" / "rtx3060.catalog-retry.jsonl")
    lead_catalogs = {}
    for path in sorted((root / "lead-full-catalog").glob("*/*.catalog.jsonl")):
        rows = read_lines(path)
        if rows:
            host = path.parent.name
            retests = read_lines(path.with_name(f"{host}.catalog-retry.jsonl"))
            lead_catalogs[host] = {"tag": rows[0]["tag"], **catalog_counts(rows),
                                   "retry": catalog_counts(retests),
                                   "exact_functions_after_retries": len(exact_catalog_functions(rows, retests))}
            write_rows(root / f"{host}-full-catalog-scorecard.csv", rows)
    cross_model = root / "rtx-full-catalog" / "exact-invoke-cross-model.json"
    report = {"hosts": hosts, "probe_statuses": statuses, "tool_routes_tried": tried,
              "tool_routes_exact_in_any_mode": passed, "partitioned_catalog": catalog_counts(catalog),
              "rtx_full_catalog": catalog_counts(full_catalog), "rtx_catalog_retries": catalog_counts(retries),
              "rtx_exact_functions_after_retries": len(exact_catalog_functions(full_catalog, retries)),
              "lead_catalogs": lead_catalogs}
    if cross_model.exists():
        report["exact_invoke_cross_model"] = json.loads(cross_model.read_text(encoding="utf-8"))
    write_rows(root / "model-route-scorecard.csv", matrix)
    write_rows(root / "dx-proposal-scorecard.csv", catalog)
    write_rows(root / "rtx-full-catalog-scorecard.csv", full_catalog)
    output = json.dumps(report, indent=2)
    (root / "matrix-summary.json").write_text(output + "\n", encoding="utf-8")
    print(output)


if __name__ == "__main__":
    main()
