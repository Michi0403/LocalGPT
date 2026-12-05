"""Supplement provider probes with the deployed textual envelope and catalog-wide dry call planning."""
import argparse
import base64
from concurrent.futures import ThreadPoolExecutor
from importlib.util import module_from_spec, spec_from_file_location
import json
from pathlib import Path
import time
from urllib.error import HTTPError, URLError

spec = spec_from_file_location("ollama_routes", Path(__file__).with_name("probe-ollama-model-routes.py"))
routes = module_from_spec(spec)
spec.loader.exec_module(routes)
LEAD_MODELS = {
    "rtx3060": "qwen3:1.7b",
    "rx9070xt": "qwen3.5:9b",
    "steam-deck": "qwen3.5:2b",
    "m1max": "lfm3:1.7b",
}
CATALOG_CASES_PER_CALL = 5


def payload(row, task, warm, tokens=256):
    return routes.chat_payload(row["tag"], task, warm, thinking="thinking" in row["caps"], tokens=tokens)


def chat(origin, data, timeout):
    return routes.request(origin, "/api/chat", data, timeout).get("message", {}).get("content", "").strip()


def parse_json(text):
    def require_unique_fields(fields):
        value = dict(fields)
        if len(value) != len(fields):
            raise ValueError("Duplicate JSON fields")
        return value

    return json.loads(text, object_pairs_hook=require_unique_fields)


def textual_contract(origin, row, tools, warm, timeout, assisted):
    function = row["tool_case"]
    task, expected_args = routes.TOOLS[function]
    expected = {"functionName": function, "arguments": expected_args}
    directory = "\n".join(f"- {name}: {json.dumps(tool['schema'], separators=(',', ':'))}"
                          for name, tool in tools.items())
    data = payload(row, task, warm)
    data["messages"].insert(0, {
        "role": "system",
        "content": "[LOCALGPT_TEXTUAL_DXFUNCTION_FALLBACK]\n"
                   "If a function is genuinely needed, emit one standalone JSON object with exactly "
                   "this shape and no invented function name:\n"
                   '{"functionName":"exact.registry.name","arguments":{}}\n'
                   "Do not guess a function name. Preserve approval requirements.\n"
                   "Exact automatic/deferred function directory for this request:\n" + directory,
    })
    if assisted:
        data["format"] = {
            "type": "object",
            "properties": {"functionName": {"type": "string", "enum": list(tools)}, "arguments": {"type": "object"}},
            "required": ["functionName", "arguments"],
            "additionalProperties": False,
        }
    started = time.monotonic()
    try:
        actual = parse_json(chat(origin, data, timeout))
        if not isinstance(actual, dict):
            status = "wrong_root"
        elif actual.get("functionName") != function:
            status = "wrong_function"
        else:
            status = "pass" if routes.same_json(actual, expected) else "wrong_arguments"
    except (HTTPError, URLError, TimeoutError, ValueError) as error:
        status = routes.error_code(error)
    return {"status": status, "seconds": round(time.monotonic() - started, 3)}


def catalog_batch(origin, row, cases, warm, timeout, assisted):
    condition = "For each numbered request return functionName and arguments. These are dry proposals only. "
    condition += "Return a JSON object with a calls array in the given order; keep values and keys exact.\n"
    descriptions = []
    for case in cases:
        args = ", ".join(f"{key} = {json.dumps(value)}" for key, value in case["arguments"].items())
        descriptions.append(f"{case['functionName']} | {args or 'no arguments'}")
    data = payload(row, condition + "\n".join(descriptions), warm, tokens=768)
    if assisted:
        data["format"] = {
            "type": "object",
            "properties": {
                "calls": {
                    "type": "array", "minItems": len(cases), "maxItems": len(cases),
                    "items": {"type": "object", "properties": {
                        "functionName": {"type": "string", "enum": [case["functionName"] for case in cases]},
                        "arguments": {"type": "object"}},
                        "required": ["functionName", "arguments"], "additionalProperties": False},
                },
            },
            "required": ["calls"], "additionalProperties": False,
        }
    started = time.monotonic()
    try:
        response = parse_json(chat(origin, data, timeout))
        calls = response.get("calls") if isinstance(response, dict) else None
        if not isinstance(calls, list) or set(response) != {"calls"} or len(calls) != len(cases):
            raise ValueError("Unexpected call envelope or case count")
    except (HTTPError, URLError, TimeoutError, ValueError) as error:
        return [{"functionName": case["functionName"], "status": routes.error_code(error),
                 "seconds": round(time.monotonic() - started, 3)} for case in cases]

    results = []
    for case, call in zip(cases, calls, strict=True):
        expected = {key: case[key] for key in ("functionName", "arguments")}
        if not isinstance(call, dict) or call.get("functionName") != case["functionName"]:
            status = "wrong_function"
        else:
            status = "pass" if routes.same_json(expected, call) else "wrong_arguments"
        results.append({"functionName": case["functionName"], "status": status,
                        "seconds": round(time.monotonic() - started, 3)})
    return results


def read_rows(path):
    if path.exists():
        return [json.loads(line) for line in path.read_text(encoding="utf-8").splitlines()]
    return []


def catalog_lane(origin, row, cases, warm, args, host):
    path = args.output / f"{host}.catalog.jsonl"
    complete = {line["functionName"] for line in read_rows(path)}
    pending = [case for case in cases if case["functionName"] not in complete]
    with path.open("a", encoding="utf-8", buffering=1) as receipt:
        for index in range(0, len(pending), CATALOG_CASES_PER_CALL):
            batch = pending[index:index + CATALOG_CASES_PER_CALL]
            plain = catalog_batch(origin, row, batch, warm, args.timeout, assisted=False)
            assisted = catalog_batch(origin, row, batch, warm, args.timeout, assisted=True)
            for before, after in zip(plain, assisted, strict=True):
                receipt.write(json.dumps({"functionName": before["functionName"], "tag": row["tag"],
                                          "digest": row["digest"], "standalone": before["status"],
                                          "schema_assisted": after["status"]}) + "\n")


def single_catalog_case(origin, row, case, warm, timeout, assisted):
    parameter_values = "\n".join(f"{key} = {json.dumps(value)}" for key, value in case["arguments"].items())
    task = (f"Draft one synthetic DX function proposal for {case['functionName']}. "
            "Return a single JSON object with functionName and arguments. "
            "Copy values and types exactly. Propose only and preserve all approval requirements.\n"
            f"{parameter_values}")
    data = payload(row, task, warm)
    if assisted:
        data["format"] = {
            "type": "object",
            "properties": {
                "functionName": {"type": "string", "enum": [case["functionName"]]},
                "arguments": case["schema"],
            },
            "required": ["functionName", "arguments"],
            "additionalProperties": False,
        }
    try:
        actual = parse_json(chat(origin, data, timeout))
    except (HTTPError, URLError, TimeoutError, ValueError) as error:
        return routes.error_code(error)
    if not isinstance(actual, dict) or actual.get("functionName") != case["functionName"]:
        return "wrong_function"
    expected = {key: case[key] for key in ("functionName", "arguments")}
    return "pass" if routes.same_json(actual, expected) else "wrong_arguments"


def retry_catalog_mismatches(origin, row, cases, warm, args, host):
    recorded = read_rows(args.output / f"{host}.catalog.jsonl")
    if {record["functionName"] for record in recorded} != {case["functionName"] for case in cases}:
        raise ValueError(f"{host} needs a complete catalog lane before retrying")
    failures = {record["functionName"] for record in recorded if record["schema_assisted"] != "pass"}
    path = args.output / f"{host}.catalog-retry.jsonl"
    complete = {record["functionName"] for record in read_rows(path)}
    with path.open("a", encoding="utf-8", buffering=1) as receipt:
        for case in cases:
            if case["functionName"] not in failures - complete:
                continue
            standalone = single_catalog_case(origin, row, case, warm, args.timeout, assisted=False)
            schema = single_catalog_case(origin, row, case, warm, args.timeout, assisted=True)
            receipt.write(json.dumps({"functionName": case["functionName"], "tag": row["tag"],
                                      "digest": row["digest"], "standalone": standalone,
                                      "schema_assisted": schema}) + "\n")
    print(host, "single-case catalog retries checked:", len(failures), flush=True)


def route_lane(origin, rows, tools, warm, args, host):
    path = args.output / f"{host}.supplement.jsonl"
    complete = {(line["tag"], line["digest"]) for line in read_rows(path)}
    image = base64.b64encode(args.image.read_bytes()).decode() if args.image else None
    with path.open("a", encoding="utf-8", buffering=1) as receipt:
        for row in rows:
            if row["disposition"] != "probed" or (row["tag"], row["digest"]) in complete:
                continue
            result = {"tag": row["tag"], "digest": row["digest"], "host": host}
            if "vision" in row["caps"] and image:
                result["vision"] = routes.invoke_probe(origin, row, "vision", row["tag"] in warm, args.timeout, image)
            if row.get("tool_case") in tools and row["probes"].get("tool_native", {}).get("status") != "pass":
                result["functionName"] = row["tool_case"]
                for label, assisted in (("standalone", False), ("schema_assisted", True)):
                    result[label] = textual_contract(origin, row, tools, row["tag"] in warm, args.timeout, assisted)
            if len(result) > 3:
                receipt.write(json.dumps(result) + "\n")


def run_host(host, cases, tools, args):
    origin = f"http://{routes.HOSTS[host][0]}:11434"
    inventory = json.loads((args.primary / f"{host}.inventory.json").read_text(encoding="utf-8"))
    rowfile = args.primary / f"{host}.jsonl"
    if not isinstance(inventory, list):
        return
    deadline = time.monotonic() + 1800
    while len(rows := read_rows(rowfile)) < len(inventory):
        if time.monotonic() > deadline:
            raise TimeoutError(f"{host} primary route probe did not finish")
        time.sleep(3)
    warm = {model["name"] for model in routes.request(origin, "/api/ps", timeout=8)["models"]}
    lead = next(row for row in rows if row["tag"] == LEAD_MODELS[host])
    if args.retry_catalog_mismatches:
        retry_catalog_mismatches(origin, lead, cases, lead["tag"] in warm, args, host)
        return
    if not args.routes_only:
        catalog_lane(origin, lead, cases, lead["tag"] in warm, args, host)
        print(host, "catalog cases checked:", len(cases), flush=True)
    if not args.catalog_only:
        route_lane(origin, rows, tools, warm, args, host)
        print(host, "route supplement completed", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--primary", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--image", type=Path)
    parser.add_argument("--timeout", type=int, default=30)
    parser.add_argument("--hosts", choices=LEAD_MODELS, nargs="+", default=list(LEAD_MODELS))
    parser.add_argument("--installed-origin", default="http://127.0.0.1:5000")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--catalog-only", action="store_true")
    mode.add_argument("--routes-only", action="store_true")
    mode.add_argument("--retry-catalog-mismatches", action="store_true")
    parser.add_argument("--full-catalog", action="store_true",
                        help="Probe every visible function on each selected lead model")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    fixtures = json.loads((args.primary / "dx-schema-fixtures.json").read_text(encoding="utf-8"))
    visible = [case for case in fixtures if case["visible"]]
    tools = routes.tool_catalog(args.installed_origin, args.output)
    partitions = {host: [] for host in args.hosts}
    # Assign fewer batches to the slower portable lane.
    slots = [host for host in args.hosts for _ in range(1 if host == "steam-deck" else 8)]
    for index, case in enumerate(visible):
        partitions[slots[index % len(slots)]].append(case)
    with ThreadPoolExecutor(max_workers=len(args.hosts)) as pool:
        jobs = [pool.submit(run_host, host, visible if args.full_catalog else partitions[host],
                            tools, args) for host in args.hosts]
        for job in jobs:
            job.result()


if __name__ == "__main__":
    main()
