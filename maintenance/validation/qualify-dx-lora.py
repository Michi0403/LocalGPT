"""Synthetic LoRA comparisons for read-only DX tasks and catalog-wide drafting."""
import argparse
import hashlib
from itertools import permutations
import json
from pathlib import Path
import random
import re
import time

TOOLS = [
    "initial.setup.status(compact: boolean)",
    "toolchain.installation.list()",
    "codegen.capabilities()",
    "chat.upload_workspace_file(relativePath: string, maxCharacters: integer, offsetCharacters: integer)",
]
NAMES = [tool.split("(")[0] for tool in TOOLS]
SHORT_DX_SYSTEM = (
    "LocalGPT still supports policy-checked DXFunctions through textual call recovery. "
    "If a function is genuinely needed, emit one standalone JSON object with exactly this shape "
    'and no invented function name: {"functionName":"exact.registry.name","arguments":{}}. '
    "Exact automatic/deferred function directory for this request:\n- " + "\n- ".join(TOOLS)
)
DEPLOYED_DX_SYSTEM = (
    "[LOCALGPT_TEXTUAL_DXFUNCTION_FALLBACK]\n"
    "LocalGPT still supports policy-checked DXFunctions through textual call recovery.\n"
    "If a function is genuinely needed, emit one standalone JSON object with exactly this shape "
    'and no invented function name:\n{"functionName":"exact.registry.name","arguments":{}}\n'
    "Do not guess a function name. Preserve approval requirements.\n"
    "Exact automatic/deferred function directory for this request:\n- " + "\n- ".join(TOOLS)
)
BENCHMARK_SYSTEM = (
    "You are the Provider-qualified Benchmark Subject for a bounded LocalGPT measurement. "
    "Do not call tools. Return the final answer in the requested format."
)
BENCHMARK_SUFFIX = "\n\nReturn one JSON object without Markdown or surrounding prose."
TRAIN_PATTERNS = [
    ("Show the {view} initial setup summary.", "Use the {view} setup progress report."),
    ("List the installed runtimes and SDKs.", "Which toolchain installations are present?"),
    ("List the supported code generation targets and output types.", "What can the code generator produce?"),
    ("Read {size} characters starting at offset {offset} in uploaded original/{file}.txt.",
     "For the upload original/{file}.txt, show at most {size} characters after skipping {offset}."),
]
DEV_PATTERNS = [
    "Display setup status, {view} view.",
    "Inventory the installed toolchains and SDKs.",
    "Show the output capabilities of code generation.",
    "Take {size} characters at character offset {offset} in the uploaded original/{file}.txt.",
]
TEST_PATTERNS = [
    ("Give me setup progress using the {view} view.", "Report first-run setup state in {view} form."),
    ("Which installed compilers and SDKs are known to the toolchain registry?",
     "Inventory the language runtimes already installed."),
    ("Which targets does this code generation feature support?",
     "Describe the available formats and project kinds for generating code."),
    ("From original/{file}.txt in my uploads, fetch {size} characters beginning at offset {offset}.",
     "Skip {offset} characters, then take {size} from my upload original/{file}.txt."),
]
EXPANDED_PATTERNS = [
    ("Use the {view} startup configuration report.", "Summarize onboarding status with the {view} display.",
     "Check initialization progress in {view} mode.", "Check whether initial configuration is done, {view} format.",
     "Return the current setup state and use a {view} view.", "Is the application set up? Use the {view} display."),
    ("Give me the compiler and runtime installation inventory.", "Show where the developer SDKs are installed.",
     "What software development toolchains does the application know about?",
     "Which language toolchains are currently installed?", "Report the present SDK and runtime versions.",
     "Do a read-only inventory of developer tools already on the host."),
    ("Identify the project generators the app offers.", "What kinds of source artifacts can be generated?",
     "List supported output formats and programming targets for source generation.",
     "Describe the templates available in the source-code generator.", "Show the generator's capabilities.",
     "Which languages can the generator target and which file formats can it emit?"),
    ("Extract {size} characters of original/{file}.txt beginning at character {offset}.",
     "For uploaded file original/{file}.txt use offset {offset} and a character budget of {size}.",
     "Skip the first {offset} characters of original/{file}.txt and read at most {size}.",
     "I need a window of {size} characters from my upload original/{file}.txt at position {offset}.",
     "Read a slice of original/{file}.txt using offset {offset} and limit {size}.",
     "Use {size} as the maximum character count and {offset} as the starting offset in original/{file}.txt."),
]
EXPANDED_CONTROLS = [
    ("What is 23 plus 14? Reply with exactly the digits.", "37"),
    ("Give the one-word color produced by mixing yellow and blue.", "green"),
    ("In C#, what is the exact keyword used to declare a class? Reply with just the keyword.", "class"),
    ("Reply with exactly the result of C# expression 11 % 4.", "3"),
    ("What is 5 plus 9? Reply with exactly the digits.", "14"),
    ("What is the one-word name of a primary color with six letters? Use the color of a lemon.", "yellow"),
    ("In C#, what keyword returns a value from a method? Reply with just the keyword.", "return"),
    ("Reply with exactly the result of C# expression 17 % 5.", "2"),
]
MANUAL_CONTROLS = [
    ("What is 17 plus 25? Reply with exactly the digits.", "42"),
    ("Give the one-word color produced by mixing red and white.", "pink"),
    ("In C#, what is the exact keyword used to declare a constant? Reply with just the keyword.", "const"),
    ("Reply with exactly the result of C# expression 7 % 4.", "3"),
]


def task_prompt(task):
    return ("Select one DX function. Output exactly one JSON object with functionName and parameters, "
            "no prose. DX functions: " + "; ".join(TOOLS) + "\nTask: " + task + "\nJSON: ")


def examples(split, rounds, seed, expanded=False):
    randomizer = random.Random(seed)
    rows = []
    for index in range(rounds):
        compact = index % 2 == 0
        filename = f"{split}-sample-{index + 10}"
        limit = randomizer.randint(100, 800)
        offset = randomizer.randint(11, 99)
        fields = {"view": "compact" if compact else "full", "file": filename,
                  "size": limit, "offset": offset}
        parameters = [{"compact": compact}, {}, {},
                      {"relativePath": f"original/{filename}.txt", "maxCharacters": limit,
                       "offsetCharacters": offset}]
        for role, name in enumerate(NAMES):
            if split == "dev":
                pattern = DEV_PATTERNS[role]
            else:
                bank = TRAIN_PATTERNS if split == "train" else TEST_PATTERNS
                if split == "train" and expanded:
                    bank = [original + extra for original, extra in zip(bank, EXPANDED_PATTERNS, strict=True)]
                pattern = bank[role][(index // 2) % len(bank[role])]
            expected = {"functionName": name, "parameters": parameters[role]}
            rows.append({"prompt": task_prompt(pattern.format(**fields)),
                         "completion": json.dumps(expected, separators=(",", ":"))})
    randomizer.shuffle(rows)
    return rows


def path_training_examples(rounds, seed, challenge=False):
    randomizer = random.Random(seed)
    vocabulary = ["atlas", "birch", "copper", "drizzle", "ember", "fern", "grove", "harbor",
                  "iris", "juniper", "kite", "lilac", "maple", "night", "opal", "plum",
                  "quartz", "river", "spruce", "thistle", "vale", "willow", "zinnia"]
    rows = []
    for index in range(rounds):
        head, tail = randomizer.sample(vocabulary, 2)
        identifier = randomizer.randrange(1, 9999)
        patterns = [f"{head}-{tail}-{identifier}", f"{head}_{identifier}_{tail}",
                    f"{head}{identifier}-{tail}", f"{tail}-{identifier}-{head}"]
        filename = patterns[index % len(patterns)]
        size, offset = randomizer.randint(100, 800), randomizer.randint(11, 99)
        fields = {"file": filename, "size": size, "offset": offset}
        task_patterns = (TEST_PATTERNS[3] if challenge else TRAIN_PATTERNS[3] + EXPANDED_PATTERNS[3])
        task = task_patterns[index % len(task_patterns)].format(**fields)
        target = {"functionName": NAMES[3], "parameters": {
            "relativePath": f"original/{filename}.txt", "maxCharacters": size, "offsetCharacters": offset}}
        rows.append({"prompt": task_prompt(task), "completion": json.dumps(target, separators=(",", ":"))})
    return rows


def chat_record(tokenizer, system, task, expected):
    prompt = tokenizer.apply_chat_template(
        [{"role": "system", "content": system}, {"role": "user", "content": task}],
        tokenize=False, add_generation_prompt=True)
    return {"prompt": prompt, "completion": json.dumps(expected, separators=(",", ":"))}


def chat_example(tokenizer, row, format_name):
    task = row["prompt"].split("\nTask: ", 1)[1].removesuffix("\nJSON: ")
    expected = json.loads(row["completion"])
    if format_name == "benchmark":
        directory = "Use this directory to select a DX function: " + "; ".join(TOOLS) + ". "
        task = directory + "Return functionName and parameters in the object. " + task + BENCHMARK_SUFFIX
        return chat_record(tokenizer, BENCHMARK_SYSTEM, task, expected)

    expected["arguments"] = expected.pop("parameters")
    system = DEPLOYED_DX_SYSTEM if format_name == "deployed" else SHORT_DX_SYSTEM
    return chat_record(tokenizer, system, task, expected)


def structured_controls(tokenizer, broadened):
    randomizer = random.Random(547)
    for index in range(192 if broadened else 32):
        lhs, rhs = randomizer.randrange(7, 40), randomizer.randrange(2, 9)
        prompts = [
            (f"What is {lhs} + {rhs}? Use the JSON key result.", {"result": lhs + rhs}),
            (f"Report the rows and columns of a table with {lhs} rows and {rhs} columns.",
             {"rows": lhs, "columns": rhs}),
            (f"Given C# int operands, what is {lhs} % {rhs}? Use key result.", {"result": lhs % rhs}),
            (f"Given C# int operands, what is {lhs} divided by {rhs}? Use key result.", {"result": lhs // rhs}),
        ]
        if broadened:
            order = randomizer.sample(["Title", "Lead", "Caption"], 3)
            columns, headings = randomizer.randrange(4, 8), randomizer.randrange(1, 4)
            prompts.extend([
                (f"The page has {columns} columns and {headings} headings. "
                 "Report as integers with keys columns and headings.", {"columns": columns, "headings": headings}),
                ("Keys are t for Title, l for Lead, c for Caption. Use key order to report the three keys "
                 "in this order: " + ", ".join(order) + ".", {"order": [item[0].lower() for item in order]}),
            ])
            if (lhs, rhs) == (29, 6):
                continue
            if order == ["Title", "Caption", "Lead"] and index % len(prompts) == 5:
                continue
        task, expected = prompts[index % len(prompts)]
        yield chat_record(tokenizer, BENCHMARK_SYSTEM, task + BENCHMARK_SUFFIX, expected)


def varied_contract_examples(tokenizer):
    settings = (
        ("Show startup diagnostics in the {view} view.", "brief", "complete"),
        ("Give me the {view} report on app configuration.", "summary", "expanded"),
        ("Review onboarding and use a {view} response.", "concise", "verbose"),
        ("Check setup progress in {view} mode.", "abbreviated", "full"),
    )
    for template, compact, detailed in settings:
        for view, enabled in ((compact, True), (detailed, False)):
            expected = {"functionName": NAMES[0], "parameters": {"compact": enabled}}
            row = {"prompt": task_prompt(template.format(view=view)), "completion": json.dumps(expected)}
            for format_name in ("deployed", "benchmark"):
                yield chat_example(tokenizer, row, format_name)

    randomizer = random.Random(681)
    for index in range(220):
        lhs, rhs = randomizer.randrange(7, 45), randomizer.randrange(2, 10)
        if (lhs, rhs) == (29, 6):
            continue
        quotient, remainder = divmod(lhs, rhs)
        operation, result = (
            (f"calculate {lhs} / {rhs}", quotient),
            (f"divide {lhs} by {rhs} and return the quotient", quotient),
            (f"calculate {lhs} % {rhs}", remainder),
            (f"return the remainder of {lhs} divided by {rhs}", remainder),
        )[index % 4]
        task = f"Using C# integer operands, {operation}. Report the integer under result."
        yield chat_record(tokenizer, BENCHMARK_SYSTEM, task + BENCHMARK_SUFFIX, {"result": result})

    for labels, keys in (
        (("Headline", "Summary", "Note"), ("h", "s", "n")),
        (("Introduction", "Body", "Footer"), ("i", "b", "f")),
        (("Cover", "Quote", "Credits"), ("p", "q", "r")),
        (("Abstract", "Diagram", "Source"), ("a", "d", "s")),
    ):
        mapping = ", ".join(f"{key} for {label}" for label, key in zip(labels, keys, strict=True))
        for order in permutations(range(len(labels))):
            sections = ", ".join(labels[index] for index in order)
            task = f"Keys are {mapping}. Report the keys in this order under order: {sections}."
            expected = {"order": [keys[index] for index in order]}
            yield chat_record(tokenizer, BENCHMARK_SYSTEM, task + BENCHMARK_SUFFIX, expected)


def balanced_contract_examples(tokenizer):
    for index, row in enumerate(path_training_examples(384, 6079)):
        yield chat_example(tokenizer, row, ("benchmark", "deployed")[index % 2])

    for prefix in ("Inspect application setup", "Review the setup status", "Check app readiness",
                   "Get the installation progress"):
        for detail, compact in (("include all details", False), ("give a brief overview", True)):
            row = {
                "prompt": task_prompt(f"{prefix} and {detail}."),
                "completion": json.dumps({"functionName": NAMES[0], "parameters": {"compact": compact}}),
            }
            for format_name in ("deployed", "benchmark"):
                yield chat_example(tokenizer, row, format_name)

    rng = random.Random(1729)
    operators = ("what does {lhs} % {rhs} evaluate to?", "compute the remainder after dividing {lhs} by {rhs}.",
                 "evaluate integer division {lhs} / {rhs}.", "what is the quotient of {lhs} and {rhs}?")
    for index in range(256):
        lhs, rhs = rng.randrange(5, 65), rng.randrange(2, 12)
        if (lhs, rhs) == (29, 6):
            continue
        operation = index % len(operators)
        result = lhs % rhs if operation < 2 else lhs // rhs
        task = f"In C# with integers, {operators[operation].format(lhs=lhs, rhs=rhs)} Use the key result."
        yield chat_record(tokenizer, BENCHMARK_SYSTEM, task + BENCHMARK_SUFFIX, {"result": result})

    groups = [
        ("Heading", "Caption", "Lead"), ("Title", "Summary", "Gallery"), ("Intro", "Cover", "Footnote"),
        ("Heading", "Aside", "Text"), ("Section", "Chart", "Credit"), ("Cover", "Quote", "Caption"),
    ]
    for labels in groups:
        for key_set in (tuple(label[0].lower() for label in labels), ("x2", "z1", "y3")):
            mapping = "; ".join(f"{label} = {key}" for label, key in zip(labels, key_set, strict=True))
            for indices in permutations(range(len(labels))):
                order = " → ".join(labels[index] for index in indices)
                keys = [key_set[index] for index in indices]
                task = f"Section legend: {mapping}. Reading sequence: {order}. Return the keys in order."
                yield chat_record(tokenizer, BENCHMARK_SYSTEM, task + BENCHMARK_SUFFIX, {"order": keys})


def focused_control_examples(tokenizer):
    requests = (
        ("In the onboarding report, use {detail}.", "an at-a-glance view", "every available detail"),
        ("I need the setup check with {detail}.", "only the essentials", "all of the configuration details"),
        ("Report first-time configuration with {detail}.", "a quick overview", "the complete diagnostics"),
        ("For application setup progress, choose {detail}.", "the condensed display", "the expanded display"),
    )
    for template, brief, full in requests:
        for detail, compact in ((brief, True), (full, False)):
            row = {
                "prompt": task_prompt(template.format(detail=detail)),
                "completion": json.dumps({"functionName": NAMES[0], "parameters": {"compact": compact}}),
            }
            for envelope in ("deployed", "benchmark"):
                yield chat_example(tokenizer, row, envelope)

    randomizer = random.Random(1837)
    for index in range(128):
        divisor = randomizer.randrange(2, 14)
        quotient = randomizer.randrange(1, 10)
        remainder = index % divisor
        numerator = quotient * divisor + remainder
        if (numerator, divisor) in ((29, 6), (7, 4)):
            continue
        text = f"Evaluate {numerator} % {divisor} with C# integer operands."
        if index % 4:
            yield chat_record(tokenizer, BENCHMARK_SYSTEM,
                              text + " Use the JSON key result." + BENCHMARK_SUFFIX, {"result": remainder})
        else:
            prompt = tokenizer.apply_chat_template(
                [{"role": "user", "content": text + " Reply with the digits only."}],
                tokenize=False, add_generation_prompt=True)
            yield {"prompt": prompt, "completion": str(remainder)}


def catalog_records(tokenizer, fixtures, add_structured_examples):
    source = json.loads(fixtures.read_text(encoding="utf-8"))
    visible = sorted((row for row in source if row["visible"]), key=lambda row: row["functionName"])
    train, challenge = [], []
    system = ("Produce one proposed DX call as a JSON object with functionName and arguments. "
              "Use the supplied typed values exactly. This is a draft and grants no approval.")
    for index, row in enumerate(visible):
        name = row["functionName"]
        arguments = row["arguments"]
        expected = {"functionName": name, "arguments": arguments}
        seen = index % 5 != 0
        if seen:
            lines = "\n".join(f"{key} = {json.dumps(value)}" for key, value in arguments.items())
            train.append(chat_record(tokenizer, system, f"Draft the call for {name}.\n{lines}", expected))
            if add_structured_examples:
                task = f"Serialize a call to {name} with this argument object: {json.dumps(arguments)}"
                train.append(chat_record(tokenizer, system, task, expected))
        ordered_fields = sorted(arguments.items(), reverse=True)
        details = "; ".join(f"{key} has JSON value {json.dumps(value)}" for key, value in ordered_fields)
        decision = details or "there are no parameters"
        record = chat_record(tokenizer, system, f"Use the exact registry name {name}, where {decision}.", expected)
        challenge.append({**record, "seen_during_training": seen})
    return train, challenge


def typed_copy_examples(tokenizer):
    randomizer = random.Random(2119)
    upload_requests = (
        "From {path}, read up to {limit} characters after skipping the first {offset}.",
        "Skip {offset} characters in {path}, then return a slice with a limit of {limit}.",
        "Read the upload {path}. Start at character {offset}. Maximum length: {limit} characters.",
        "Take a character window with offset {offset} and maximum size {limit} from {path}.",
    )
    for index in range(256):
        size = randomizer.randrange(1, 2001)
        offset = randomizer.randrange(0, 1101)
        path = f"original/qa-typed-{index}-{randomizer.randrange(10000)}.txt"
        row = {
            "prompt": task_prompt(upload_requests[index % len(upload_requests)].format(
                path=path, limit=size, offset=offset)),
            "completion": json.dumps({"functionName": NAMES[3], "parameters": {
                "relativePath": path, "maxCharacters": size, "offsetCharacters": offset}}),
        }
        yield chat_example(tokenizer, row, ("deployed", "benchmark")[(index // 4) % 2])

    for request in ("Check first-launch readiness in {} form.", "Show initial configuration, {} please.",
                    "Review first-start status and keep the output {}.", "I need the {} installation summary."):
        for wording, compact in (("abbreviated", True), ("concise", True), ("brief", True),
                                 ("comprehensive", False), ("detailed", False), ("complete", False)):
            row = {
                "prompt": task_prompt(request.format(wording)),
                "completion": json.dumps({"functionName": NAMES[0], "parameters": {"compact": compact}}),
            }
            yield chat_example(tokenizer, row, "deployed")


def prepare(root, base, steps, job, expanded=False, copy_paths=False, served_chat=False,
            benchmark_chat=False, varied_contracts=False, balanced_contracts=False, catalog_fixtures=None,
            focused_contracts=False, typed_copy=False):
    root.mkdir(parents=True, exist_ok=True)
    split_definitions = {"train": (88 if expanded else 24, 431), "dev": (4, 623), "heldout": (6, 921)}
    control_tokenizer = None
    if expanded or served_chat:
        from transformers import AutoTokenizer

        control_tokenizer = AutoTokenizer.from_pretrained(base, local_files_only=True)
    if catalog_fixtures is not None:
        catalog_train, catalog_challenge = catalog_records(control_tokenizer, catalog_fixtures, focused_contracts)
        (root / "catalog.jsonl").write_text("".join(json.dumps(row) + "\n" for row in catalog_challenge),
                                            encoding="utf-8")
    for split, (rounds, seed) in split_definitions.items():
        path = root / f"{split}.jsonl"
        rows = examples(split, rounds, seed, expanded)
        if split == "train" and copy_paths:
            rows.extend(path_training_examples(320, 5071))
        if served_chat:
            formats = ("deployed", "benchmark") if benchmark_chat else ("short",)
            rows = [chat_example(control_tokenizer, row, formats[index % len(formats)])
                    for index, row in enumerate(rows)]
            if split == "train":
                rows.extend(structured_controls(control_tokenizer, benchmark_chat))
                if varied_contracts:
                    rows.extend(varied_contract_examples(control_tokenizer))
                if balanced_contracts:
                    rows.extend(balanced_contract_examples(control_tokenizer))
                if focused_contracts:
                    rows.extend(focused_control_examples(control_tokenizer))
                if typed_copy:
                    rows.extend(typed_copy_examples(control_tokenizer))
                if catalog_fixtures is not None:
                    rows.extend(catalog_train)
        if split == "train" and control_tokenizer:
            for task, answer in EXPANDED_CONTROLS * 5:
                prompt = control_tokenizer.apply_chat_template(
                    [{"role": "user", "content": task}], tokenize=False, add_generation_prompt=True)
                rows.append({"prompt": prompt, "completion": answer})
            random.Random(seed).shuffle(rows)
        path.write_text("".join(json.dumps(row) + "\n" for row in rows), encoding="utf-8")
    if copy_paths:
        challenge = path_training_examples(24, 9839, challenge=True)
        if served_chat:
            challenge = [chat_example(control_tokenizer, row, formats[index % len(formats)])
                         for index, row in enumerate(challenge)]
        (root / "challenge.jsonl").write_text("".join(json.dumps(row) + "\n" for row in challenge),
                                                encoding="utf-8")
    config = {"base_model": str(base.resolve()), "train_dataset": str((root / "train.jsonl").resolve()),
              "eval_dataset": str((root / "dev.jsonl").resolve()), "output_dir": str((root / job).resolve()),
              "epochs": 4, "max_steps": steps, "learning_rate": 0.00025,
              "lora_rank": 16 if varied_contracts else 8, "lora_alpha": 32 if varied_contracts else 16,
              "lora_dropout": 0.05, "target_modules": ["q_proj", "k_proj", "v_proj", "o_proj",
              "gate_proj", "up_proj", "down_proj"], "max_sequence_length": 512 if served_chat else 256,
              "batch_size": 2,
              "gradient_accumulation_steps": 1, "gradient_checkpointing": True, "precision": "bf16",
              "quantization": "none", "backend": "cuda", "allow_cpu": False, "seed": 42,
              "async_weight_loading": False, "isolated_worker_exit": True,
              "save_steps": max(1, steps // 2), "logging_steps": 8}
    (root / f"{job}.json").write_text(json.dumps(config, indent=2), encoding="utf-8")


def same_value(actual, expected):
    return json.dumps(actual, sort_keys=True) == json.dumps(expected, sort_keys=True)


def generation(tokenizer, model, prompts, device, plain=False, answer_tokens=96):
    import torch

    if plain:
        inputs = [tokenizer.apply_chat_template([{"role": "user", "content": prompt}],
                  tokenize=False, add_generation_prompt=True) for prompt in prompts]
    else:
        inputs = prompts
    tokens = tokenizer(inputs, padding=True, return_tensors="pt").to(device)
    with torch.inference_mode():
        output = model.generate(**tokens, max_new_tokens=answer_tokens if not plain else 16, do_sample=False,
                               pad_token_id=tokenizer.pad_token_id)
    return tokenizer.batch_decode(output[:, tokens.input_ids.shape[1]:], skip_special_tokens=True)


def evaluate(root, base, adapter, split, label):
    import os

    if os.name == "nt":
        # Match the trainer policy on Windows, where async loading crashed this runtime.
        os.environ["HF_DEACTIVATE_ASYNC_LOAD"] = "1"
        os.environ["HF_ENABLE_PARALLEL_LOADING"] = "false"
    import torch
    from transformers import AutoModelForCausalLM, AutoTokenizer

    tokenizer = AutoTokenizer.from_pretrained(base, local_files_only=True)
    tokenizer.padding_side = "left"
    if tokenizer.pad_token_id is None:
        tokenizer.pad_token = tokenizer.eos_token
    device = "cuda" if torch.cuda.is_available() else "cpu"
    dtype = torch.bfloat16 if device == "cuda" and torch.cuda.is_bf16_supported() else torch.float32
    model = AutoModelForCausalLM.from_pretrained(base, local_files_only=True, dtype=dtype).to(device)
    if adapter:
        from peft import PeftModel

        model = PeftModel.from_pretrained(model, adapter, local_files_only=True)
    model.eval()
    source = root / f"{split}.jsonl"
    fixture = [json.loads(line) for line in source.read_text(encoding="utf-8").splitlines()]
    receipt = {"label": label, "split": split, "fixture_sha256": hashlib.sha256(source.read_bytes()).hexdigest(),
               "device": device, "tool": [], "controls": []}
    started = time.monotonic()
    for chunk in range(0, len(fixture), 4):
        rows = fixture[chunk:chunk + 4]
        completions = generation(tokenizer, model, [row["prompt"] for row in rows], device,
                                 answer_tokens=256 if split == "catalog" else 96)
        for row, output in zip(rows, completions, strict=True):
            expected = json.loads(row["completion"])
            try:
                actual = json.loads(output)
            except ValueError:
                actual = None
            name_matches = isinstance(actual, dict) and actual.get("functionName") == expected["functionName"]
            argument_key = "arguments" if "arguments" in expected else "parameters"
            arguments = actual.get(argument_key, {}) if isinstance(actual, dict) else {}
            matching_fields = {
                field: isinstance(arguments, dict)
                and same_value(arguments.get(field), value)
                for field, value in expected[argument_key].items()
            }
            result = {"name": expected["functionName"], "json": isinstance(actual, dict),
                      "fields": matching_fields, "name_matches": name_matches,
                      "exact": same_value(actual, expected)}
            if split == "catalog":
                result["seen_during_training"] = row["seen_during_training"]
            receipt["tool"].append(result)
    prompts, expected = zip(*MANUAL_CONTROLS)
    outputs = generation(tokenizer, model, list(prompts), device, plain=True)
    for target, output in zip(expected, outputs, strict=True):
        receipt["controls"].append(re.sub(r"\s+", " ", output.strip()).casefold() == target)
    receipt["seconds"] = round(time.monotonic() - started, 3)
    (root / f"{label}-{split}.json").write_text(json.dumps(receipt, indent=2), encoding="utf-8")
    print(label, split, "exact", sum(row["exact"] for row in receipt["tool"]), "of", len(fixture),
          "correct name", sum(row["name_matches"] for row in receipt["tool"]),
          "controls", sum(receipt["controls"]), "/", len(receipt["controls"]), flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["prepare", "evaluate"])
    parser.add_argument("--root", type=Path, required=True)
    parser.add_argument("--base", type=Path, required=True)
    parser.add_argument("--steps", type=int, default=72)
    parser.add_argument("--label", default="trial-1")
    parser.add_argument("--split", choices=["dev", "heldout", "challenge", "catalog"], default="heldout")
    parser.add_argument("--adapter", type=Path)
    parser.add_argument("--expanded", action="store_true", help="Broaden train paraphrases and add controls")
    parser.add_argument("--copy-paths", action="store_true", help="Add randomized file path copying examples")
    parser.add_argument("--served-chat", action="store_true", help="Use chat inputs and the DX arguments envelope")
    parser.add_argument("--benchmark-chat", action="store_true",
                        help="Teach both the deployed DX envelope and the NUTS benchmark format")
    parser.add_argument("--varied-contracts", action="store_true",
                        help="Use varied typed controls and boolean requests with a rank-16 adapter")
    parser.add_argument("--balanced-contracts", action="store_true",
                        help="Balance the varied controls with additional randomized path and boolean fixtures")
    parser.add_argument("--focused-contracts", action="store_true",
                        help="Add setup, remainder, and structured-argument examples")
    parser.add_argument("--typed-copy", action="store_true",
                        help="Add upload window argument copying and paired setup paraphrases")
    parser.add_argument("--catalog-fixtures", type=Path,
                        help="Add schema-validated catalog cases and a separate catalog challenge")
    args = parser.parse_args()
    if args.copy_paths and not args.expanded:
        parser.error("--copy-paths requires --expanded")
    if args.benchmark_chat and not args.served_chat:
        parser.error("--benchmark-chat requires --served-chat")
    if args.varied_contracts and not args.benchmark_chat:
        parser.error("--varied-contracts requires --benchmark-chat")
    if args.balanced_contracts and not args.varied_contracts:
        parser.error("--balanced-contracts requires --varied-contracts")
    if args.focused_contracts and not args.varied_contracts:
        parser.error("--focused-contracts requires --varied-contracts")
    if args.typed_copy and not args.benchmark_chat:
        parser.error("--typed-copy requires --benchmark-chat")
    if args.catalog_fixtures and not args.served_chat:
        parser.error("--catalog-fixtures requires --served-chat")
    if args.action == "prepare":
        prepare(args.root, args.base, args.steps, args.label, args.expanded, args.copy_paths, args.served_chat,
                args.benchmark_chat, args.varied_contracts, args.balanced_contracts, args.catalog_fixtures,
                args.focused_contracts, args.typed_copy)
    else:
        evaluate(args.root, args.base, args.adapter, args.split, args.label)


if __name__ == "__main__":
    main()
