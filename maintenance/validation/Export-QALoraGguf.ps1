[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Python,
    [Parameter(Mandatory)][string] $LlamaCpp,
    [Parameter(Mandatory)][string] $MergedModel,
    [Parameter(Mandatory)][string] $Output
)

$ErrorActionPreference = 'Stop'
$model = (Resolve-Path -LiteralPath $MergedModel).Path
$converter = (Resolve-Path -LiteralPath $LlamaCpp).Path
$outputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
$configPath = Join-Path $model 'config.json'
$config = Get-Content -Raw -LiteralPath $configPath | ConvertFrom-Json
$architecture = $config.model_type
if ($architecture -notin @('llama', 'qwen2')) {
    throw 'This QA exporter supports Llama and Qwen2 checkpoints.'
}
$rope = $config.rope_parameters
if (($rope -and $rope.rope_type -ne 'default') -or $config.rope_scaling) {
    throw 'This QA exporter only normalizes default RoPE. Use a converter that supports this checkpoint configuration.'
}
$theta = $config.rope_theta
if ($null -eq $theta -and $rope) { $theta = $rope.rope_theta }
if ($null -eq $theta) { $theta = 10000 }

$env:PYTHONPATH = Join-Path $converter 'gguf-py'
$convertCode = @'
from pathlib import Path
import sys

converter, model, output, theta = sys.argv[1:]
sys.path.insert(0, converter)
import convert_hf_to_gguf as export

# Transformers 5 normalizes this field out of AutoConfig.to_dict().
# Preserve it in the dictionary consumed by the older converter.
load_hparams = export.ModelBase.load_hparams

def load_normalized_hparams(directory, is_mistral_format):
    config = load_hparams(directory, is_mistral_format)
    if directory.resolve() == Path(model).resolve():
        config.setdefault("rope_theta", float(theta))
    return config

export.ModelBase.load_hparams = staticmethod(load_normalized_hparams)
sys.argv = ["convert_hf_to_gguf.py", model, "--outfile", output, "--outtype", "f16"]
export.main()
'@
& $Python -c $convertCode $converter $model $outputPath $theta
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$verifyCode = @'
from gguf import GGUFReader
import sys

field = GGUFReader(sys.argv[1]).get_field(f"{sys.argv[3]}.rope.freq_base")
actual = None if field is None else float(field.contents())
expected = float(sys.argv[2])
if actual != expected:
    raise SystemExit(f"RoPE frequency differs: expected {expected}, got {actual}")
print(f"Verified GGUF RoPE frequency: {actual}")
'@
& $Python -c $verifyCode $outputPath $theta $architecture
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
