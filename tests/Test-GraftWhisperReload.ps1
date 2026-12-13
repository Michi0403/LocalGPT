[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Attempt,
    [Parameter(Mandatory)][string]$Inputs,
    [string]$Python = 'python',
    [switch]$VerifyOnly
)
$ErrorActionPreference = 'Stop'
@'
"""Read-only replay of the archived December 11 Whisper fixture. No trainer, PEFT loader or serving session."""
from pathlib import Path
import hashlib, io, json, math, os, re, sys, unicodedata, wave

def check(condition, reason):
    if not condition:
        raise ValueError(reason)

def digest(raw):
    return hashlib.sha256(raw).hexdigest().upper()

def read(path, expected):
    raw = path.read_bytes()
    check(digest(raw) == expected.upper(), "File does not match the pinned evidence: " + path.name)
    return raw

root = Path(sys.argv[1])
record = json.loads(read(root / "provenance.json", "d5e0855ccd4067defaa2fb6a8b23450eed1f5ab8d299376f1ff10f3849118d39"))
inputs = json.loads(read(Path(sys.argv[2]), "791efb14746819176447147b551c9daa150c46a30b763291b104be51921cfdf3"))
deployment = json.loads(read(root / "whisper-serving-test.json", "4602cf494bac612dc8f528586e129af5e2a331aa57b64d354f3dd23dd955bfbf"))
check(deployment["AttemptId"] == record["AttemptId"] and deployment["Active"] is False
      and deployment["CheckpointInstallationId"] == record["InstallationId"]
      and deployment["CheckpointRevision"] == record["Revision"]
      and deployment["Language"] == record["Language"] == inputs["language"],
      "Expected the original, revoked deployment.")
base = Path(inputs["base_model"])
adapter = root / "output" / "adapter_model.safetensors"
config_path = adapter.with_name("adapter_config.json")

def verify_files():
    for item in record["BaseFiles"]:
        read(base / item["FileName"], item["Sha256"])
    checkpoint = digest(json.dumps(record["BaseFiles"], separators=(",", ":")).encode())
    check(checkpoint == deployment["CheckpointSha256"], "Checkpoint list differs.")
    for key, file, field in [("Adapter", adapter, "AdapterSha256"),
                             ("AdapterConfiguration", config_path, "AdapterConfigSha256")]:
        check(record[key]["Sha256"] == deployment[field], "Mismatched adapter identity.")
        read(file, record[key]["Sha256"])

verify_files()
cfg = json.loads(config_path.read_bytes())
check(cfg["peft_type"] == "LORA" and set(cfg["target_modules"]) == {"q_proj", "v_proj"}
      and cfg["r"] == cfg["lora_alpha"] == 4 and cfg["bias"] == "none"
      and not any(cfg[k] for k in ("use_dora", "use_rslora", "fan_in_fan_out", "rank_pattern", "alpha_pattern")),
      "Unknown projection recipe.")

def words(text):
    return re.findall(r"[^\W_]+(?:['’][^\W_]+)*", unicodedata.normalize("NFKC", text).casefold())

def distance(expected, actual):
    previous = list(range(len(actual) + 1))
    for index, word in enumerate(expected, 1):
        row = [index]
        for j, candidate in enumerate(actual, 1):
            row.append(min(row[-1] + 1, previous[j] + 1, previous[j-1] + (word != candidate)))
        previous = row
    return previous[-1]

clips, texts = [], set()
for item, proof in zip(inputs["samples"], record["Inputs"], strict=True):
    data = read(Path(item["audio"]), proof["AudioSha256"])
    reference = tuple(words(item["transcript"]))
    check(reference and reference not in texts and digest(item["transcript"].encode()) == proof["TranscriptSha256"]
          and item["evaluation"] == proof["Evaluation"], "Invalid transcript or split.")
    texts.add(reference)
    if not proof["Evaluation"]:
        continue
    with wave.open(io.BytesIO(data), "rb") as stream:
        check(stream.getparams()[:3] == (1, 2, 16000), "Unexpected PCM format.")
        clips.append((stream.readframes(stream.getnframes()), item["transcript"], proof["AudioSha256"]))
check(len(clips) == 3 and deployment["HeldOutAudioSha256"] in {clip[2] for clip in clips}, "Held-out binding.")
print("Verified 11 base files, both adapter files, six input pairs and the revoked deployment.")
if sys.argv[3] == "True":
    sys.exit(0)

os.environ.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1",
                  TOKENIZERS_PARALLELISM="false", OMP_NUM_THREADS="1", MKL_NUM_THREADS="1")
import numpy as np
import torch
from safetensors.torch import load_file
from transformers import WhisperForConditionalGeneration, WhisperProcessor

torch.set_num_threads(1)
processor = WhisperProcessor.from_pretrained(base, local_files_only=True)
processor.tokenizer.set_prefix_tokens(language="en", task="transcribe")
model = WhisperForConditionalGeneration.from_pretrained(base, local_files_only=True, use_safetensors=True).eval()

@torch.inference_mode()
def measure(arm):
    results = []
    for raw, text, _ in clips:
        pcm = np.frombuffer(raw, dtype="<i2").astype(np.float32) / 32768
        features = processor.feature_extractor(pcm, sampling_rate=16000, return_attention_mask=True, return_tensors="pt")
        # Generate before tokenizing the reference. The decoder sees no reference tokens in this pass.
        generated = model.generate(**features, language="en", task="transcribe", max_new_tokens=64, do_sample=False)
        prediction = words(processor.tokenizer.decode(generated[0], skip_special_tokens=True))
        target = processor.tokenizer(text, return_tensors="pt").input_ids
        scores = model(**features, decoder_input_ids=target[:, :-1], use_cache=False).logits[0].log_softmax(-1)
        loss = -scores.gather(1, target[0, 1:, None]).mean().item()
        results.append((prediction, distance(words(text), prediction), len(words(text)), loss))
    errors = sum(r[1] for r in results)
    total = sum(r[2] for r in results)
    loss = sum(r[3] for r in results) / len(results)
    recorded = record["IndependentVerification"][arm]
    check((len(results), errors, total) == (recorded["examples"], recorded["word_errors"], recorded["reference_words"])
          and abs(errors / total - recorded["word_error_rate"]) < 1e-8
          and math.isclose(loss, recorded["mean_loss"], abs_tol=0.00001), "Reload disagrees with " + arm)
    print(arm, "word errors", errors, "/", total, "mean loss", round(loss, 7))
    return results

baseline = measure("baseline")
weights = load_file(str(adapter), device="cpu")
check(len(weights) == 48 and sum(x.numel() for x in weights.values()) == record["Training"]["trainable_parameters"],
      "Unexpected adapter size.")
# Independently compose the two low-rank factors in RAM. Never write into a mapped base tensor.
for name, layer in model.named_modules():
    if name.split(".")[-1] not in cfg["target_modules"]:
        continue
    prefix = "base_model.model." + name
    a = weights.pop(prefix + ".lora_A.weight")
    b = weights.pop(prefix + ".lora_B.weight")
    delta = (b @ a) * (cfg["lora_alpha"] / cfg["r"])
    check(delta.shape == layer.weight.shape and torch.isfinite(delta).all(), "Invalid projection.")
    layer.weight = torch.nn.Parameter(layer.weight.detach() + delta, requires_grad=False)
check(not weights, "Unapplied LoRA tensors.")
adapted = measure("adapted")
for i, (before, after) in enumerate(zip(baseline, adapted), 1):
    print("clip", i, "words", before[2], "errors", before[1], after[1],
          "changed prediction", before[0] != after[0], "loss delta", round(after[3] - before[3], 7))
verify_files()
'@ | & $Python -B - $Attempt $Inputs $VerifyOnly.IsPresent
if ($LASTEXITCODE -ne 0) { throw 'Whisper historical verification failed.' }
