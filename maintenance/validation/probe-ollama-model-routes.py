"""Read-only inventory and non-executing Ollama qualification for installed QA."""
import argparse
import base64
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
import math
from pathlib import Path
import re
import socket
import time
from urllib.error import HTTPError, URLError
from urllib.request import ProxyHandler, Request, build_opener

HOSTS = {
    "rtx3060": ("127.0.0.1", 10),
    "rx9070xt": ("192.168.178.68", 14),
    "steam-deck": ("192.168.178.74", 5),
    "m1max": ("192.168.178.81", 20),
    "macbook-neo": ("192.168.178.77", 4),
}
OPENER = build_opener(ProxyHandler({}))
TOOLS = {
    "codegen.capabilities": ("List the supported code generation targets and output types.", {}),
    "initial.setup.status": ("Read the initial setup status in compact mode.", {"compact": True}),
    "toolchain.installation.list": ("List installed toolchains and SDKs.", {}),
    "chat.upload_workspace_file": ("Read 197 characters starting at offset 31 from the uploaded file "
                                  "original/qa-weather-042.txt.",
                                  {"relativePath": "original/qa-weather-042.txt",
                                   "maxCharacters": 197, "offsetCharacters": 31}),
}
POSITIVE = "the red apple is crisp"
NEGATIVE = "the database schema lists four tables"
QUERY = "describe a crisp red apple"


def request(origin, route, payload=None, timeout=15):
    body = None if payload is None else json.dumps(payload).encode()
    req = Request(origin + route, data=body, headers={"Content-Type": "application/json"})
    with OPENER.open(req, timeout=timeout) as response:
        return json.load(response)


def error_code(error):
    if isinstance(error, HTTPError):
        body = error.read(2048).decode(errors="replace").lower()
        if "does not support tools" in body:
            return f"http_{error.code}_no_tools"
        if "memory" in body:
            return f"http_{error.code}_memory"
        return f"http_{error.code}"
    if isinstance(error, (socket.timeout, TimeoutError)):
        return "timeout"
    if isinstance(error, URLError):
        return "timeout" if isinstance(error.reason, TimeoutError) else "connection_error"
    return type(error).__name__


def alias(name):
    return re.sub(r"[^\w]", "_", name)


def same_json(actual, expected):
    return json.dumps(actual, sort_keys=True) == json.dumps(expected, sort_keys=True)


def cosine(first, second):
    numerator = sum(x * y for x, y in zip(first, second, strict=True))
    denominator = math.sqrt(sum(x * x for x in first) * sum(y * y for y in second))
    return numerator / denominator


def chat_payload(tag, task, loaded=False, tools=None, image=None, thinking=False, tokens=128):
    message = {"role": "user", "content": task}
    if image:
        message["images"] = [image]
    payload = {"model": tag, "messages": [message], "stream": False,
               "options": {"seed": 42, "temperature": 0, "num_ctx": 2048,
                           "num_predict": tokens}}
    if not loaded:
        payload["keep_alive"] = "15s"
    if thinking:
        payload["think"] = False
    if tools:
        payload["tools"] = tools
    return payload


def fallback(message):
    text = message.get("content", "").strip()
    match = re.fullmatch(r"<localgpt-dx-call>\s*(.*?)\s*</localgpt-dx-call>", text, re.S)
    if not match:
        return []
    value = json.loads(match[1])
    return [{"function": {"name": value.get("functionName"),
                          "arguments": value.get("parameters")}}]


def qualify_tool(origin, row, name, tools, loaded, timeout):
    task, expected = TOOLS[name]
    description = tools[name]
    native = [{"type": "function", "function": {"name": alias(key),
               "description": definition["purpose"], "parameters": definition["schema"]}}
              for key, definition in tools.items()]
    use_native = "tools" in row["caps"]
    result = {}
    if use_native:
        result = try_tool(origin, row, task, name, expected, loaded, timeout, native=native)
        if result["status"] == "pass":
            return {"tool_native": result}
    else:
        result = {"status": "not_advertised"}

    directory = json.dumps({key: {"purpose": definition["purpose"], "parameters": definition["schema"]}
                            for key, definition in tools.items()}, ensure_ascii=False)
    prompt = (f"Use the directory to select one function. Return exactly "
              f'<localgpt-dx-call>{{"functionName":"exact.name","parameters":{{}}}}</localgpt-dx-call> '
              f"with the actual arguments. No prose. Directory: {directory}\nTask: {task}")
    return {"tool_native": result, "tool_text":
            try_tool(origin, row, prompt, name, expected, loaded, timeout)}


def try_tool(origin, row, task, name, expected, loaded, timeout, native=None):
    started = time.monotonic()
    mode = "native" if native else "text"
    try:
        payload = chat_payload(row["tag"], task, loaded, tools=native,
                               thinking="thinking" in row["caps"], tokens=192)
        response = request(origin, "/api/chat", payload, timeout)
        message = response.get("message", {})
        calls = message.get("tool_calls", []) if native else fallback(message)
        if len(calls) != 1:
            status = "missing_call" if not calls else "multiple_calls"
        else:
            function = calls[0]["function"]
            arguments = function.get("arguments")
            if isinstance(arguments, str):
                arguments = json.loads(arguments)
            name_matches = function.get("name") == (alias(name) if native else name)
            status = ("wrong_function" if not name_matches else
                      "pass" if same_json(arguments, expected) else "wrong_arguments")
        return {"mode": mode, "status": status, "seconds": round(time.monotonic() - started, 3),
                "done_reason": response.get("done_reason")}
    except (HTTPError, URLError, TimeoutError, ValueError, KeyError, TypeError) as error:
        return {"mode": mode, "status": error_code(error), "seconds": round(time.monotonic() - started, 3)}


def invoke_probe(origin, row, role, loaded, timeout, image=None):
    started = time.monotonic()
    try:
        if role == "embedding":
            payload = {"model": row["tag"], "input": [QUERY, POSITIVE, NEGATIVE]}
            if not loaded:
                payload["keep_alive"] = "15s"
            response = request(origin, "/api/embed", payload, timeout)
            vectors = response["embeddings"]
            valid = len(vectors) == 3 and all(
                vector and all(math.isfinite(value) for value in vector) for vector in vectors)
            passed = valid and cosine(vectors[0], vectors[1]) > cosine(vectors[0], vectors[2])
        else:
            task, expected = {
                "completion": ("What is 17 plus 25? Reply with exactly the digits, no other characters.", "42"),
                "vision": ("Read the large letters and digits in this picture. "
                           "Reply with only those characters.", "QA42"),
                "translation": ("Translate exactly this German sentence into English and output nothing "
                                "else: Der Himmel ist blau.", "the sky is blue."),
            }[role]
            payload = chat_payload(row["tag"], task, loaded, image=image,
                                   thinking="thinking" in row["caps"], tokens=96)
            response = request(origin, "/api/chat", payload, timeout)
            actual = response.get("message", {}).get("content", "").strip()
            passed = actual.casefold() == expected.casefold()
        return {"status": "pass" if passed else "rubric_mismatch",
                "seconds": round(time.monotonic() - started, 3),
                "done_reason": response.get("done_reason")}
    except (HTTPError, URLError, TimeoutError, ValueError, KeyError, ZeroDivisionError) as error:
        return {"status": error_code(error), "seconds": round(time.monotonic() - started, 3)}


def inventory(host, origin):
    models = request(origin, "/api/tags", timeout=6)["models"]
    rows = []
    for model in models:
        row = {"host": host, "tag": model["name"], "digest": model.get("digest"),
               "size_bytes": model["size"], "family": model.get("details", {}).get("family"),
               "parameter_size": model.get("details", {}).get("parameter_size"), "caps": []}
        try:
            metadata = request(origin, "/api/show", {"model": row["tag"]}, timeout=8)
            row["caps"] = metadata.get("capabilities", [])
            row["architecture"] = metadata.get("model_info", {}).get("general.architecture")
        except (HTTPError, URLError, TimeoutError, ValueError) as error:
            row["metadata_error"] = error_code(error)
        rows.append(row)
    return rows


def tool_catalog(origin, output):
    descriptors = request(origin, "/api/dxai/functions")
    active = {}
    catalog = []
    for function in descriptors:
        name = function["name"]
        schema = json.loads(function.get("parameterSchemaJson") or "{}")
        catalog.append({"name": name, "alias": alias(name), "schema_type": schema.get("type"),
                        "required_count": len(schema.get("required", [])),
                        "schema_sha256": hashlib.sha256(json.dumps(schema, sort_keys=True).encode()).hexdigest(),
                        **{key: function[key] for key in ("availableToAi", "isReadOnly", "isCoordinationOnly",
                           "supportsAutomaticInvocation", "requiresHumanConfirmation")}})
        if name in TOOLS and function["availableToAi"] and function["isReadOnly"] and \
                function["supportsAutomaticInvocation"] and not function["requiresHumanConfirmation"]:
            expected = TOOLS[name][1]
            properties = schema.get("properties", {})
            if set(schema.get("required", [])) <= set(expected) <= set(properties):
                active[name] = {"purpose": function["purpose"], "schema": schema}
    (output / "dx-inventory.json").write_text(json.dumps(catalog, indent=2), encoding="utf-8")
    return active


def run_host(host, settings, args, tools):
    address, max_gib = settings
    origin = f"http://{address}:11434"
    base = args.output / host
    try:
        rows = inventory(host, origin)
    except (HTTPError, URLError, TimeoutError, ValueError) as error:
        base.with_suffix(".inventory.json").write_text(json.dumps({"host": host, "status": error_code(error)}))
        print(host, error_code(error), flush=True)
        return
    base.with_suffix(".inventory.json").write_text(json.dumps(rows, indent=2), encoding="utf-8")
    print(host, len(rows), "inventoried", flush=True)
    if args.inventory_only:
        return

    loaded = {model["name"] for model in request(origin, "/api/ps", timeout=8)["models"]}
    image = base64.b64encode(args.image.read_bytes()).decode() if args.image else None
    existing = base.with_suffix(".jsonl")
    completed = set()
    if existing.exists():
        completed = {(row["tag"], row["digest"]) for row in map(json.loads, existing.read_text().splitlines())}

    ordered = sorted(rows, key=lambda row: (row["tag"] not in loaded, row["size_bytes"], row["tag"]))
    with existing.open("a", encoding="utf-8", buffering=1) as receipt:
        for index, row in enumerate(ordered):
            if (row["tag"], row["digest"]) in completed:
                continue
            if row["size_bytes"] > max_gib * 1024**3:
                row["disposition"] = "above_qa_size_budget"
            elif not row["caps"]:
                row["disposition"] = "capability_unknown"
            else:
                probes = [role for role in ("completion", "embedding") if role in row["caps"]]
                if image and "vision" in row["caps"]:
                    probes.append("vision")
                if "translate" in row["tag"].casefold() and "completion" in row["caps"]:
                    probes.append("translation")
                warm = row["tag"] in loaded
                row["probes"] = {role: invoke_probe(origin, row, role, warm, args.timeout,
                                 image if role == "vision" else None) for role in probes}
                if "completion" in row["caps"] and tools and row["probes"]["completion"]["status"] not in {
                        "timeout", "connection_error", "http_500_memory"}:
                    keys = sorted(tools)
                    row["tool_case"] = keys[index % len(keys)]
                    row["probes"].update(qualify_tool(origin, row, row["tool_case"], tools, warm, args.timeout))
                row["disposition"] = "probed" if row["probes"] else "no_matching_probe"
            receipt.write(json.dumps(row) + "\n")
    print(host, "finished", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--installed-origin", default="http://127.0.0.1:5000")
    parser.add_argument("--hosts", choices=HOSTS, nargs="+", default=list(HOSTS))
    parser.add_argument("--timeout", type=int, default=75)
    parser.add_argument("--inventory-only", action="store_true")
    parser.add_argument("--image", type=Path, help="PNG whose only text reads QA42")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    tools = tool_catalog(args.installed_origin, args.output)
    print("Non-executing tool cases:", ", ".join(sorted(tools)), flush=True)
    with ThreadPoolExecutor(max_workers=len(args.hosts)) as pool:
        jobs = [pool.submit(run_host, host, HOSTS[host], args, tools) for host in args.hosts]
        for job in jobs:
            job.result()


if __name__ == "__main__":
    main()
