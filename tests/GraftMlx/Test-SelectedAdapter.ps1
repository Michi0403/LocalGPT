[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Python,
    [Parameter(Mandatory)][string]$Scratch,
    [Parameter(Mandatory)][ValidatePattern('^[0-9A-F]{64}$')][string]$Package
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$suite = (Resolve-Path "$PSScriptRoot/../LearningExchange/bin/Release/net10.0/LearningExchange.dll").Path
. (Join-Path $PSScriptRoot '../../build/ProcessArguments.Common.ps1')
Add-Type -Path $suite
$source = Join-Path $Scratch 'recipient'
$work = [IO.Directory]::CreateTempSubdirectory('mlx-selection-')
$profile = $work.CreateSubdirectory([Guid]::NewGuid().ToString('N')).FullName
$library = "LearningExchange/library/$Package"
$archive = "LearningExchange/archive/$Package"

$consumer = @'
"""Independent CPU consumer for Test-SelectedAdapter.ps1. Only the tiny GraftMlx recipient is supported."""
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import sys
import tempfile

os.environ.update(HF_HUB_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1", TRANSFORMERS_OFFLINE="1",
                  TOKENIZERS_PARALLELISM="false")
BASE = ["chat_template.jinja", "config.json", "model.safetensors", "tokenizer.json", "tokenizer_config.json"]
FILES = ["adapter_config.json", "adapters.safetensors"]
PROMPTS = [("5", [2, 11, 1, 3]), ("67", [2, 12, 13, 1, 3])]


def sha(data):
    return hashlib.sha256(data).hexdigest().upper()


def inventory(folder, names):
    return [dict(name=name, bytes=(folder / name).stat().st_size, sha256=sha((folder / name).read_bytes()))
            for name in names]


def select(root, package):
    if not re.fullmatch("[A-F0-9]{64}", package):
        raise ValueError("Select one package ID.")
    folder = root / "LearningExchange/library" / package
    raw = (folder / "manifest.json").read_bytes()
    receipt = json.loads(raw)
    if (sha(raw) != package or receipt["schema"] != 2 or receipt["model"] != "test/seeded-qwen2"
            or receipt["revision"] != "a" * 40 or receipt["source"]["format"] != "mlx"
            or receipt["files"] != inventory(folder, FILES)):
        raise ValueError("Selected fixture or weights changed.")
    base = root / "base"
    if receipt["checkpoint"] != sha(json.dumps(inventory(base, BASE), separators=(",", ":")).encode()):
        raise ValueError("Checkpoint changed.")
    settings = json.loads((base / "config.json").read_bytes())
    if (settings["model_type"], settings["hidden_size"], settings["num_hidden_layers"], settings["vocab_size"]) != (
            "qwen2", 16, 1, 16):
        raise ValueError("Only a synthetic checkpoint is supported.")
    return folder


def tokens(tokenizer):
    return [list(tokenizer.apply_chat_template([dict(role="user", content=text)], tokenize=True,
                                               add_generation_prompt=True, return_dict=False))
            for text, _ in PROMPTS]


def refuse(action):
    try:
        action()
    except (ValueError, FileNotFoundError):
        return
    raise AssertionError("Unexpected selection or tokenizer acceptance.")


def exercise(root, package):
    import mlx.core as mx
    from mlx_lm import load
    from transformers import AutoTokenizer

    mx.set_default_device(mx.cpu)
    base = root / "base"
    select(root, package)
    reviewed = tokens(AutoTokenizer.from_pretrained(str(base), local_files_only=True, trust_remote_code=False))
    assert reviewed == [ids for _, ids in PROMPTS]

    def generate(selected, expected):
        path = select(root, selected) if selected is not None else None
        model, tokenizer = load(str(base), adapter_path=str(path) if path else None)
        model.eval()
        prefixes = tokens(tokenizer)
        if prefixes != expected:
            raise ValueError("Actual prompt tokens changed after review.")
        results = []
        for prefix in prefixes:
            generated = []
            first = None
            for _ in range(4):
                logits = model(mx.array([prefix + generated]))[0, -1]
                if not generated:
                    first = logits.tolist()
                generated.append(mx.argmax(logits).item())
                if generated[-1] == 1:
                    break
            results.append((first, generated))
        if path:
            select(root, selected)
        return results

    refuse(lambda: generate(package, [reviewed[0][1:], reviewed[1]]))
    plain = generate(None, reviewed)
    trained = generate(package, reviewed)
    assert plain == generate(None, reviewed)
    assert trained == generate(package, reviewed)
    assert all(a[0] != b[0] for a, b in zip(plain, trained))
    targets = [[4, 1], [6, 5, 4, 1]]
    changed = sum(a[1] != b[1] for a, b in zip(plain, trained))
    at_length = sum(a[1][:len(row)] != b[1][:len(row)] for a, b, row in zip(plain, trained, targets))
    content = sum(a[1][:len(row)-1] != b[1][:len(row)-1] for a, b, row in zip(plain, trained, targets))
    correct = [sum(answer == row for (_, answer), row in zip(results, targets)) for results in (plain, trained)]
    print(f"PASS reviewed token IDs, changed logits, exact base rollback and reapplication. "
          f"Changed greedy outputs at four tokens {changed}/2, at target lengths {at_length}/2, "
          f"at content lengths {content}/2. "
          f"Exact including EOS, base {correct[0]}/2 and adapter {correct[1]}/2.")

    with tempfile.TemporaryDirectory() as tmp:
        altered = Path(tmp) / "copy"
        shutil.copytree(root / "base", altered / "base")
        layer = select(root, package)
        target = altered / "LearningExchange/library" / package
        shutil.copytree(layer, target)
        select(altered, package)
        for file in [altered / "base/chat_template.jinja", altered / "base/model.safetensors",
                     target / "adapters.safetensors", target / "adapter_config.json"]:
            saved = file.read_bytes()
            file.write_bytes(saved[:-1] + bytes([saved[-1] ^ 1]))
            refuse(lambda: select(altered, package))
            file.write_bytes(saved)
        select(altered, package)
        (target / "adapters.safetensors").unlink()
        refuse(lambda: select(altered, package))
    print("PASS changed template, base, configuration, changed or absent weights and prompt drift refused.")


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run the verification with assertions enabled.")
    profile, selected_id = Path(sys.argv[1]), sys.argv[2]
    if sys.argv[3:] == ["--archived"]:
        refuse(lambda: select(profile, selected_id))
    else:
        exercise(profile, selected_id)
'@

# Keep the trained fixture and its receipts intact. Exercise only one explicitly selected copy.
function Copy-FixtureMember([string]$Relative) {
    $file = Get-Item -LiteralPath (Join-Path $source $Relative)
    if ($file.LinkTarget -or $file.Length -gt 65536) { throw 'Expected a tiny generated fixture.' }
    $target = Join-Path $profile $Relative
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    [IO.File]::Copy($file.FullName, $target)
}

try {
    foreach ($name in 'model.safetensors','config.json','tokenizer_config.json','tokenizer.json','chat_template.jinja') {
        Copy-FixtureMember "base/$name"
    }
    foreach ($name in 'manifest.json','adapter_config.json','adapters.safetensors') {
        Copy-FixtureMember "$library/$name"
    }
    [void][IO.Directory]::CreateDirectory((Join-Path $profile 'LearningExchange/archive'))
    $exchange = [SyntheticMlxExchange]::new($profile)
    $info = [Diagnostics.ProcessStartInfo]::new('dotnet')
    $info.UseShellExecute = $false
    $info.RedirectStandardInput = $true
    $info.RedirectStandardOutput = $true
    Set-PortableProcessArguments -StartInfo $info -Arguments @($suite, '--reader', $profile, $Package)
    $lease = [Diagnostics.Process]::Start($info)
    try {
        $ready = $lease.StandardOutput.ReadLineAsync().WaitAsync([TimeSpan]::FromSeconds(15)).GetAwaiter().GetResult()
        if ($ready -ne 'ready') { throw 'Shared package reader did not start.' }
        $blocked = $false
        try { $exchange.SetArchivedAsync($Package, $true).GetAwaiter().GetResult() }
        catch [IO.IOException] { $blocked = $true }
        if (!$blocked) { throw 'Archived a selection during a shared read.' }
        $consumer | & $Python -I -B - $profile $Package
        if ($LASTEXITCODE -ne 0 -or $lease.HasExited) { throw 'Selected adapter verification failed or outlived its reader.' }
    } finally {
        if (!$lease.HasExited) { $lease.StandardInput.Close() }
        if (!$lease.WaitForExit(5000) -or $lease.ExitCode -ne 0) { throw 'Shared package reader failed.' }
        $lease.Dispose()
    }
    [void]$exchange.SetArchivedAsync($Package, $true).GetAwaiter().GetResult()
    if ([IO.Directory]::Exists((Join-Path $profile $library)) -or ![IO.Directory]::Exists((Join-Path $profile $archive))) {
        throw 'Package was not moved to the private archive.'
    }
    $consumer | & $Python -I -B - $profile $Package --archived
    if ($LASTEXITCODE -ne 0) { throw 'Selected archived adapter did not fail closed.' }
    [void]$exchange.SetArchivedAsync($Package, $false).GetAwaiter().GetResult()
    $restored = Get-FileHash -LiteralPath (Join-Path $profile "$library/manifest.json") -Algorithm SHA256
    if ($restored.Hash -cne $Package) { throw 'Restore changed the selected package.' }
    Write-Output 'PASS cross-process read, blocked archive, release, archived selection refusal and restore.'
} finally {
    $work.Delete($true)
}
